using DisplayCenter.Core.Ddc;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Profiles;
using DisplayCenter.Core.Sessions;
using DisplayCenter.Core.Simulation;
using Ids = DisplayCenter.Core.Features.FeatureCatalog.Ids;

namespace DisplayCenter.Core.Tests;

public class ProfileApplierTests
{
    private const uint Racing = 5;
    private const uint Cinema = 1;
    private const uint Warm = 0x05;
    private const uint User = 0x0B;

    [Fact]
    public async Task Only_differing_values_are_written_and_a_second_run_writes_nothing()
    {
        var monitor = Vg27();
        using var session = await Open(monitor);
        var profile = For(session, (Ids.Brightness, 40), (Ids.Contrast, 80), (Ids.Volume, 50));

        var report = await Apply(Applier(), profile, session);

        Assert.True(report.Succeeded);
        Assert.Equal(
            [(Ids.Brightness, SettingResult.Applied), (Ids.Contrast, SettingResult.AlreadySet), (Ids.Volume, SettingResult.AlreadySet)],
            Results(report));
        Assert.Equal([(Vcp.Brightness, 40u)], Writes(monitor));

        report = await Apply(Applier(), profile, session);

        Assert.All(Results(report), r => Assert.Equal(SettingResult.AlreadySet, r.Result));
        Assert.Single(monitor.Writes);
    }

    [Fact]
    public async Task A_value_changed_on_the_monitor_itself_is_noticed_before_comparing()
    {
        var monitor = Vg27();
        using var session = await Open(monitor);
        monitor.SetValue(Vcp.Brightness, 10, 100); // by the monitor's own buttons

        await Apply(Applier(), For(session, (Ids.Brightness, 70)), session);

        Assert.Equal([(Vcp.Brightness, 70u)], Writes(monitor));
    }

    [Fact]
    public async Task Modes_go_first_and_the_rest_is_compared_with_what_the_new_mode_brings()
    {
        var monitor = Vg27();
        // Cinema remembers its own preset, brightness and contrast.
        monitor.SetStoredValue(Vcp.DisplayMode, Cinema, Vcp.ColorPreset, 0x06, 0x0B);
        monitor.SetStoredValue(Vcp.DisplayMode, Cinema, Vcp.Brightness, 90, 100);
        monitor.SetStoredValue(Vcp.DisplayMode, Cinema, Vcp.Contrast, 55, 100);
        using var session = await Open(monitor);
        var clock = new FakeClock();

        // Brightness equals Racing's value and differs from Cinema's; contrast the other way round.
        var profile = For(
            session, (Ids.Contrast, 55), (Ids.Brightness, 70), (Ids.ColorPreset, User), (Ids.GameVisual, Cinema));
        var report = await Apply(new(new() { Clock = clock }), profile, session);

        Assert.True(report.Succeeded);
        Assert.Equal(
            [(Vcp.DisplayMode, Cinema), (Vcp.ColorPreset, User), (Vcp.Brightness, 70u)], Writes(monitor));
        Assert.Equal(2, clock.Delays.Count(d => d == TimeSpan.FromSeconds(1)));

        // Racing was left alone.
        await session.SetAsync(Ids.GameVisual, Racing).Soon();
        Assert.Equal((70u, 80u, Warm), (
            monitor.CurrentValue(Vcp.Brightness),
            monitor.CurrentValue(Vcp.Contrast),
            monitor.CurrentValue(Vcp.ColorPreset)));
    }

    [Fact]
    public async Task Gains_are_written_after_the_user_preset_that_makes_them_work()
    {
        var monitor = Vg27();
        using var session = await Open(monitor);

        var report = await Apply(Applier(), For(session, (Ids.RedGain, 90), (Ids.ColorPreset, User)), session);

        Assert.True(report.Succeeded);
        Assert.Equal([(Vcp.ColorPreset, User), (Vcp.RedGain, 90u)], Writes(monitor));
    }

    [Fact]
    public async Task Gains_that_do_not_take_in_a_fixed_preset_are_reported_as_failed()
    {
        var monitor = Vg27();
        using var session = await Open(monitor);

        var report = await Apply(Applier(), For(session, (Ids.RedGain, 90), (Ids.Brightness, 30)), session);

        Assert.False(report.Succeeded);
        Assert.Equal([(Ids.Brightness, SettingResult.Applied), (Ids.RedGain, SettingResult.Failed)], Results(report));
    }

