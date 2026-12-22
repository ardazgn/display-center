using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DisplayCenter.App.Localization;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Hotkeys;

namespace DisplayCenter.App.ViewModels;

/// <summary>The monitors and what concerns all of them: scanning, linked brightness, the conflict banner.</summary>
internal sealed class MonitorsViewModel : ObservableObject
{
    /// <summary>A press this long after the previous one starts a new burst.</summary>
    private static readonly TimeSpan BurstGap = TimeSpan.FromSeconds(2);

    private readonly ViewModelContext _context;
    private readonly BrightnessStepper _stepper;
    private readonly List<int> _waiting = [];
    private Task<IReadOnlyList<(MonitorViewModel Monitor, int Percent)>>? _stepping;
    private long? _lastStep;
    private int _level;
    private bool _conflict;
    private int _step;

    public MonitorsViewModel(ViewModelContext context)
    {
        _context = context;
        _stepper = new BrightnessStepper(context.Clock, BurstGap);
        RescanCommand = new AsyncRelayCommand(RescanAsync);
        context.Monitors.MonitorsChanged += (_, _) => Sync();
        context.Monitors.ValueChanged += (_, change) => OnValueChanged(change.Monitor.Key, change.FeatureId);
        Localizer.Instance.LanguageChanged += (_, _) => Retranslate();
        _step = context.Settings.Current.BrightnessStep;
        context.Settings.Changed += (_, _) => OnSettingsChanged();
        Sync();
    }

    public ObservableCollection<MonitorViewModel> Items { get; } = [];

    /// <summary>A monitor finished loading or its inputs changed.</summary>
    public event EventHandler? InputsChanged;

    public IAsyncRelayCommand RescanCommand { get; }

    public bool IsScanning => _context.Monitors.IsScanningFirstTime;

    public bool IsEmpty => !IsScanning && Items.Count == 0;

    public bool HasConflict => _conflict;

    private IEnumerable<(MonitorViewModel Monitor, RangeFeatureViewModel Brightness)> Members =>
        Items.Where(m => m.HasBrightness && m.Brightness is { Percent: not null, IsEnabled: true })
            .Select(m => (m, m.Brightness!));

    /// <summary>Linking needs at least two monitors that have a brightness setting.</summary>
    public bool CanLink => Members.Count() > 1;

    public bool IsLinked => _context.Settings.Current.LinkedBrightness && CanLink;

    /// <summary>The shared brightness, 0 to 100, to which each monitor's offset is added.</summary>
    public int LinkedLevel => _level;

    public double LinkedSliderValue => _level;

    public double BrightnessStep => _step;

    public void CheckForConflicts()
    {
        _ = Task.Run(() =>
        {
            bool running = _context.Processes.IsConflictingToolRunning();
            _context.Ui.Post(() =>
            {
                if (_conflict != running)
                {
                    _conflict = running;
                    OnPropertyChanged(nameof(HasConflict));
                }
            });
        });
    }

    /// <summary>Turning linking on remembers how far apart the monitors are now. It writes nothing.</summary>
    public void SetLinkedFromUser(bool linked)
    {
        if (linked && Members.Any())
        {
            var members = Members.ToList();
            _level = members.Max(m => m.Brightness.Percent!.Value);
            SaveOffsets(members.ToDictionary(m => m.Monitor.Managed.Key, m => m.Brightness.Percent!.Value - _level));
        }

        _context.Settings.Update(s => s with { LinkedBrightness = linked });
        Reconcile();
        RefreshLinkState();
    }

    /// <summary>Moves every monitor, each keeping its offset.</summary>
    public void SetLinkedLevelFromUser(double value)
    {
        if (!IsLinked)
        {
            return;
        }

        int level = (int)Math.Clamp(Math.Round(value), 0, 100);
        if (level == _level)
        {
            return;
        }

        _stepper.Reset();
        MoveLinked(level);
    }

    /// <summary>How long the first press of a burst waits for the monitors to say where they are.</summary>
    public TimeSpan BrightnessReadTimeout { get; set; } = TimeSpan.FromMilliseconds(400);

    /// <summary>
    /// Brightness up or down on every monitor, for the hotkeys: linked monitors move with the shared level,
    /// others each on their own; either way they keep their distance. The first press of a burst reads the
    /// brightness again first, since the monitor's own buttons may have changed it; presses that arrive during
    /// that read are applied after it, in order. UI thread.
    /// </summary>
    /// <returns>What each monitor is now set to, in percent.</returns>
    public Task<IReadOnlyList<(MonitorViewModel Monitor, int Percent)>> StepBrightnessAsync(int delta)
    {
        _waiting.Add(delta);
        return _stepping is { IsCompleted: false } running ? running : _stepping = StepWaitingAsync();
    }

