using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DisplayCenter.App.Localization;
using DisplayCenter.Core.Features;

namespace DisplayCenter.App.ViewModels;

/// <summary>The monitors and what concerns all of them: scanning, linked brightness, the conflict banner.</summary>
internal sealed class MonitorsViewModel : ObservableObject
{
    private readonly ViewModelContext _context;
    private int _level;
    private bool _conflict;
    private int _step;

    public MonitorsViewModel(ViewModelContext context)
    {
        _context = context;
        RescanCommand = new AsyncRelayCommand(RescanAsync);
        context.Monitors.MonitorsChanged += (_, _) => Sync();
        context.Monitors.ValueChanged += (_, change) => OnValueChanged(change.Monitor.Key, change.FeatureId);
        Localizer.Instance.LanguageChanged += (_, _) => Retranslate();
        _step = context.Settings.Current.BrightnessStep;
        context.Settings.Changed += (_, _) => OnSettingsChanged();
        Sync();
    }

    public ObservableCollection<MonitorViewModel> Items { get; } = [];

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

        _level = level;
        OnPropertyChanged(nameof(LinkedLevel));
        OnPropertyChanged(nameof(LinkedSliderValue));
        foreach (var (monitor, brightness) in Members.ToList())
        {
            int percent = Math.Clamp(level + Offset(monitor.Managed.Key), 0, 100);
            brightness.UserChanged = null;
            brightness.SetFromUser(percent * brightness.Maximum / 100.0);
            brightness.UserChanged = OnMonitorBrightnessChanged;
        }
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

    private async Task RescanAsync()
    {
        CheckForConflicts();
        await _context.Monitors.RescanAsync();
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
