using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DisplayCenter.App.Services;
using DisplayCenter.Core.Hotkeys;
using DisplayCenter.Core.Overlay;
using Limits = DisplayCenter.Core.Overlay.TimerSettings;

namespace DisplayCenter.App.ViewModels;

/// <summary>What the timer's panel shows. Equal looks need no redrawing.</summary>
internal sealed record TimerLook(string Text, string Color, int BackgroundOpacity, int TextSize);

/// <summary>The timer card, and the running timer itself, which goes on whether or not anything shows it.</summary>
internal sealed class TimerViewModel : ObservableObject
{
    private const string Card = "Tools.Timer";

    private readonly ViewModelContext _context;
    private readonly ITickScheduler _ticker;
    private readonly IAlertSound _sound;
    private readonly CountdownTimer _timer;
    private TimerState _last;

    public TimerViewModel(
        ViewModelContext context,
        ShortcutsViewModel shortcuts,
        Func<IReadOnlyList<OverlayScreen>> screens,
        OverlayServices services)
    {
        _context = context;
        _ticker = services.Ticker;
        _sound = services.Sound;
        _timer = new CountdownTimer(services.Clock) { Duration = TimeSpan.FromSeconds(Settings.DurationSeconds) };
        Shortcuts =
        [
            shortcuts.RowFor(HotkeyAction.StartPauseTimer),
            shortcuts.RowFor(HotkeyAction.ResetTimer),
            shortcuts.RowFor(HotkeyAction.ToggleTimer),
        ];
        StartPauseCommand = new RelayCommand(StartPause);
        ResetCommand = new RelayCommand(Reset);

        Hours = new NumberSettingViewModel(
            Card, "Tools.Hours", 0, 24, () => Settings.DurationSeconds / 3600, v => SetDuration(hours: v));
        Minutes = new NumberSettingViewModel(
            Card, "Tools.Minutes", 0, 59, () => Settings.DurationSeconds / 60 % 60, v => SetDuration(minutes: v));
        Seconds = new NumberSettingViewModel(
            Card, "Tools.Seconds", 0, 59, () => Settings.DurationSeconds % 60, v => SetDuration(seconds: v));
        Direction = new ChoiceSettingViewModel(
            Card,
            "Tools.Direction",
            () => [ViewModelContext.Text["Tools.CountDown"], ViewModelContext.Text["Tools.CountUp"]],
            () => Settings.CountUp ? 1 : 0,
            i => Change(s => s with { CountUp = i == 1 }));
        Sound = new ToggleSettingViewModel(
            Card, "Tools.Sound", () => Settings.Sound, on => Change(s => s with { Sound = on }));
        TextSize = new SliderSettingViewModel(
            Card, "Tools.TextSize", Limits.MinimumTextSize, Limits.MaximumTextSize,
            () => Settings.TextSize, v => Change(s => s with { TextSize = v }));
        Color = new ColorSettingViewModel(
            Card, "Tools.Color", () => Settings.Color, c => Change(s => s with { Color = c }));
        EndColor = new ColorSettingViewModel(
            Card, "Tools.EndColor", () => Settings.EndColor, c => Change(s => s with { EndColor = c }));
        Background = new SliderSettingViewModel(
            Card, "Tools.Background", 0, 100,
            () => Settings.BackgroundOpacity, v => Change(s => s with { BackgroundOpacity = v }));
        Placement = new PlacementViewModel(
            Card, screens, () => Settings.Placement, p => Change(s => s with { Placement = p }));
    }

    public event EventHandler? Changed;

    public Limits Settings => _context.Settings.Current.Timer;

    public bool IsVisible => Settings.Visible;

    public TimerState State => _timer.State;

    public string TimeText => _timer.Text(Settings.CountUp);

    public TimerLook Look => new(
        TimeText,
        State == TimerState.Finished ? Settings.EndColor : Settings.Color,
        Settings.BackgroundOpacity,
        Settings.TextSize);

    public string StartPauseText => ViewModelContext.Text[State switch
    {
        TimerState.Running => "Tools.Pause",
        TimerState.Paused => "Tools.Resume",
        _ => "Tools.Start",
    }];

    public string StateText => ViewModelContext.Text[$"Tools.State.{State}"];

    public IRelayCommand StartPauseCommand { get; }

    public IRelayCommand ResetCommand { get; }

    public NumberSettingViewModel Hours { get; }

    public NumberSettingViewModel Minutes { get; }

    public NumberSettingViewModel Seconds { get; }

    public ChoiceSettingViewModel Direction { get; }

    public ToggleSettingViewModel Sound { get; }

    public SliderSettingViewModel TextSize { get; }

    public ColorSettingViewModel Color { get; }

    public ColorSettingViewModel EndColor { get; }

    public SliderSettingViewModel Background { get; }

    public PlacementViewModel Placement { get; }

    public IReadOnlyList<ShortcutRowViewModel> Shortcuts { get; }

    /// <summary>Starting also shows the timer: a timer nobody can see would be a surprise.</summary>
    public void StartPause()
    {
        Update();
        if (_timer.State == TimerState.Running)
        {
            _timer.Pause();
        }
        else
        {
            _timer.Start();
            if (!IsVisible)
            {
                _context.Settings.Update(s => s with { Timer = s.Timer with { Visible = true } });
            }
        }

        Update();
    }

    public void Reset()
    {
        _timer.Reset();
        Update();
    }

    public void SetVisible(bool visible) => Change(s => s with { Visible = visible });

    public void ToggleVisible() => SetVisible(!IsVisible);

    /// <summary>Reads the clock again, sounds the end once and waits for the next change.</summary>
    public void Update()
    {
        var state = _timer.State;
        if (state == TimerState.Finished && _last == TimerState.Running && Settings.Sound)
        {
            _sound.Play();
        }

        _last = state;
        if (_timer.UntilNextChange(Settings.CountUp) is { } wait)
        {
            // A little late rather than a little early, so that the next digit is there.
            _ticker.Schedule(wait + TimeSpan.FromMilliseconds(15), Update);
        }
        else
        {
            _ticker.Cancel();
        }

        Refresh();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Refresh()
    {
        SettingRowViewModel[] rows =
        [
            Hours, Minutes, Seconds, Direction, Sound, TextSize, Color, EndColor, Background,
        ];
        foreach (var row in rows)
        {
            row.Refresh();
        }

        Placement.Refresh();
        OnPropertyChanged(string.Empty);
    }

    /// <summary>A new duration sets the timer back.</summary>
    private void SetDuration(int? hours = null, int? minutes = null, int? seconds = null)
    {
        int now = Settings.DurationSeconds;
        int total = ((hours ?? (now / 3600)) * 3600) + ((minutes ?? (now / 60 % 60)) * 60) + (seconds ?? (now % 60));
        Change(s => s with { DurationSeconds = total });
    }

    private void Change(Func<Limits, Limits> change)
    {
        _context.Settings.Update(s => s with { Timer = change(s.Timer) });
        _timer.Duration = TimeSpan.FromSeconds(Settings.DurationSeconds);
        Update();
    }
}
