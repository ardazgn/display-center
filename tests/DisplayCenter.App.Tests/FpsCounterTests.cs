using System.ComponentModel;
using DisplayCenter.App.Localization;
using DisplayCenter.App.Services;
using DisplayCenter.App.ViewModels;
using DisplayCenter.Core.Frames;
using DisplayCenter.Core.Hotkeys;
using DisplayCenter.Core.Overlay;
using DisplayCenter.Core.Settings;
using DisplayCenter.Core.Timing;

namespace DisplayCenter.App.Tests;

public sealed class FpsCounterTests
{
    private static readonly OverlayScreen Main = new("main", "VG27VQM", new PixelBox(0, 0, 2560, 1440), 1, true);
    private static readonly OverlayScreen Side = new("side", "VG24V", new PixelBox(2560, 0, 1920, 1080), 1, false);

    private sealed class Screens : IScreenSource
    {
        public IReadOnlyList<OverlayScreen> Read() => [Main, Side];
    }

    private sealed class Feed : IFrameFeed
    {
        public Action<FrameSample>? Report { get; private set; }

        public int Starts { get; private set; }

        public int Stops { get; private set; }

        public bool Disposed { get; private set; }

        public void Start(Action<FrameSample> report)
        {
            Starts++;
            Report = report;
        }

        public void Stop()
        {
            Stops++;
            Report = null;
        }

        public void Dispose() => Disposed = true;
    }

    private sealed class Grant : IAccessGrant
    {
        public GrantOutcome Outcome { get; set; } = new(GrantResult.Done);

        public int Calls { get; private set; }

        public string UndoCommand => @"net localgroup ""Performance Log Users"" ""PC\owner"" /delete";

        GrantOutcome IAccessGrant.Grant()
        {
            Calls++;
            return Outcome;
        }
    }

    private sealed class Surface : IOverlaySurface
    {
        public List<(PixelImage Image, int X, int Y)> Shown { get; } = [];

        public bool Disposed { get; private set; }

        public void Show(PixelImage image, int x, int y) => Shown.Add((image, x, y));

        public void KeepOnTop()
        {
        }

        public void Dispose() => Disposed = true;
    }

    private sealed class Ticker : ITickScheduler
    {
        public void Schedule(TimeSpan delay, Action tick)
        {
        }

        public void Cancel()
        {
        }
    }

    private sealed class Setup : IDisposable
    {
        public Setup(Func<AppSettings, AppSettings>? settings = null)
        {
            H = new Harness(settings);
            var services = new FrameServices(Feed, () => Access, Grant);
            Tools = new ScreenToolsViewModel(
                H.Context,
                H.Model.Shortcuts,
                OverlayServices.None with { Screens = new Screens(), Frames = services });
        }

        public Harness H { get; }

        public Feed Feed { get; } = new();

        public Grant Grant { get; } = new();

        public FrameAccessStatus Access { get; set; } = new(false, false, GroupMembership.NotMember);

        public ScreenToolsViewModel Tools { get; }

        public FpsCounterViewModel Fps => Tools.Fps;

        public List<Surface> Surfaces { get; } = [];

        public OverlayPresenter Present() => new(
            Tools,
            () =>
            {
                var surface = new Surface();
                Surfaces.Add(surface);
                return surface;
            },
            (look, scale) => new PixelImage(100, 40, new byte[16000]),
            new Ticker());

        public void Send(
            double fps = 120,
            bool full = true,
            bool front = true,
            PixelBox? monitor = null,
            FrameSourceState state = FrameSourceState.Running,
            int error = 0,
            bool finished = false) => Feed.Report!(new FrameSample(
                new FrameRateReading(
                    new FrameSourceStatus(state, error),
                    new FrameTarget(1, "game", front, full, full, monitor ?? Main.Bounds),
                    state == FrameSourceState.Running
                        ? new FrameSnapshot(fps, 1000 / fps, fps / 2)
                        : FrameSnapshot.NoData),
                finished));

