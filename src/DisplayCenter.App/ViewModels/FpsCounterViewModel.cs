using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DisplayCenter.App.Services;
using DisplayCenter.Core.Frames;
using DisplayCenter.Core.Hotkeys;
using DisplayCenter.Core.Overlay;
using Limits = DisplayCenter.Core.Overlay.FpsCounterSettings;

namespace DisplayCenter.App.ViewModels;

/// <summary>Whether the account may read frame events.</summary>
internal enum FrameAccessState
{
    /// <summary>Not looked yet.</summary>
    Unknown,
    Ready,
    NeedsPermission,

    /// <summary>Added to the group; Windows applies that at the next sign-in.</summary>
    NeedsSignIn,
}

/// <summary>
/// The frame counter's card, and the measuring behind the counter, which runs only while the counter is on.
/// UI thread.
/// </summary>
internal sealed class FpsCounterViewModel : ObservableObject, IDisposable
{
    private const string Card = "Tools.Fps";
    private const int AlreadyMeasuring = 183;

    /// <summary>A little under half a second, so that two polls a quarter second apart are enough.</summary>
    private static readonly TimeSpan RedrawInterval = TimeSpan.FromMilliseconds(490);

    /// <summary>What the preview shows.</summary>
    private static readonly FrameSnapshot Sample = new(144, 6.9, 118);

    private readonly ViewModelContext _context;
    private readonly FrameServices _frames;
    private readonly CounterVisibility _visibility;
    private FrameAccessStatus? _access;
    private FrameSourceStatus _source;
    private FrameSnapshot? _displayed;
    private long _displayedAt;
    private bool _measuring;
    private bool _gaveUp;
    private bool _granted;
    private bool _granting;
    private int _grantError;

    public FpsCounterViewModel(
        ViewModelContext context,
        ShortcutsViewModel shortcuts,
        Func<IReadOnlyList<OverlayScreen>> screens,
        FrameServices frames)
    {
        _context = context;
        _frames = frames;
        _visibility = new CounterVisibility(context.Clock);
        Shortcuts = [shortcuts.RowFor(HotkeyAction.ToggleFpsCounter)];
        AllowCommand = new RelayCommand(
            () => AllowRequested?.Invoke(this, EventArgs.Empty), () => !_granting);

        ShowFrameTime = Toggle("Tools.Fps.FrameTime", s => s.ShowFrameTime, (s, on) => s with { ShowFrameTime = on });
        ShowLow = Toggle("Tools.Fps.Low", s => s.ShowLow, (s, on) => s with { ShowLow = on });
        ShowLabel = Toggle("Tools.Fps.Label", s => s.ShowLabel, (s, on) => s with { ShowLabel = on });
        AnyProgram = Toggle("Tools.Fps.AnyProgram", s => s.AnyProgram, (s, on) => s with { AnyProgram = on });
        TextSize = new SliderSettingViewModel(
            Card, "Tools.TextSize", Limits.MinimumTextSize, Limits.MaximumTextSize,
            () => Settings.TextSize, v => Change(s => s with { TextSize = v }));
        Color = new ColorSettingViewModel(
            Card, "Tools.Color", () => Settings.Color, c => Change(s => s with { Color = c }),
            OverlayColor.CounterPresets);
        Background = new SliderSettingViewModel(
            Card, "Tools.Background", 0, 100,
            () => Settings.BackgroundOpacity, v => Change(s => s with { BackgroundOpacity = v }));
        Placement = new PlacementViewModel(
            Card, screens, () => Settings.Placement, p => Change(s => s with { Placement = p }),
            new ExtraMonitorChoice(
                "Tools.Fps.GameMonitor",
                () => Settings.FollowGame,
                on => Change(s => s with { FollowGame = on })));
        Apply();
    }

    /// <summary>What the overlay shows, or where it goes, may have changed.</summary>
    public event EventHandler? Changed;

    /// <summary>The button was pressed: the window asks before anything happens.</summary>
    public event EventHandler? AllowRequested;

    public Limits Settings => _context.Settings.Current.FpsCounter;

    public bool IsOn => Settings.Enabled;

