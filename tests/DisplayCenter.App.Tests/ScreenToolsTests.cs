using DisplayCenter.App.Localization;
using DisplayCenter.App.Services;
using DisplayCenter.App.ViewModels;
using DisplayCenter.Core.Hotkeys;
using DisplayCenter.Core.Overlay;
using DisplayCenter.Core.Settings;

namespace DisplayCenter.App.Tests;

public sealed class ScreenToolsTests
{
    private sealed class FakeScreens : IScreenSource
    {
        public static readonly OverlayScreen Main = new("main", "VG27VQM", new PixelBox(0, 0, 2560, 1440), 1, true);
        public static readonly OverlayScreen Side = new("side", "VG24V", new PixelBox(2560, 0, 1920, 1080), 1.25, false);

        public List<OverlayScreen> Connected { get; } = [Main, Side];

        public IReadOnlyList<OverlayScreen> Read() => [.. Connected];
    }

    private sealed class FakeTicker : ITickScheduler
    {
        public (TimeSpan Delay, Action Tick)? Waiting { get; private set; }

        public void Schedule(TimeSpan delay, Action tick) => Waiting = (delay, tick);

        public void Cancel() => Waiting = null;

        public void Fire()
        {
            var (_, tick) = Waiting!.Value;
            Waiting = null;
            tick();
        }
    }

    private sealed class FakeClock : IElapsedClock
    {
        public TimeSpan Now { get; set; }
    }

    private sealed class FakeSound : IAlertSound
    {
        public int Played { get; private set; }

        public void Play() => Played++;
    }

    private sealed class FakeSurface : IOverlaySurface
    {
        public List<(PixelImage Image, int X, int Y)> Shown { get; } = [];

        public int Raised { get; private set; }

        public bool Disposed { get; private set; }

        public void Show(PixelImage image, int x, int y) => Shown.Add((image, x, y));

        public void KeepOnTop() => Raised++;

        public void Dispose() => Disposed = true;
    }

    private sealed class Setup : IDisposable
    {
        public Setup(Func<AppSettings, AppSettings>? settings = null)
        {
            H = new Harness(settings);
            Tools = new ScreenToolsViewModel(
                H.Context, H.Model.Shortcuts, new OverlayServices(Screens, Clock, Ticker, Sound));
        }

        public Harness H { get; }

        public FakeScreens Screens { get; } = new();

        public FakeClock Clock { get; } = new();

        public FakeTicker Ticker { get; } = new();

        public FakeSound Sound { get; } = new();

        public FakeTicker Topmost { get; } = new();

        public ScreenToolsViewModel Tools { get; }

        public List<FakeSurface> Surfaces { get; } = [];

        public OverlayPresenter Present() => new(
            Tools,
            () =>
            {
                var surface = new FakeSurface();
                Surfaces.Add(surface);
                return surface;
            },
            (look, scale) => new PixelImage((int)(100 * scale), 40, new byte[(int)(100 * scale) * 160]),
            Topmost);

        public void Pass(double seconds) => Clock.Now += TimeSpan.FromSeconds(seconds);

        public void Dispose() => H.Dispose();
    }

    [Fact]
    public void Nothing_is_on_and_no_window_exists_until_asked()
    {
        using var s = new Setup();
        using var presenter = s.Present();

        Assert.False(s.Tools.Crosshair.IsOn);
        Assert.False(s.Tools.Timer.IsVisible);
        Assert.Empty(s.Surfaces);
        Assert.Null(s.Topmost.Waiting);
        Assert.Null(s.Ticker.Waiting);
    }

