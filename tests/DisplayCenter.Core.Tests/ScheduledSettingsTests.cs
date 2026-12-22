using DisplayCenter.Core.Ddc;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Profiles;
using DisplayCenter.Core.Scheduling;
using DisplayCenter.Core.Sessions;
using DisplayCenter.Core.Simulation;
using Ids = DisplayCenter.Core.Features.FeatureCatalog.Ids;

namespace DisplayCenter.Core.Tests;

/// <summary>What an entry turns into, and the order it is written in.</summary>
public sealed class ScheduledSettingsTests
{
    private const string Capabilities = "(vcp(10 E6(00 01 02 03 04)))";

    private static SimulatedMonitor Monitor(uint brightness, uint filter, uint maximum = 100) => new(
        Capabilities,
        new Dictionary<byte, VcpReply>
        {
            [Vcp.Brightness] = new(brightness, maximum),
            [Vcp.AsusBlueLight] = new(filter, 5),
        });

    private static async Task<ProfileTarget> Target(
        SimulatedMonitor monitor, string model = "AUS27EA", string instance = "1", bool experimental = false)
    {
        var session = new MonitorSession(
            new MonitorId(model, instance), monitor.Open,
            new() { Clock = new FakeClock(), AllowUnverified = experimental });
        await session.RefreshAsync().Soon();
        return new ProfileTarget(session, model);
    }

    private static ScheduleEntry Entry(int? brightness = null, int? filter = null) =>
        new() { Id = "e", Time = new(21, 0), Brightness = brightness, BlueLight = filter };

    private static async Task<ProfileReport> Apply(ScheduleEntry entry, params ProfileTarget[] targets)
    {
        var applier = new ProfileApplier(new() { Clock = new FakeClock() });
        return await applier.ApplyBehindAsync(ScheduledSettings.Build(entry, targets, null), targets).Soon();
    }

    private static byte[] Written(SimulatedMonitor monitor) => [.. monitor.Writes.Select(w => w.Code)];

    [Fact]
    public async Task Percent_becomes_the_monitors_own_scale_and_the_level_is_clamped()
    {
        var monitor = Monitor(10, 0, maximum: 200);
        var target = await Target(monitor);

        var settings = ScheduledSettings.Build(Entry(25, 9), [target], null).Monitors[0].Settings;

        Assert.Equal((50u, 4u), (settings[Ids.Brightness], settings[Ids.BlueLight]));
    }

    [Theory]
    [InlineData("AUS0000", false, false)]
    [InlineData("AUS0000", true, true)]
    [InlineData("AUS27EA", false, true)]
    public async Task The_filter_is_set_only_where_it_is_verified_or_experimental_features_are_on(
        string model, bool experimental, bool expected)
    {
        var target = await Target(Monitor(10, 0), model, experimental: experimental);

        var settings = ScheduledSettings.Build(Entry(20, 2), [target], null).Monitors[0].Settings;

        Assert.Equal(expected, settings.ContainsKey(Ids.BlueLight));
        Assert.True(settings.ContainsKey(Ids.Brightness));
    }

    [Fact]
    public async Task Going_into_the_night_the_brightness_is_written_before_the_filter()
    {
        var monitor = Monitor(80, 0);

        var report = await Apply(Entry(20, 2), await Target(monitor));

        Assert.True(report.Succeeded);
        Assert.Equal([Vcp.Brightness, Vcp.AsusBlueLight], Written(monitor));
    }

    [Fact]
    public async Task Coming_back_to_the_day_the_filter_goes_off_first_and_unlocks_the_brightness()
    {
        var monitor = Monitor(20, 2);
        monitor.WritableOnlyWhen(Vcp.Brightness, Vcp.AsusBlueLight, 0);

        var report = await Apply(Entry(80, 0), await Target(monitor));

        Assert.True(report.Succeeded);
        Assert.Equal([Vcp.AsusBlueLight, Vcp.Brightness], Written(monitor));
    }

    [Fact]
    public async Task What_the_filter_locks_is_reported_and_not_insisted_on()
    {
        var monitor = Monitor(80, 0);
        var target = await Target(monitor);
        monitor.WritableOnlyWhen(Vcp.Brightness, Vcp.AsusBlueLight, 0);
        monitor.Lock(Vcp.Brightness);

        var report = await Apply(Entry(20, 2), target);

        Assert.False(report.Succeeded);
        var results = report.Monitors[0].Settings.ToDictionary(s => s.FeatureId, s => s.Result);
        Assert.Equal(SettingResult.Locked, results[Ids.Brightness]);
        Assert.Equal(SettingResult.Applied, results[Ids.BlueLight]);
    }

    [Fact]
    public async Task Only_what_differs_is_written()
    {
        var monitor = Monitor(20, 2);

        var report = await Apply(Entry(20, 2), await Target(monitor));

        Assert.True(report.Succeeded);
        Assert.Empty(monitor.Writes);
    }

    [Fact]
    public async Task An_entry_reaches_the_chosen_monitors_only()
    {
        var first = await Target(Monitor(80, 0), instance: "1");
        var second = await Target(Monitor(80, 0), "AUS2420", "2");
        var entry = Entry(20) with
        {
            Monitors = [new(second.Session.Id, "VG24V"), new(new MonitorId("GONE", "9"), "Gone")],
        };

        Assert.Equal([second], ScheduledSettings.Targets(entry, [first, second]));
        Assert.Equal([first, second], ScheduledSettings.Targets(Entry(20), [first, second]));
    }

    [Fact]
    public async Task A_profile_entry_applies_the_profile_to_the_targets_and_a_lost_profile_does_nothing()
    {
        var monitor = Monitor(80, 0);
        var target = await Target(monitor);
        var stored = new Profile
        {
            Id = "p",
            Name = "Night",
            Monitors = [new(target.Session.Id, "a", new Dictionary<string, uint> { [Ids.Brightness] = 7 })],
        };
        var entry = Entry() with { ProfileId = "p" };

        Assert.Equal(7u, ScheduledSettings.Build(entry, [target], stored).Monitors[0].Settings[Ids.Brightness]);
        Assert.Empty(ScheduledSettings.Build(entry, [target], null).Monitors);
    }

    [Fact]
    public async Task A_scheduled_apply_waits_for_the_users_and_the_user_cancels_it()
    {
        var monitor = Monitor(80, 0);
        var target = await Target(monitor);
        var applier = new ProfileApplier(new() { Clock = new FakeClock() });
        Profile Brightness(string id, uint value) => new()
        {
            Id = id,
            Name = id,
            Monitors = [new(target.Session.Id, "a", new Dictionary<string, uint> { [Ids.Brightness] = value })],
        };

        monitor.Latency = TimeSpan.FromMilliseconds(100);
        var user = applier.ApplyAsync(Brightness("user", 30), [target]);
        var scheduled = applier.ApplyBehindAsync(Brightness("schedule", 40), [target]);

        Assert.True((await user.Soon()).Succeeded);
        Assert.True((await scheduled.Soon()).Succeeded);
        Assert.Equal([30u, 40u], monitor.Writes.Select(w => w.Value));
    }
}