    [Fact]
    public async Task A_setting_undone_by_a_later_write_is_not_claimed_as_applied()
    {
        var monitor = Vg27();
        using var session = await Open(monitor);
        monitor.OnCall = c =>
        {
            if (c.Operation == SimulatedOperation.Write && c.Code == Vcp.AudioVolume)
            {
                monitor.SetValue(Vcp.Brightness, 100, 100);
            }
        };

        var report = await Apply(Applier(), For(session, (Ids.Brightness, 30), (Ids.Volume, 10)), session);

        Assert.Equal([(Ids.Brightness, SettingResult.Failed), (Ids.Volume, SettingResult.Applied)], Results(report));
    }

    [Fact]
    public async Task Nothing_is_written_into_the_wrong_mode_when_the_mode_cannot_be_set()
    {
        var monitor = Vg27();
        monitor.IgnoreWrites(Vcp.DisplayMode);
        using var session = await Open(monitor);
        var profile = For(
            session, (Ids.GameVisual, Cinema), (Ids.ColorPreset, User), (Ids.Brightness, 30), (Ids.Contrast, 80));

        var report = await Apply(Applier(), profile, session);

        Assert.Equal(
            [
                (Ids.GameVisual, SettingResult.Failed), (Ids.ColorPreset, SettingResult.Skipped),
                (Ids.Brightness, SettingResult.Skipped), (Ids.Contrast, SettingResult.AlreadySet),
            ],
            Results(report));
        Assert.Equal([(Vcp.DisplayMode, Cinema)], Writes(monitor));
    }

    [Fact]
    public async Task Unverified_features_are_applied_only_if_the_session_allows_them()
    {
        var monitor = Vg27();
        using var session = await Open(monitor, "AUS0000", allowUnverified: false);

        var report = await Apply(Applier(), For(session, (Ids.BlueLight, 2), (Ids.Brightness, 30)), session);

        Assert.Equal(
            [(Ids.Brightness, SettingResult.Applied), (Ids.BlueLight, SettingResult.Unverified)], Results(report));
        Assert.Equal([(Vcp.Brightness, 30u)], Writes(monitor));

        // A mode that is already right needs no permission and holds nothing back.
        report = await Apply(Applier(), For(session, (Ids.GameVisual, Racing), (Ids.Brightness, 20)), session);
        Assert.True(report.Succeeded);
    }

    [Fact]
    public async Task Locked_missing_and_forbidden_settings_are_each_reported()
    {
        var monitor = Vg27();
        monitor.Lock(Vcp.AsusShadowBoost);
        using var session = await Open(monitor);
        var profile = For(
            session,
            (Ids.ShadowBoost, 1), (Ids.Gamma, 0x7800), (Ids.Input, 0x11), ("from-the-future", 1),
            (Ids.ColorPreset, 0x01));

        var report = await Apply(Applier(), profile, session);

        var results = Results(report).ToDictionary(r => r.Feature, r => r.Result);
        Assert.Equal(SettingResult.Locked, results[Ids.ShadowBoost]);
        Assert.Equal(SettingResult.NotSupported, results[Ids.Gamma]);
        Assert.Equal(SettingResult.NotSupported, results[Ids.Input]);
        Assert.Equal(SettingResult.NotSupported, results["from-the-future"]);
        Assert.Equal(SettingResult.NotSupported, results[Ids.ColorPreset]); // sRGB is not listed here
        Assert.Empty(monitor.Writes);
    }

    [Fact]
    public async Task A_setting_unlocked_by_a_later_write_gets_a_second_try()
    {
        var monitor = Vg27();
        monitor.Lock(Vcp.Contrast);
        monitor.OnCall = c =>
        {
            if (c.Operation == SimulatedOperation.Write && c.Code == Vcp.AsusBlueLight)
            {
                monitor.Unlock(Vcp.Contrast);
            }
        };
        using var session = await Open(monitor);

        var report = await Apply(Applier(), For(session, (Ids.Contrast, 40), (Ids.BlueLight, 2)), session);

        Assert.True(report.Succeeded);
        Assert.Equal([(Vcp.AsusBlueLight, 2u), (Vcp.Contrast, 40u)], Writes(monitor));
    }

