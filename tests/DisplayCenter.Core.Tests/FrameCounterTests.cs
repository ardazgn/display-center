using System.Globalization;
using DisplayCenter.Core.Frames;
using DisplayCenter.Core.Hotkeys;
using DisplayCenter.Core.Overlay;
using DisplayCenter.Core.Settings;

namespace DisplayCenter.Core.Tests;

public sealed class CounterVisibilityTests
{
    private static readonly FrameSnapshot Numbers = new(120, 8.3, 90);

    private readonly FakeClock _clock = new();
    private readonly CounterVisibility _visibility;

    public CounterVisibilityTests() => _visibility = new CounterVisibility(_clock);

    private static FrameRateReading Reading(
        int process = 1,
        bool front = true,
        bool full = true,
        bool data = true,
        FrameSourceState state = FrameSourceState.Running) => new(
            new FrameSourceStatus(state),
            new FrameTarget(process, "game", front, full, full),
            data ? Numbers : FrameSnapshot.NoData);

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, false, false)]
    [InlineData(false, true, true)]
    public void Only_full_screen_programs_unless_any_is_wanted(bool full, bool anyProgram, bool shown) =>
        Assert.Equal(shown, _visibility.Update(Reading(full: full), anyProgram));

    [Fact]
    public void Nothing_without_data_a_target_or_a_running_source()
    {
        Assert.False(_visibility.Update(Reading(data: false), true));
        Assert.False(_visibility.Update(new FrameRateReading(new(FrameSourceState.Running), null, Numbers), true));
        Assert.False(_visibility.Update(Reading(state: FrameSourceState.Failed), true));
        Assert.False(_visibility.Update(Reading(state: FrameSourceState.NoPermission), true));
    }

    [Fact]
    public void A_short_visit_elsewhere_does_not_hide_it_and_a_long_one_does()
    {
        Assert.True(_visibility.Update(Reading(), false));
        Assert.True(_visibility.Update(Reading(front: false), false));
        Wait(700);
        Assert.True(_visibility.Update(Reading(front: false), false));
        Assert.True(_visibility.Update(Reading(), false));

        Assert.True(_visibility.Update(Reading(front: false), false));
        Wait(750);
        Assert.False(_visibility.Update(Reading(front: false), false));
        Assert.False(_visibility.Update(Reading(front: false), false));
        Assert.True(_visibility.Update(Reading(), false));
    }

    [Fact]
    public void A_target_never_seen_in_front_is_not_shown()
    {
        Assert.False(_visibility.Update(Reading(front: false), false));
        Assert.True(_visibility.Update(Reading(), false));
        Assert.False(_visibility.Update(Reading(process: 2, front: false), false));
    }

    private void Wait(int milliseconds) => _clock.Delay(TimeSpan.FromMilliseconds(milliseconds));
}

public sealed class CounterTextTests
{
    private const char Space = '\u2007';

    private static readonly FpsCounterSettings All = new() { ShowFrameTime = true, ShowLow = true };

    [Fact]
    public void Whole_frames_one_decimal_and_padding_to_a_steady_width()
    {
        string Text(double fps) => CounterText.Format(
            new FrameSnapshot(fps, 1000 / fps, null), new FpsCounterSettings(), CultureInfo.InvariantCulture, "{0}");

        Assert.Equal($"FPS {Space}99", Text(99.4));
        Assert.Equal("FPS 100", Text(99.5));
        Assert.Equal(Text(99).Length, Text(100).Length);
    }

    [Fact]
    public void Every_part_can_be_shown_and_follows_the_culture()
    {
        string text = CounterText.Format(
            new FrameSnapshot(214.2, 4.669, null), All, CultureInfo.GetCultureInfo("tr-TR"), "%1 {0}");

        Assert.Equal($"FPS 214{Space}{Space}{Space}4,7 ms{Space}{Space}%1 {Space}{Space}–", text);
        Assert.Equal(
            "144",
            CounterText.Format(
                new FrameSnapshot(144, 6.9, 100), new FpsCounterSettings { ShowLabel = false },
                CultureInfo.InvariantCulture, "{0}"));
    }