    private async Task<IReadOnlyList<(MonitorViewModel Monitor, int Percent)>> StepWaitingAsync()
    {
        if (_lastStep is not { } last || _context.Clock.GetElapsedTime(last) >= BurstGap)
        {
            await ReadBrightnessAsync();
        }

        foreach (int delta in _waiting)
        {
            if (IsLinked)
            {
                StepLinked(delta);
            }
            else
            {
                StepSeparately(delta);
            }
        }

        _waiting.Clear();
        _lastStep = _context.Clock.GetTimestamp();
        return [.. Members.Select(m => (m.Monitor, m.Brightness.Percent!.Value))];
    }

    /// <summary>
    /// Reads brightness, and nothing else, from every monitor that has it. A monitor that fails or is not done
    /// within <see cref="BrightnessReadTimeout"/> keeps the value already known.
    /// </summary>
    private async Task ReadBrightnessAsync()
    {
        var members = Members.ToList();
        try
        {
            string[] ids = [FeatureCatalog.Ids.Brightness];
            await Task.WhenAll(members.Select(m => m.Monitor.Managed.Session.RefreshFeaturesAsync(ids)))
                .WaitAsync(BrightnessReadTimeout);
        }
        catch (TimeoutException)
        {
            // A slow monitor must not hold up the keys; its late answer cannot overwrite what is asked next.
        }
        catch (Exception e) when (e is ObjectDisposedException or OperationCanceledException)
        {
            // A rescan closed the session meanwhile.
        }
        catch (Exception e)
        {
            _context.Log.Error("Reading brightness for a hotkey failed", e);
        }

        // The reports of the read may still be on their way to this thread.
        foreach (var (monitor, _) in members)
        {
            monitor.Update(FeatureCatalog.Ids.Brightness);
            Hook(monitor);
        }
    }

    /// <summary>Brightness is about to change by other means: what the hotkeys asked for no longer counts.</summary>
    public void ResetSteps() => _stepper.Reset();

    /// <summary>
    /// Takes the shared level and the offsets from what the monitors show now, after something else set them.
    /// Writes nothing.
    /// </summary>
    public void Rebase()
    {
        _stepper.Reset();
        var members = Members.ToList();
        if (!IsLinked || members.Count == 0)
        {
            return;
        }

        _level = members.Max(m => m.Brightness.Percent!.Value);
        SaveOffsets(members.ToDictionary(m => m.Monitor.Managed.Key, m => m.Brightness.Percent!.Value - _level));
        OnPropertyChanged(nameof(LinkedLevel));
        OnPropertyChanged(nameof(LinkedSliderValue));
    }

    private void StepSeparately(int delta)
    {
        var members = Members.ToList();
        var readings = members
            .Select(m => new BrightnessReading(
                m.Monitor.Managed.Id, (uint)m.Brightness.SliderValue, m.Brightness.Maximum))
            .ToList();
        foreach (var target in _stepper.Step(readings, delta))
        {
            Set(members.First(m => m.Monitor.Managed.Id == target.Id).Brightness, target.Value);
        }
    }

    private void StepLinked(int delta)
    {
        var members = Members.ToList();

        // Something else moved a monitor away from level plus offset: start from what is really there.
        if (members.Any(m => m.Brightness.SliderValue != Math.Round(
            Math.Clamp(_level + Offset(m.Monitor.Managed.Key), 0, 100) * m.Brightness.Maximum / 100.0,
            MidpointRounding.AwayFromZero)))
        {
            Rebase();
        }

        // If every offset points away from where we are heading, the level would reach its end before any
        // monitor does. Renumbering level and offsets changes nothing on screen and frees the way.
        var offsets = members.Select(m => Offset(m.Monitor.Managed.Key)).ToList();
        int shift = delta > 0 ? Math.Max(0, -offsets.Max()) : Math.Min(0, -offsets.Min());
        if (shift != 0)
        {
            _level = Math.Clamp(_level - shift, 0, 100);
            SaveOffsets(members.ToDictionary(m => m.Monitor.Managed.Key, m => Offset(m.Monitor.Managed.Key) + shift));
        }

        MoveLinked(Math.Clamp(_level + delta, 0, 100));
    }

    private void MoveLinked(int level)
    {
        _level = level;
        OnPropertyChanged(nameof(LinkedLevel));
        OnPropertyChanged(nameof(LinkedSliderValue));
        foreach (var (monitor, brightness) in Members.ToList())
        {
            int percent = Math.Clamp(level + Offset(monitor.Managed.Key), 0, 100);
            Set(brightness, percent * brightness.Maximum / 100.0);
        }
    }