    [Fact]
    public async Task An_unreachable_monitor_is_reported_without_writing_blind()
    {
        var monitor = Vg27();
        using var session = await Open(monitor);
        monitor.FailNextCalls(10_000);

        var report = await Apply(Applier(), For(session, (Ids.Brightness, 30), (Ids.GameVisual, Cinema)), session);

        Assert.All(Results(report), r => Assert.NotEqual(SettingResult.Applied, r.Result));
        Assert.False(report.Succeeded);
        Assert.Empty(monitor.Writes);
    }

    [Fact]
    public async Task A_dry_run_is_reported_as_one()
    {
        var monitor = Vg27();
        using var session = Samples.Session(
            monitor, options: new() { Clock = new FakeClock(), Guard = new() { DryRun = true } });
        await session.RefreshAsync().Soon();

        var report = await Apply(Applier(), For(session, (Ids.Brightness, 30)), session);

        Assert.Equal([(Ids.Brightness, SettingResult.DryRun)], Results(report));
        Assert.Empty(monitor.Writes);
    }

    [Fact]
    public async Task A_session_closed_underneath_is_reported_as_failed()
    {
        var session = await Open(Vg27());
        var profile = For(session, (Ids.Brightness, 30));
        session.Dispose();

        var report = await Apply(Applier(), profile, session);

        Assert.Equal([(Ids.Brightness, SettingResult.Failed)], Results(report));
    }

    [Fact]
    public async Task A_session_that_was_never_read_is_read_first()
    {
        var monitor = Vg27();
        using var session = Session(monitor, "AUS27EA", allowUnverified: true);

        var report = await Apply(Applier(), For(session, (Ids.Brightness, 30)), session);

        Assert.True(report.Succeeded);
    }

    [Fact]
    public async Task Monitors_run_in_parallel_and_absent_ones_are_reported()
    {
        var slow = Vg27();
        var fast = Vg27();
        using var first = await Open(slow);
        using var second = await Open(fast, model: "AUS2420");
        var profile = new Profile
        {
            Id = "p",
            Name = "Both",
            Monitors =
            [
                new(first.Id, "Slow", new Dictionary<string, uint> { [Ids.Brightness] = 30 }),
                new(new("DEL1234", "77"), "Office", new Dictionary<string, uint> { [Ids.Contrast] = 30 }),
            ],
            AllMonitors = new Dictionary<string, uint> { [Ids.Brightness] = 20 },
        };
        using var gate = new Gate(slow, c => c.Operation == SimulatedOperation.Write);

        var task = new ProfileApplier(new() { Clock = new FakeClock() })
            .ApplyAsync(profile, [new(first, "Slow"), new(second, "Fast")]);
        gate.WaitUntilHeld();
        Assert.True(SpinWait.SpinUntil(() => fast.Writes.Count == 1, TimeSpan.FromSeconds(10)));
        gate.Release();
        var report = await task.Soon();

        Assert.Equal(30u, slow.CurrentValue(Vcp.Brightness));
        Assert.Equal(20u, fast.CurrentValue(Vcp.Brightness));
        var absent = Assert.Single(report.Monitors, m => m.Name == "Office");
        Assert.Equal(SettingResult.MonitorAbsent, Assert.Single(absent.Settings).Result);
        Assert.True(report.Succeeded);
    }

    [Fact]
    public async Task A_new_profile_cancels_what_is_left_of_the_running_one()
    {
        var monitor = Vg27();
        using var session = await Open(monitor);
        var applier = new ProfileApplier(new() { Clock = new FakeClock() });
        using var gate = new Gate(monitor, c => c.Operation == SimulatedOperation.Write);

        var first = applier.ApplyAsync(
            For(session, (Ids.Brightness, 10), (Ids.Contrast, 10), (Ids.Volume, 10)), [new(session, "VG")]);
        gate.WaitUntilHeld();
        var second = applier.ApplyAsync(For(session, (Ids.Brightness, 60), (Ids.Contrast, 60)), [new(session, "VG")]);
        gate.Release();
        var cancelled = await first.Soon();
        var finished = await second.Soon();

        Assert.Equal(
            [(Ids.Brightness, SettingResult.Applied), (Ids.Contrast, SettingResult.Cancelled), (Ids.Volume, SettingResult.Cancelled)],
            Results(cancelled));
        Assert.True(finished.Succeeded);
        Assert.Equal(
            [(Vcp.Brightness, 10u), (Vcp.Brightness, 60u), (Vcp.Contrast, 60u)], Writes(monitor));
    }