    [Fact]
    public void The_widest_line_is_as_long_as_an_ordinary_one()
    {
        string real = CounterText.Format(
            new FrameSnapshot(214, 4.7, 180), All, CultureInfo.InvariantCulture, "1% low {0}");

        Assert.Equal(real.Length, CounterText.Widest(All, CultureInfo.InvariantCulture, "1% low {0}").Length);
    }
}

public sealed class FrameSamplerTests : IDisposable
{
    private sealed class Source : IFrameSource
    {
        public FrameSourceStatus Status { get; set; }

        /// <summary>What the next starts lead to.</summary>
        public FrameSourceStatus Result { get; set; } = new(FrameSourceState.Running);

        public int Starts { get; private set; }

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
            Starts++;
            return Status = Result;
        }

        public void Stop() => Status = default;

        public void Dispose() => Stop();
    }

    private readonly Source _source = new();
    private readonly FakeClock _clock = new();
    private readonly FrameSampler _sampler;

    public FrameSamplerTests() =>
        _sampler = new FrameSampler(new FrameRateMonitor(_source, new FakeWindows(), 99, _clock, Time.PerSecond), _clock);

    [Fact]
    public void The_first_step_starts_the_session()
    {
        var sample = _sampler.Step();
        _sampler.Step();

        Assert.Equal((FrameSourceState.Running, false, 1), (sample.Reading.Source.State, sample.Finished, _source.Starts));
    }

    [Fact]
    public void No_permission_is_not_retried()
    {
        _source.Result = new(FrameSourceState.NoPermission, 5);

        Assert.True(_sampler.Step().Finished);
    }

    [Fact]
    public void A_failed_session_is_retried_more_slowly_each_time_and_then_given_up()
    {
        _source.Result = new(FrameSourceState.Failed, 1450);
        Assert.False(_sampler.Step().Finished);
        int starts = 1;
        foreach (var delay in FrameSampler.RetryDelays)
        {
            Wait(delay - TimeSpan.FromMilliseconds(1));
            _sampler.Step();
            Assert.Equal(starts, _source.Starts);
            Wait(TimeSpan.FromMilliseconds(1));
            var sample = _sampler.Step();
            Assert.Equal(++starts, _source.Starts);
            Assert.Equal(starts > FrameSampler.RetryDelays.Count, sample.Finished);
            if (!sample.Finished)
            {
                _sampler.Step();
            }
        }

        Wait(TimeSpan.FromHours(1));
        Assert.True(_sampler.Step().Finished);
        Assert.Equal(1 + FrameSampler.RetryDelays.Count, _source.Starts);
    }

    [Fact]
    public void A_lost_session_comes_back_and_a_recovery_resets_the_retries()
    {
        _sampler.Step();
        for (int round = 0; round < FrameSampler.RetryDelays.Count + 2; round++)
        {
            _source.Status = new(FrameSourceState.Failed, 1223);
            _sampler.Step();
            Wait(FrameSampler.RetryDelays[0]);
            Assert.Equal(FrameSourceState.Running, _sampler.Step().Reading.Source.State);
            _sampler.Step();
            Wait(FrameSampler.Recovered);
            _sampler.Step();
        }
    }

    public void Dispose() => _source.Dispose();

    private void Wait(TimeSpan span) => _clock.Delay(span);
}

public sealed class FrameAccessGrantTests
{
    private const string User = "S-1-5-21-1111111111-2222222222-3333333333-1001";

    private sealed class Group : ILocalGroup
    {
        public bool? Type { get; init; } = true;

        public int Error { get; init; }

        public List<(string Group, string User)> Added { get; } = [];

        public bool? IsUser(string sid) => Type;

        public int Add(string groupSid, string userSid)
        {
            Added.Add((groupSid, userSid));
            return Error;
        }
    }