    [Fact]
    public void The_crosshair_is_centred_redrawn_on_changes_only_and_closed_when_off()
    {
        using var s = new Setup();
        using var presenter = s.Present();

        s.Tools.Crosshair.SetOn(true);
        var window = Assert.Single(s.Surfaces);
        var (image, x, y) = Assert.Single(window.Shown);
        Assert.Equal((1280 - (image.Width / 2), 720 - (image.Height / 2)), (x, y));
        s.Topmost.Fire();
        Assert.Equal(1, window.Raised);
        Assert.NotNull(s.Topmost.Waiting);

        // A change of the other tool leaves this window alone.
        s.Tools.Timer.Sound.SetFromUser(true);
        Assert.Single(window.Shown);

        s.Tools.Crosshair.OffsetX.SetFromUser(3);
        Assert.Equal(x + 3, window.Shown[^1].X);

        s.Tools.Crosshair.Toggle();
        Assert.True(window.Disposed);
        Assert.Null(s.Topmost.Waiting);
        Assert.False(s.H.Settings.Current.Crosshair.Enabled);
    }

    [Fact]
    public void An_unplugged_monitor_gives_way_to_the_primary_and_is_taken_back()
    {
        using var s = new Setup();
        using var presenter = s.Present();
        s.Tools.Crosshair.SetOn(true);
        s.Tools.Crosshair.Monitor.PickFromUser(s.Tools.Crosshair.Monitor.Options[2]);
        var window = s.Surfaces[0];
        Assert.InRange(window.Shown[^1].X, 2560, 4480);

        s.Screens.Connected.Remove(FakeScreens.Side);
        s.Tools.RefreshScreens();
        Assert.InRange(window.Shown[^1].X, 0, 2560);
        Assert.Equal("side", s.H.Settings.Current.Crosshair.Monitor);
        Assert.StartsWith("Not connected", s.Tools.Crosshair.Monitor.Selected!.Label, StringComparison.Ordinal);

        s.Screens.Connected.Add(FakeScreens.Side);
        s.Tools.RefreshScreens();
        Assert.InRange(window.Shown[^1].X, 2560, 4480);
        Assert.Equal("2. VG24V (1920 × 1080)", s.Tools.Crosshair.Monitor.Selected!.Label);

        s.Screens.Connected.Clear();
        s.Tools.RefreshScreens();
        Assert.True(window.Disposed);
    }

    [Fact]
    public void The_timer_ticks_redraws_once_a_second_and_sounds_once_at_the_end()
    {
        using var s = new Setup(x => x with { Timer = x.Timer with { DurationSeconds = 3, Sound = true } });
        using var presenter = s.Present();
        var timer = s.Tools.Timer;

        timer.StartPause();
        Assert.True(timer.IsVisible);
        var window = Assert.Single(s.Surfaces);
        Assert.Equal("Pause", timer.StartPauseText);
        int drawn = window.Shown.Count;

        s.Pass(0.4);
        s.Ticker.Fire();
        Assert.Equal(drawn, window.Shown.Count);
        s.Pass(0.6);
        s.Ticker.Fire();
        Assert.Equal((drawn + 1, "00:02"), (window.Shown.Count, timer.TimeText));

        s.Pass(60);
        s.Ticker.Fire();
        Assert.Equal((TimerState.Finished, "00:00"), (timer.State, timer.TimeText));
        Assert.Equal(timer.Settings.EndColor, timer.Look.Color);
        Assert.Null(s.Ticker.Waiting);
        s.Tools.RefreshScreens();
        Assert.Equal(1, s.Sound.Played);

        timer.Reset();
        Assert.Equal(("00:03", timer.Settings.Color), (timer.TimeText, timer.Look.Color));
        Assert.Equal("Start", timer.StartPauseText);
    }

    [Fact]
    public void A_hidden_timer_runs_on_and_is_noticed_after_sleep()
    {
        using var s = new Setup(x => x with { Timer = x.Timer with { DurationSeconds = 100, Sound = true } });
        using var presenter = s.Present();
        s.Tools.Timer.StartPause();
        s.Tools.Timer.SetVisible(false);
        Assert.True(s.Surfaces[0].Disposed);
        Assert.NotNull(s.Ticker.Waiting);

        s.Pass(3600);
        s.Tools.RefreshScreens();

        Assert.Equal((TimerState.Finished, 1), (s.Tools.Timer.State, s.Sound.Played));
    }