    [Fact]
    public async Task A_caller_can_cancel()
    {
        var monitor = Vg27();
        using var session = await Open(monitor);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        var report = await new ProfileApplier()
            .ApplyAsync(For(session, (Ids.Brightness, 10)), [new(session, "VG")], cancelled.Token)
            .Soon();

        Assert.Equal([(Ids.Brightness, SettingResult.Cancelled)], Results(report));
        Assert.Empty(monitor.Writes);
    }

    [Fact]
    public async Task Capture_keeps_only_chosen_confirmed_and_permitted_settings()
    {
        var monitor = Vg27();
        monitor.Lock(Vcp.Contrast);
        using var session = await Open(monitor, "AUS0000", allowUnverified: false);
        monitor.SetValue(Vcp.Brightness, 33, 100);
        string[] chosen = [Ids.Brightness, Ids.Contrast, Ids.Input, Ids.GameVisual, Ids.Gamma];

        var profile = await ProfileCapture.CaptureAsync(" Night ", [new(session, "VG")], chosen).Soon();

        Assert.Equal("Night", profile.Name);
        var stored = Assert.Single(profile.Monitors);
        Assert.Equal((session.Id, "VG"), (stored.Id, stored.Name));
        Assert.Equal([new KeyValuePair<string, uint>(Ids.Brightness, 33)], stored.Settings);
        Assert.Empty(monitor.Writes);

        using var experimental = await Open(monitor);
        profile = await ProfileCapture.CaptureAsync("Night", [new(experimental, "VG")], chosen).Soon();
        Assert.Equal(Racing, Assert.Single(profile.Monitors).Settings[Ids.GameVisual]);
    }

    [Fact]
    public async Task Applying_a_captured_value_above_the_maximum_writes_nothing()
    {
        var monitor = new SimulatedMonitor(
            HardwareSampleTests.Vg24V, new Dictionary<byte, VcpReply> { [Vcp.Sharpness] = new(125, 100) });
        using var session = await Open(monitor, model: "AUS2420");

        var profile = await ProfileCapture.CaptureAsync("p", [new(session, "VG24V")], [Ids.Sharpness]).Soon();
        var report = await Apply(Applier(), profile, session);

        Assert.Equal([(Ids.Sharpness, SettingResult.AlreadySet)], Results(report));
        Assert.Empty(monitor.Writes);
    }

    [Fact]
    public async Task The_active_profile_is_the_most_specific_one_that_matches()
    {
        using var session = await Open(Vg27());
        MonitorSnapshot[] now = [new(session.Id, session.Features)];
        var broad = For(session, (Ids.Brightness, 70)) with { Id = "broad" };
        var narrow = For(session, (Ids.Brightness, 70), (Ids.Contrast, 80), (Ids.Gamma, 0x7800)) with { Id = "narrow" };
        var other = For(session, (Ids.Brightness, 70), (Ids.Contrast, 1)) with { Id = "other" };

        Assert.True(ProfileMatcher.IsActive(narrow, now)); // gamma does not exist here
        Assert.False(ProfileMatcher.IsActive(other, now));
        Assert.False(ProfileMatcher.IsActive(For(session, (Ids.Gamma, 0x7800)), now));
        Assert.False(ProfileMatcher.IsActive(broad, []));

        Assert.True(ProfileMatcher.Differs(other, now));
        Assert.False(ProfileMatcher.Differs(narrow, now));
        Assert.False(ProfileMatcher.Differs(other, []));
        MonitorSnapshot[] unread =
            [.. now.Select(m => m with { Features = [.. m.Features.Select(f => f with { State = FeatureState.Unknown })] })];
        Assert.False(ProfileMatcher.Differs(other, unread));
        Assert.Equal("narrow", ProfileMatcher.FindActive([broad, other, narrow], now)!.Id);
    }