    [Theory]
    [InlineData(User)]
    [InlineData("S-1-5-21-1-2-3-500")]
    [InlineData("S-1-12-1-4000000000-2-3-4")]
    public void A_user_is_added_to_the_group_by_its_well_known_sid(string sid)
    {
        var group = new Group();

        Assert.Equal(0, FrameAccessGrant.Run([FrameAccessGrant.Argument, sid], group));
        Assert.Equal(("S-1-5-32-559", sid), Assert.Single(group.Added));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Everyone")]
    [InlineData("S-1-1-0")]
    [InlineData("S-1-5-18")]
    [InlineData("S-1-5-32-544")]
    [InlineData("S-1-5-21-1-2-3-513")]
    [InlineData("S-1-5-21-1-2-3")]
    [InlineData("S-1-5-21-1-2-3-1001-5")]
    [InlineData("s-1-5-21-1-2-3-1001")]
    [InlineData("S-1-5-21-1-2-3-01001")]
    [InlineData("S-1-5-21-1-2-3-99999999999")]
    [InlineData("S-1-5-21-1-2-3-1001 ")]
    [InlineData("S-1-5-21-1-2-3--1001")]
    public void Anything_else_adds_nobody(string sid)
    {
        var group = new Group();

        Assert.Equal(87, FrameAccessGrant.Run([FrameAccessGrant.Argument, sid], group));
        Assert.Empty(group.Added);
    }

    [Fact]
    public void The_arguments_must_be_exactly_two()
    {
        var group = new Group();

        Assert.True(FrameAccessGrant.IsRequest([FrameAccessGrant.Argument]));
        Assert.True(FrameAccessGrant.IsRequest(["--show", FrameAccessGrant.Argument]));
        Assert.False(FrameAccessGrant.IsRequest(["--show"]));
        Assert.Equal(87, FrameAccessGrant.Run([FrameAccessGrant.Argument], group));
        Assert.Equal(87, FrameAccessGrant.Run([FrameAccessGrant.Argument, User, "x"], group));
        Assert.Equal(87, FrameAccessGrant.Run(["x", FrameAccessGrant.Argument], group));
        Assert.Empty(group.Added);
    }

    [Theory]
    [InlineData(1378, 0)]
    [InlineData(5, 5)]
    public void Already_a_member_is_success_and_other_errors_are_passed_on(int error, int exit) =>
        Assert.Equal(exit, FrameAccessGrant.Run([FrameAccessGrant.Argument, User], new Group { Error = error }));

    [Fact]
    public void An_account_Windows_knows_as_something_else_is_refused_and_an_unknown_one_is_not()
    {
        Assert.Equal(87, FrameAccessGrant.Run([FrameAccessGrant.Argument, User], new Group { Type = false }));
        Assert.Equal(0, FrameAccessGrant.Run([FrameAccessGrant.Argument, User], new Group { Type = null }));
    }
}

public sealed class FpsCounterSettingsTests
{
    [Fact]
    public void The_counter_is_off_at_the_top_left_of_the_games_monitor()
    {
        var counter = new AppSettings().FpsCounter;

        Assert.False(counter.Enabled);
        Assert.True(counter.FollowGame);
        Assert.False(counter.AnyProgram);
        Assert.Equal(OverlayAnchor.TopLeft, counter.Placement.Anchor);
        Assert.Equal("#A4D007", counter.Color);
    }

    [Fact]
    public void Values_are_forced_into_range_and_old_files_load_unchanged()
    {
        string folder = Path.Combine(Path.GetTempPath(), "dc-fps-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "settings.json");
        File.WriteAllText(path, """{ "brightnessStep": 7, "timer": { "visible": true } }""");
        var old = new SettingsStore(path).Load();
        Assert.Equal((7, true, new FpsCounterSettings()), (old.BrightnessStep, old.Timer.Visible, old.FpsCounter));

        File.WriteAllText(path, """{ "fpsCounter": { "textSize": 900, "color": "x", "backgroundOpacity": -1, "placement": null } }""");
        var counter = new SettingsStore(path).Load().FpsCounter;
        Assert.Equal(
            (96, "#A4D007", 0, OverlayAnchor.TopLeft),
            (counter.TextSize, counter.Color, counter.BackgroundOpacity, counter.Placement.Anchor));

        File.WriteAllText(path, """{ "fpsCounter": null }""");
        Assert.Equal(new FpsCounterSettings(), new SettingsStore(path).Load().FpsCounter);
        Directory.Delete(folder, recursive: true);
    }

    [Fact]
    public void The_hotkey_has_no_default_and_is_stored_by_name()
    {
        Assert.True(HotkeyAction.TryParse("toggle-fps", out var action));
        Assert.Equal(HotkeyAction.ToggleFpsCounter, action);
        Assert.Equal("toggle-fps", action.ToString());
    }
}