    /// <summary>Writes a brightness without treating it as the user moving that monitor's own slider.</summary>
    private void Set(RangeFeatureViewModel brightness, double value)
    {
        brightness.UserChanged = null;
        brightness.SetFromUser(value);
        brightness.UserChanged = OnMonitorBrightnessChanged;
    }

    public int Offset(string key) => _context.Settings.Current.BrightnessOffsets.GetValueOrDefault(key);

    public void Sync()
    {
        var monitors = _context.Monitors.Monitors;

        // Keep the view models of sessions that survived a rescan; views stay bound to them.
        var kept = monitors
            .Select(m => Items.FirstOrDefault(i => ReferenceEquals(i.Managed, m)) ?? new MonitorViewModel(_context, m))
            .ToList();
        if (!kept.SequenceEqual(Items))
        {
            Items.Clear();
            foreach (var item in kept)
            {
                Items.Add(item);
            }
        }

        foreach (var item in Items)
        {
            item.Sync();
            Hook(item);
        }

        Reconcile();
        InputsChanged?.Invoke(this, EventArgs.Empty);
        OnPropertyChanged(nameof(IsScanning));
        OnPropertyChanged(nameof(IsEmpty));
        RefreshLinkState();
    }

    private void Hook(MonitorViewModel monitor)
    {
        if (monitor.Brightness is { } brightness)
        {
            brightness.UserChanged = OnMonitorBrightnessChanged;
        }
    }

    /// <summary>Moving one monitor's slider while linked changes that monitor's offset.</summary>
    private void OnMonitorBrightnessChanged(RangeFeatureViewModel brightness)
    {
        _stepper.Reset();
        if (IsLinked && brightness.Percent is { } percent)
        {
            SaveOffsets(new() { [brightness.Monitor.Managed.Key] = percent - _level });
        }
    }

    private void SaveOffsets(Dictionary<string, int> changed) =>
        _context.Settings.Update(s =>
        {
            var offsets = new Dictionary<string, int>(s.BrightnessOffsets);
            foreach (var (key, offset) in changed)
            {
                offsets[key] = offset;
            }

            return s with { BrightnessOffsets = offsets };
        });

    /// <summary>A scan the user asked for also reads the capabilities strings again.</summary>
    private async Task RescanAsync()
    {
        CheckForConflicts();
        await _context.Monitors.RescanAsync(rereadCapabilities: true);
    }

    private void OnValueChanged(string key, string featureId)
    {
        if (Items.FirstOrDefault(m => m.Managed.Key == key) is not { } monitor)
        {
            return;
        }

        monitor.Update(featureId);
        Hook(monitor);
        if (featureId == FeatureCatalog.Ids.Brightness)
        {
            Reconcile();
            RefreshLinkState();
        }
    }

    /// <summary>
    /// Keeps the shared level while the monitors agree with it, so that clamping at 0 or 100 loses nothing,
    /// and derives it from them again when something else changed a monitor.
    /// </summary>
    private void Reconcile()
    {
        if (!IsLinked)
        {
            return;
        }

        var members = Members.ToList();
        var stored = _context.Settings.Current.BrightnessOffsets;
        int Agreeing(int level) => members.Count(m =>
            stored.TryGetValue(m.Monitor.Managed.Key, out int offset)
            && m.Brightness.Percent == Math.Clamp(level + offset, 0, 100));

        var candidates = members
            .Where(m => stored.ContainsKey(m.Monitor.Managed.Key))
            .Select(m => Math.Clamp(m.Brightness.Percent!.Value - stored[m.Monitor.Managed.Key], 0, 100))
            .Prepend(_level)
            .ToList();
        int level = candidates.Count == 1
            ? members.Max(m => m.Brightness.Percent!.Value)
            : candidates.OrderByDescending(Agreeing).ThenBy(c => Math.Abs(c - _level)).First();

        // A monitor seen for the first time keeps its present distance from the others.
        var missing = members.Where(m => !stored.ContainsKey(m.Monitor.Managed.Key)).ToList();
        _level = level;
        if (missing.Count > 0)
        {
            SaveOffsets(missing.ToDictionary(m => m.Monitor.Managed.Key, m => m.Brightness.Percent!.Value - level));
        }

        OnPropertyChanged(nameof(LinkedLevel));
        OnPropertyChanged(nameof(LinkedSliderValue));
    }

    private void RefreshLinkState()
    {
        OnPropertyChanged(nameof(CanLink));
        OnPropertyChanged(nameof(IsLinked));
    }

    private void OnSettingsChanged()
    {
        if (_step != _context.Settings.Current.BrightnessStep)
        {
            _step = _context.Settings.Current.BrightnessStep;
            OnPropertyChanged(nameof(BrightnessStep));
            Retranslate();
        }
    }

    private void Retranslate()
    {
        foreach (var item in Items)
        {
            item.Retranslate();
        }
    }
}