    /// <summary>The panel to put on screen, or null while there is nothing to show.</summary>
    public PanelLook? Overlay => IsOn && _displayed is { } frames ? Look(frames) : null;

    /// <summary>The monitor of the measured window.</summary>
    public PixelBox? GameMonitor { get; private set; }

    public PanelLook Preview => Look(Sample);

    public string PreviewText => Preview.Text;

    public FrameAccessState Access
    {
        get
        {
            if (_source.State == FrameSourceState.Running)
            {
                return FrameAccessState.Ready;
            }

            bool refused = _source.State == FrameSourceState.NoPermission;
            if (_access is not { } access)
            {
                return refused ? FrameAccessState.NeedsPermission : FrameAccessState.Unknown;
            }

            if (access.ExpectedToWork && !refused)
            {
                return FrameAccessState.Ready;
            }

            return !access.ExpectedToWork && (_granted || access.NeedsSignIn)
                ? FrameAccessState.NeedsSignIn
                : FrameAccessState.NeedsPermission;
        }
    }

    public bool NeedsPermission => Access == FrameAccessState.NeedsPermission;

    public bool NeedsSignIn => Access == FrameAccessState.NeedsSignIn;

    public string? GrantMessage => _grantError == 0
        ? null
        : ViewModelContext.Text.Format("Tools.Fps.GrantFailed", _grantError);

    public bool HasGrantMessage => GrantMessage is not null;

    /// <summary>What the counter is doing while it is on and allowed to.</summary>
    public string? StatusText
    {
        get
        {
            if (!IsOn || NeedsPermission || NeedsSignIn)
            {
                return null;
            }

            var text = ViewModelContext.Text;
            return _source.State switch
            {
                FrameSourceState.Failed when _source.ErrorCode == AlreadyMeasuring => text["Tools.Fps.OtherCopy"],
                FrameSourceState.Failed => text.Format(
                    _gaveUp ? "Tools.Fps.Failed" : "Tools.Fps.Retrying", _source.ErrorCode),
                FrameSourceState.Running when _displayed is not null => text["Tools.Fps.Showing"],
                FrameSourceState.Running => text[Settings.AnyProgram
                    ? "Tools.Fps.WaitingProgram"
                    : "Tools.Fps.WaitingGame"],
                _ => null,
            };
        }
    }

    public bool HasStatus => StatusText is not null;

    /// <summary>The body of the question asked before the account is added to the group.</summary>
    public string ExplainGrant() => ViewModelContext.Text.Format(
        "Tools.Fps.ConfirmBody",
        // Invisible joiners, so that a line is not broken inside the account or between the slash and "delete".
        _frames.Grant.UndoCommand
            .Replace("\\", "\u2060\\\u2060", StringComparison.Ordinal)
            .Replace("/delete", "/\u2060delete", StringComparison.Ordinal));

    public IRelayCommand AllowCommand { get; }

    public ToggleSettingViewModel ShowFrameTime { get; }

    public ToggleSettingViewModel ShowLow { get; }

    public ToggleSettingViewModel ShowLabel { get; }

    public ToggleSettingViewModel AnyProgram { get; }

    public SliderSettingViewModel TextSize { get; }

    public ColorSettingViewModel Color { get; }

    public SliderSettingViewModel Background { get; }

    public PlacementViewModel Placement { get; }

    public IReadOnlyList<ShortcutRowViewModel> Shortcuts { get; }

    public void SetOn(bool on) => Change(s => s with { Enabled = on });

    public void Toggle() => SetOn(!IsOn);

    /// <summary>After sleep the session is opened afresh, with its retries to use again.</summary>
    public void Resume()
    {
        if (_measuring)
        {
            StopMeasuring();
            Apply();
            Report();
        }
    }

    /// <summary>Looks at the permission again, off the UI thread.</summary>
    public Task RefreshAccessAsync() => Task.Run(() =>
    {
        FrameAccessStatus status;
        try
        {
            status = _frames.Access();
        }
        catch (Exception e)
        {
            _context.Log.Error("Could not check the frame rate permission", e);
            return;
        }

        _context.Ui.Post(() =>
        {
            _access = status;
            Report();
        });
    });