        public void Wait(int milliseconds) => H.Time.Delay(TimeSpan.FromMilliseconds(milliseconds));

        public async Task CheckAccess()
        {
            await Fps.RefreshAccessAsync();
            H.Ui.Pump();
        }

        public void Dispose() => H.Dispose();
    }

    [Fact]
    public void Off_means_nothing_runs_and_on_and_off_start_and_stop_measuring()
    {
        using var s = new Setup();
        using var presenter = s.Present();
        Assert.Equal((0, 0), (s.Feed.Starts, s.Feed.Stops));
        Assert.Empty(s.Surfaces);

        s.Fps.SetOn(true);
        s.Fps.TextSize.SetFromUser(30);
        Assert.Equal((1, 0), (s.Feed.Starts, s.Feed.Stops));
        var report = s.Feed.Report!;
        s.Send();
        Assert.Single(s.Surfaces);

        s.Fps.Toggle();
        Assert.Equal((1, 1), (s.Feed.Starts, s.Feed.Stops));
        Assert.True(s.Surfaces[0].Disposed);

        // A sample that was already on its way changes nothing.
        report(new FrameSample(default, false));
        Assert.Null(s.Fps.Overlay);

        s.Fps.Resume();
        Assert.Equal(1, s.Feed.Starts);
        s.Tools.Dispose();
        Assert.True(s.Feed.Disposed);
    }

    [Fact]
    public void A_counter_left_on_measures_from_the_start_and_is_opened_afresh_after_sleep()
    {
        using var s = new Setup(x => x with { FpsCounter = x.FpsCounter with { Enabled = true } });

        Assert.Equal(1, s.Feed.Starts);
        s.Fps.Resume();
        Assert.Equal((2, 1), (s.Feed.Starts, s.Feed.Stops));
    }

    [Fact]
    public void It_follows_the_games_monitor_or_stays_on_a_fixed_one()
    {
        using var s = new Setup();
        using var presenter = s.Present();
        s.Fps.SetOn(true);

        s.Send();
        var window = Assert.Single(s.Surfaces);
        Assert.Equal((16, 16), (window.Shown[^1].X, window.Shown[^1].Y));
        s.Send(monitor: Side.Bounds);
        Assert.Equal((2576, 16), (window.Shown[^1].X, window.Shown[^1].Y));

        var monitor = s.Fps.Placement.Monitor;
        Assert.Equal("The game's monitor", monitor.Selected!.Label);
        monitor.PickFromUser(monitor.Options[1]);
        Assert.Equal("Primary monitor", monitor.Selected!.Label);
        Assert.Equal(16, window.Shown[^1].X);
        monitor.PickFromUser(monitor.Options[3]);
        Assert.Equal((false, "side"), (s.Fps.Settings.FollowGame, s.Fps.Settings.Placement.Monitor));
        Assert.Equal(2576, window.Shown[^1].X);
        monitor.PickFromUser(monitor.Options[0]);
        Assert.True(s.Fps.Settings.FollowGame);
        Assert.Equal("The game's monitor", monitor.Selected!.Label);
    }