    [Fact]
    public void The_duration_is_put_together_from_hours_minutes_and_seconds()
    {
        using var s = new Setup();
        var timer = s.Tools.Timer;

        timer.Hours.SetFromUser(2);
        timer.Seconds.SetFromUser(7);
        Assert.Equal((2 * 3600) + 300 + 7, timer.Settings.DurationSeconds);
        Assert.Equal("2:05:07", timer.TimeText);

        timer.Hours.SetFromUser(24);
        Assert.Equal((24, 0, 0), (timer.Hours.Value, timer.Minutes.Value, timer.Seconds.Value));
        timer.Hours.SetFromUser(0);
        timer.Minutes.SetFromUser(0);
        timer.Seconds.SetFromUser(0);
        Assert.Equal(1, timer.Settings.DurationSeconds);
    }

    [Fact]
    public void Rows_follow_the_shape_the_colour_and_the_language()
    {
        using var s = new Setup();
        var card = s.Tools.Crosshair;
        var before = card.Preview;

        card.Shape.PickFromUser(card.Shape.Options[(int)CrosshairShape.Dot]);
        Assert.False(card.Gap.IsEnabled);
        Assert.False(card.Thickness.IsEnabled);
        Assert.NotSame(before, card.Preview);

        card.Color.Pick("nonsense");
        Assert.Equal("#00FF00", card.Color.Hex);
        card.Color.Swatches[1].PickCommand.Execute(null);
        Assert.True(card.Color.Swatches[1].IsSelected);
        Assert.Equal("Crosshair, Color", card.Color.AccessibleName);

        try
        {
            Localizer.Instance.Apply(LanguageChoice.Tr);
            Assert.Equal("Nokta", card.Shape.Selected!.Label);
            Assert.Equal("Birincil monitör", card.Monitor.Selected!.Label);
        }
        finally
        {
            Localizer.Instance.Apply(LanguageChoice.En);
        }
    }

    [Fact]
    public async Task Hotkeys_work_the_tools_and_can_be_assigned()
    {
        using var s = new Setup();
        var router = new HotkeyRouter(
            s.H.Monitors, s.H.Model.Profiles, s.H.Profiles, s.H.Settings, s.H.Model.Prompt, new NoHud(), () => { },
            s.Tools);

        await router.RunAsync(HotkeyAction.ToggleCrosshair);
        await router.RunAsync(HotkeyAction.StartPauseTimer);
        Assert.True(s.Tools.Crosshair.IsOn);
        Assert.Equal(TimerState.Running, s.Tools.Timer.State);
        s.Pass(5);
        await router.RunAsync(HotkeyAction.StartPauseTimer);
        Assert.Equal((TimerState.Paused, "04:55"), (s.Tools.Timer.State, s.Tools.Timer.TimeText));
        await router.RunAsync(HotkeyAction.ResetTimer);
        Assert.Equal(TimerState.Ready, s.Tools.Timer.State);
        await router.RunAsync(HotkeyAction.ToggleTimer);
        Assert.False(s.Tools.Timer.IsVisible);
        Assert.Equal(0, s.H.WriteCount);

        var row = s.H.Model.Shortcuts.RowFor(HotkeyAction.ToggleCrosshair);
        Assert.Contains(row, s.H.Model.Shortcuts.Rows);
        Assert.Equal("Turn the crosshair on or off", row.Label);
        Assert.Equal("", row.GestureText);
    }

    [Fact]
    public void The_page_is_not_a_monitor_page()
    {
        using var s = new Setup();

        s.H.Main.ShowTools();

        Assert.True(s.H.Main.IsTools);
        Assert.False(s.H.Main.IsMonitorPage);
    }

    private sealed class NoHud : IHud
    {
        public void Show(HudViewModel content)
        {
        }
    }
}