    [Fact]
    public void Next_profile_wraps_around()
    {
        Profile[] profiles = [Named("a"), Named("b")];

        Assert.Equal("b", ProfileMatcher.Next(profiles, "a")!.Id);
        Assert.Equal("a", ProfileMatcher.Next(profiles, "b")!.Id);
        Assert.Equal("a", ProfileMatcher.Next(profiles, null)!.Id);
        Assert.Null(ProfileMatcher.Next([], "a"));

        static Profile Named(string id) => new() { Id = id, Name = id };
    }

    [Fact]
    public void A_monitor_without_a_serial_number_is_found_on_another_port()
    {
        var stored = Stored(new("AUS27EA", @"\\?\DISPLAY#AUS27EA#port1"));
        var moved = new MonitorId("AUS27EA", @"\\?\DISPLAY#AUS27EA#port2");

        Assert.Contains(moved, stored.Assign([moved]).Connected.Keys);

        // Two candidates: guessing could give the settings to the wrong one.
        var other = new MonitorId("AUS27EA", @"\\?\DISPLAY#AUS27EA#port3");
        Assert.Empty(stored.Assign([moved, other]).Connected);
        Assert.Single(stored.Assign([moved, other]).Absent);
    }

    [Fact]
    public void A_different_serial_number_is_a_different_monitor()
    {
        var assignment = Stored(new("AUS27EA", "SERIAL-A")).Assign([new("AUS27EA", "SERIAL-B")]);

        Assert.Empty(assignment.Connected);
        Assert.Single(assignment.Absent);
    }

    private static Profile Stored(MonitorId id) => new()
    {
        Id = "p",
        Name = "p",
        Monitors = [new(id, "VG", new Dictionary<string, uint> { [Ids.Brightness] = 1 })],
    };

    /// <summary>A VG27VQM in Racing mode on the 6500K preset, where the gains do nothing.</summary>
    private static SimulatedMonitor Vg27()
    {
        var monitor = new SimulatedMonitor(HardwareSampleTests.Vg27Vqm, new Dictionary<byte, VcpReply>
        {
            [Vcp.Brightness] = new(70, 100),
            [Vcp.Contrast] = new(80, 100),
            [Vcp.ColorPreset] = new(Warm, 0x0B),
            [Vcp.RedGain] = new(100, 100),
            [Vcp.GreenGain] = new(100, 100),
            [Vcp.BlueGain] = new(100, 100),
            [Vcp.InputSource] = new(0x0F, 0x14),
            [Vcp.AudioVolume] = new(50, 100),
            [Vcp.DisplayMode] = new(Racing, 8),
            [Vcp.AsusBlueLight] = new(0, 5),
            [Vcp.AsusShadowBoost] = new(0, 3),
        });
        monitor.RememberPerMode(Vcp.DisplayMode, Vcp.ColorPreset, Vcp.Brightness, Vcp.Contrast);
        foreach (byte gain in new[] { Vcp.RedGain, Vcp.GreenGain, Vcp.BlueGain })
        {
            monitor.WritableOnlyWhen(gain, Vcp.ColorPreset, User);
        }

        return monitor;
    }

    private static MonitorSession Session(SimulatedMonitor monitor, string model, bool allowUnverified) =>
        Samples.Session(monitor, model, new() { Clock = new FakeClock(), AllowUnverified = allowUnverified });

    private static async Task<MonitorSession> Open(
        SimulatedMonitor monitor, string model = "AUS27EA", bool allowUnverified = true)
    {
        var session = Session(monitor, model, allowUnverified);
        await session.RefreshAsync().Soon();
        return session;
    }

    private static Profile For(MonitorSession session, params (string Id, uint Value)[] settings) => new()
    {
        Id = "p",
        Name = "p",
        Monitors = [new(session.Id, "VG", settings.ToDictionary(s => s.Id, s => s.Value))],
    };

    private static ProfileApplier Applier() => new(new() { Clock = new FakeClock() });

    private static Task<ProfileReport> Apply(ProfileApplier applier, Profile profile, MonitorSession session) =>
        applier.ApplyAsync(profile, [new(session, "VG")]).Soon();

    private static List<(string Feature, SettingResult Result)> Results(ProfileReport report) =>
        report.Monitors.SelectMany(m => m.Settings).Select(s => (s.FeatureId, s.Result)).ToList();

    private static List<(byte Code, uint Value)> Writes(SimulatedMonitor monitor) =>
        monitor.Writes.Select(w => (w.Code, w.Value)).ToList();
}