    /// <summary>Call only after the user said yes.</summary>
    public async Task GrantAsync()
    {
        if (_granting)
        {
            return;
        }

        _granting = true;
        _grantError = 0;
        AllowCommand.NotifyCanExecuteChanged();
        Report();
        var outcome = await Task.Run(_frames.Grant.Grant).ConfigureAwait(false);
        _context.Ui.Post(() =>
        {
            _granting = false;
            _granted |= outcome.Result == GrantResult.Done;
            _grantError = outcome.Result == GrantResult.Failed ? outcome.Error : 0;
            AllowCommand.NotifyCanExecuteChanged();
            Report();
            _ = RefreshAccessAsync();
        });
    }

    public void Refresh()
    {
        SettingRowViewModel[] rows =
        [
            ShowFrameTime, ShowLow, ShowLabel, AnyProgram, TextSize, Color, Background,
        ];
        foreach (var row in rows)
        {
            row.Refresh();
        }

        Placement.Refresh();
        OnPropertyChanged(string.Empty);
    }

    /// <summary>Waits for the session to close.</summary>
    public void Dispose()
    {
        _measuring = false;
        _frames.Feed.Dispose();
    }

    private ToggleSettingViewModel Toggle(string key, Func<Limits, bool> get, Func<Limits, bool, Limits> set) =>
        new(Card, key, () => get(Settings), on => Change(s => set(s, on)));

    private PanelLook Look(FrameSnapshot frames)
    {
        var text = ViewModelContext.Text;
        var settings = Settings;
        string low = text["Tools.Fps.LowFormat"];
        return new PanelLook(
            CounterText.Format(frames, settings, text.Culture, low),
            settings.Color,
            settings.BackgroundOpacity,
            settings.TextSize,
            CounterText.Widest(settings, text.Culture, low));
    }

    private void Change(Func<Limits, Limits> change)
    {
        _context.Settings.Update(s => s with { FpsCounter = change(s.FpsCounter) });
        Apply();
        Refresh();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Measuring follows the setting.</summary>
    private void Apply()
    {
        if (IsOn && !_measuring)
        {
            _measuring = true;
            _frames.Feed.Start(OnSample);
            _ = RefreshAccessAsync();
        }
        else if (!IsOn && _measuring)
        {
            StopMeasuring();
        }
    }

    private void StopMeasuring()
    {
        _measuring = false;
        _frames.Feed.Stop();
        _source = default;
        _gaveUp = false;
        _displayed = null;
        GameMonitor = null;
    }

    private void OnSample(FrameSample sample)
    {
        if (!_measuring)
        {
            return;
        }

        var reading = sample.Reading;
        var before = (Overlay, GameMonitor, StatusText, Access);
        bool refusedNow = reading.Source.State == FrameSourceState.NoPermission
            && _source.State != FrameSourceState.NoPermission;
        _source = reading.Source;
        _gaveUp = sample.Finished;
        if (!_visibility.Update(reading, Settings.AnyProgram))
        {
            _displayed = null;
        }
        else if (_displayed is not { } shown
            || (_context.Clock.GetElapsedTime(_displayedAt) >= RedrawInterval
                && Look(shown) != Look(reading.Frames)))
        {
            _displayed = reading.Frames;
            _displayedAt = _context.Clock.GetTimestamp();
        }

        GameMonitor = _displayed is null ? null : reading.Target?.Monitor;
        if (refusedNow)
        {
            _ = RefreshAccessAsync();
        }

        var after = (Overlay, GameMonitor, StatusText, Access);
        if (before == after)
        {
            return;
        }

        if (before.Access != after.Access || before.StatusText != after.StatusText)
        {
            Report();
        }

        if (before.Overlay != after.Overlay || before.GameMonitor != after.GameMonitor)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Tells the card that its state changed.</summary>
    private void Report()
    {
        OnPropertyChanged(nameof(Access));
        OnPropertyChanged(nameof(NeedsPermission));
        OnPropertyChanged(nameof(NeedsSignIn));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(HasStatus));
        OnPropertyChanged(nameof(GrantMessage));
        OnPropertyChanged(nameof(HasGrantMessage));
    }
}