    [Fact]
    public void The_number_is_redrawn_at_most_twice_a_second_and_only_when_it_changes()
    {
        using var s = new Setup();
        using var presenter = s.Present();
        s.Fps.SetOn(true);
        s.Send(120);
        var window = s.Surfaces[0];

        s.Wait(250);
        s.Send(130);
        Assert.Single(window.Shown);
        s.Wait(250);
        s.Send(130);
        Assert.Equal(2, window.Shown.Count);
        Assert.Equal("FPS 130", s.Fps.Overlay!.Text);

        s.Wait(1000);
        s.Send(130.2);
        Assert.Equal(2, window.Shown.Count);

        // A setting applies at once.
        s.Fps.ShowLow.SetFromUser(true);
        Assert.Equal(3, window.Shown.Count);
        Assert.Contains("1% low", s.Fps.Overlay!.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void It_shows_for_games_only_unless_asked_and_leaves_the_other_overlays_alone()
    {
        using var s = new Setup();
        using var presenter = s.Present();
        s.Tools.Crosshair.SetOn(true);
        var crosshair = s.Surfaces[0];
        s.Fps.SetOn(true);

        s.Send(full: false);
        Assert.Null(s.Fps.Overlay);
        Assert.Equal("Waiting for a full screen game.", s.Fps.StatusText);
        s.Fps.AnyProgram.SetFromUser(true);
        s.Send(full: false);
        Assert.NotNull(s.Fps.Overlay);
        Assert.Equal("Showing on screen.", s.Fps.StatusText);

        s.Send(full: false, front: false);
        s.Wait(750);
        s.Send(full: false, front: false);
        Assert.Null(s.Fps.Overlay);
        Assert.True(s.Surfaces[1].Disposed);
        Assert.Single(crosshair.Shown);
        Assert.False(crosshair.Disposed);
    }

    [Fact]
    public async Task The_card_tells_each_permission_state()
    {
        using var s = new Setup();
        Assert.Equal(FrameAccessState.Unknown, s.Fps.Access);

        await s.CheckAccess();
        Assert.True(s.Fps.NeedsPermission);
        s.Access = new(false, false, GroupMembership.Unknown);
        await s.CheckAccess();
        Assert.True(s.Fps.NeedsPermission);
        s.Access = new(false, false, GroupMembership.Member);
        await s.CheckAccess();
        Assert.True(s.Fps.NeedsSignIn);
        s.Access = new(false, true, GroupMembership.Member);
        await s.CheckAccess();
        Assert.Equal(FrameAccessState.Ready, s.Fps.Access);
        s.Access = new(true, false, GroupMembership.NotMember);
        await s.CheckAccess();
        Assert.Equal(FrameAccessState.Ready, s.Fps.Access);
        Assert.Null(s.Fps.StatusText);

        // What Windows actually says wins over what was expected.
        s.Fps.SetOn(true);
        s.Send(state: FrameSourceState.NoPermission, error: 5, finished: true);
        Assert.True(s.Fps.NeedsPermission);
        Assert.Null(s.Fps.StatusText);
        Assert.Null(s.Fps.Overlay);
    }

    [Fact]
    public void Failures_are_named()
    {
        using var s = new Setup();
        s.Fps.SetOn(true);

        s.Send(state: FrameSourceState.Failed, error: 1450);
        Assert.Equal("Measuring stopped (error 1450). Trying again.", s.Fps.StatusText);
        s.Send(state: FrameSourceState.Failed, error: 1450, finished: true);
        Assert.StartsWith("Measuring does not work (error 1450).", s.Fps.StatusText, StringComparison.Ordinal);
        s.Send(state: FrameSourceState.Failed, error: 183);
        Assert.StartsWith("Another copy", s.Fps.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Allow_asks_first_and_only_a_yes_grants()
    {
        using var s = new Setup();
        var main = new MainViewModel(s.H.Model.Monitors, s.H.Model.Settings, s.H.Model.Profiles, s.H.Model.Schedule, s.Tools);
        await s.CheckAccess();

        s.Fps.AllowCommand.Execute(null);
        Assert.Equal("Allow reading frame events?", main.Confirmation!.Title);
        Assert.Contains(
            s.Grant.UndoCommand, main.Confirmation.Body.Replace("\u2060", "", StringComparison.Ordinal),
            StringComparison.Ordinal);
        main.CancelConfirmation();
        Assert.Equal(0, s.Grant.Calls);

        await s.Fps.GrantAsync();
        s.Access = new(false, false, GroupMembership.Unknown);
        s.H.Ui.Pump();
        Assert.Equal(1, s.Grant.Calls);
        Assert.True(s.Fps.NeedsSignIn);
        Assert.False(s.Fps.HasGrantMessage);
    }

    [Theory]
    [InlineData(1, null)]
    [InlineData(2, "The account could not be added (error 5).")]
    public async Task A_refusal_is_quiet_and_an_error_is_told(int result, string? message)
    {
        using var s = new Setup();
        await s.CheckAccess();
        s.Grant.Outcome = new((GrantResult)result, 5);

        await s.Fps.GrantAsync();
        s.H.Ui.Pump();

        Assert.True(s.Fps.NeedsPermission);
        Assert.Equal(message, s.Fps.GrantMessage);
        Assert.True(s.Fps.AllowCommand.CanExecute(null));
    }

    [Fact]
    public async Task The_hotkey_turns_it_on_and_off_and_the_card_is_translated()
    {
        using var s = new Setup();
        var router = new HotkeyRouter(
            s.H.Monitors, s.H.Model.Profiles, s.H.Profiles, s.H.Settings, s.H.Model.Prompt, new NoHud(), () => { },
            s.Tools);

        await router.RunAsync(HotkeyAction.ToggleFpsCounter);
        Assert.True(s.Fps.IsOn);
        await router.RunAsync(HotkeyAction.ToggleFpsCounter);
        Assert.False(s.Fps.IsOn);

        var row = s.H.Model.Shortcuts.RowFor(HotkeyAction.ToggleFpsCounter);
        Assert.Contains(row, s.H.Model.Shortcuts.Rows);
        Assert.Equal(("Show or hide the FPS counter", ""), (row.Label, row.GestureText));
        try
        {
            Localizer.Instance.Apply(LanguageChoice.Tr);
            Assert.Equal("Oyunun monitörü", s.Fps.Placement.Monitor.Selected!.Label);
            Assert.Equal("Yeşil (Steam benzeri)", s.Fps.Color.Swatches[0].Name);
        }
        finally
        {
            Localizer.Instance.Apply(LanguageChoice.En);
        }
    }

    private sealed class NoHud : IHud
    {
        public void Show(HudViewModel content)
        {
        }
    }
}

public sealed class NetGroupGrantTests
{
    private sealed class Names(string? group = "Performance Log Users", string? account = @"PC\Ada Lovelace")
        : IAccountNames
    {
        public string? LocalGroup(string sid) => sid == "S-1-5-32-559" ? group : null;

        public string? CurrentUser() => account;
    }

    private sealed class Starter : IProcessStarter
    {
        public int ExitCode { get; init; }

        public int Error { get; init; }

        public List<(string Path, string Arguments)> Started { get; } = [];

        public int RunElevated(string path, string arguments)
        {
            Started.Add((path, arguments));
            return Error == 0 ? ExitCode : throw new Win32Exception(Error);
        }
    }

    private static FrameAccessStatus Membership(GroupMembership membership) => new(false, false, membership);

    [Fact]
    public void Windows_own_net_command_is_run_with_quoted_names_and_the_undo_matches()
    {
        var starter = new Starter();
        var grant = new NetGroupGrant(starter, new Names(), () => Membership(GroupMembership.Member));

        Assert.Equal(GrantResult.Done, grant.Grant().Result);

        var (path, arguments) = Assert.Single(starter.Started);
        Assert.Equal(Path.Combine(Environment.SystemDirectory, "net.exe"), path);
        Assert.Equal(@"localgroup ""Performance Log Users"" ""PC\Ada Lovelace"" /add", arguments);
        Assert.Equal(@"net localgroup ""Performance Log Users"" ""PC\Ada Lovelace"" /delete", grant.UndoCommand);
    }

    [Theory]
    // "net" fails for someone who is already a member.
    [InlineData(2, GroupMembership.Member, 0, 0)]
    [InlineData(0, GroupMembership.Unknown, 0, 0)]
    [InlineData(2, GroupMembership.Unknown, 2, 2)]
    [InlineData(2, GroupMembership.NotMember, 2, 2)]
    [InlineData(0, GroupMembership.NotMember, 2, 1377)]
    public void The_membership_afterwards_decides(int exit, GroupMembership membership, int result, int code)
    {
        var grant = new NetGroupGrant(new Starter { ExitCode = exit }, new Names(), () => Membership(membership));

        var outcome = grant.Grant();

        Assert.Equal(((GrantResult)result, code), (outcome.Result, outcome.Error));
    }

    [Theory]
    [InlineData(1223, 1, 0)]
    [InlineData(740, 2, 740)]
    public void A_declined_prompt_is_not_an_error(int error, int result, int code)
    {
        var grant = new NetGroupGrant(
            new Starter { Error = error }, new Names(), () => throw new InvalidOperationException("Not asked."));

        var outcome = grant.Grant();

        Assert.Equal(((GrantResult)result, code), (outcome.Result, outcome.Error));
    }

    [Theory]
    [InlineData(null, @"PC\a")]
    [InlineData("", @"PC\a")]
    [InlineData("Users\" /delete", @"PC\a")]
    [InlineData("/add", @"PC\a")]
    [InlineData(@"BUILTIN\Users", @"PC\a")]
    [InlineData("Users", null)]
    [InlineData("Users", "a")]
    [InlineData("Users", @"PC\")]
    [InlineData("Users", @"\a")]
    [InlineData("Users", "PC\\a\"b")]
    [InlineData("Users", "PC\\a\nb")]
    public void Nothing_is_started_with_a_name_that_is_not_one(string? group, string? account)
    {
        var starter = new Starter();

        var outcome = new NetGroupGrant(
            starter, new Names(group, account), () => Membership(GroupMembership.Member)).Grant();

        Assert.Equal(GrantResult.Failed, outcome.Result);
        Assert.Empty(starter.Started);
    }

    [Fact]
    public void The_names_of_this_PC_resolve()
    {
        var names = new WindowsAccountNames();

        // Translated by Windows, so only its form is certain.
        Assert.False(string.IsNullOrWhiteSpace(names.LocalGroup("S-1-5-32-559")));
        Assert.DoesNotContain('\\', names.LocalGroup("S-1-5-32-559")!);
        Assert.NotNull(NetLocalGroup.Add(names));
    }
}

public sealed class FrameFeedTests
{
    private sealed class Source(List<string> log) : IFrameSource
    {
        public FrameSourceStatus Status { get; private set; }

        public event Action<FramePresent>? Presented
        {
            add { }
            remove { }
        }

        public event Action<FrameSourceStatus>? StatusChanged
        {
            add { }
            remove { }
        }

        public FrameSourceStatus Start()
        {
            Add("start");
            return Status = new(FrameSourceState.Running);
        }

        public void Stop() => Status = default;

        public void Dispose()
        {
            Stop();
            Add("closed");
        }

        private void Add(string entry)
        {
            lock (log)
            {
                log.Add(entry);
            }
        }
    }

    private sealed class NoWindow : IForegroundWindows
    {
        public ForegroundWindow? GetForeground() => null;
    }

    [Fact]
    public void Sessions_follow_one_another_and_nothing_is_reported_after_stop()
    {
        var log = new List<string>();
        var ui = new QueueDispatcher();
        int samples = 0;
        using var feed = new FrameFeed(
            () => new FrameRateMonitor(new Source(log), new NoWindow(), 1, SystemClock.Instance, 10_000_000),
            ui,
            Log.None);

        void Wait(int count) => Assert.True(SpinWait.SpinUntil(
            () =>
            {
                ui.Pump();
                return samples >= count;
            },
            TimeSpan.FromSeconds(10)));

        feed.Start(_ => samples++);
        Wait(2);
        feed.Start(_ => samples++);
        Wait(samples + 2);
        feed.Stop();
        int before = samples;
        ui.Pump();
        feed.Dispose();
        ui.Pump();

        Assert.Equal(before, samples);
        lock (log)
        {
            Assert.Equal(["start", "closed", "start", "closed"], log);
        }
    }
}
