using DisplayCenter.Core.Ddc;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Profiles;
using DisplayCenter.Core.Sessions;
using DisplayCenter.Core.Simulation;
using Ids = DisplayCenter.Core.Features.FeatureCatalog.Ids;

namespace DisplayCenter.Core.Tests;

/// <summary>The VG27VQM fixes its sharpness while GameVisual is on Racing.</summary>
public sealed class SharpnessLockTests
{
    private const uint Racing = 5;
    private const uint Scenery = 2;
    private const string Capabilities = "(vcp(10 87 8A DC(01 02 05)))";

    private static SimulatedMonitor Monitor(uint mode)
    {
        var monitor = new SimulatedMonitor(Capabilities, new Dictionary<byte, VcpReply>
        {
            [Vcp.Brightness] = new(30, 100),
            [Vcp.Sharpness] = new(0, 100),
            [Vcp.Saturation] = new(100, 100),
            [Vcp.DisplayMode] = new(mode, 8),
        });
        monitor.WritableOnlyWhen(Vcp.Sharpness, Vcp.DisplayMode, 1, 2);
        return monitor;
    }

    private static async Task<MonitorSession> Refreshed(SimulatedMonitor monitor, string model = "AUS27EA")
    {
        var session = Samples.Session(monitor, model);
        await session.RefreshAsync().Soon();
        return session;
    }

    private static FeatureState State(MonitorSession session, string id = Ids.Sharpness) =>
        session.GetFeature(id)!.State;

    [Fact]
    public async Task In_racing_it_is_locked_and_nothing_is_written()
    {
        var monitor = Monitor(Racing);
        using var session = await Refreshed(monitor);

        Assert.Equal(FeatureState.Locked, State(session));
        Assert.Equal(SetOutcome.Locked, await session.SetAsync(Ids.Sharpness, 50).Soon());
        Assert.Empty(monitor.Writes);
        Assert.Equal(FeatureState.Confirmed, State(session, Ids.Saturation));
        Assert.Equal(FeatureState.Confirmed, State(session, Ids.Brightness));
    }

    [Fact]
    public async Task It_follows_the_mode_also_when_changed_at_the_monitor()
    {
        var monitor = Monitor(Racing);
        using var session = await Refreshed(monitor);
        var seen = new List<FeatureState>();
        session.ValueChanged += (_, e) =>
        {
            if (e.FeatureId == Ids.Sharpness)
            {
                seen.Add(State(session));
            }
        };

        monitor.SetValue(Vcp.DisplayMode, Scenery, 8);
        await session.RefreshAsync().Soon();
        Assert.Equal(FeatureState.Confirmed, State(session));

        monitor.SetValue(Vcp.DisplayMode, Racing, 8);
        await session.RefreshFeaturesAsync([Ids.Sharpness]).Soon();
        Assert.Equal(FeatureState.Locked, State(session));
        Assert.Equal([FeatureState.Confirmed, FeatureState.Locked], seen);
    }

    [Fact]
    public async Task An_unread_or_unreadable_mode_locks_nothing()
    {
        var monitor = Monitor(Racing);
        using var session = await Refreshed(monitor);
        monitor.OnCall = call =>
        {
            if (call.Code == Vcp.DisplayMode)
            {
                throw new DdcException("No answer.");
            }
        };

        await session.RefreshAsync().Soon();

        Assert.Equal(FeatureState.Confirmed, State(session));
    }

    [Theory]
    [InlineData("AUS2420")]
    [InlineData("AUS0000")]
    public async Task No_other_model_is_locked(string model)
    {
        using var session = await Refreshed(Monitor(Racing), model);

        Assert.Equal(FeatureState.Confirmed, State(session));
        Assert.Null(ModelFacts.LockedWhile(model, Ids.Sharpness));
    }

    [Theory]
    [InlineData(Scenery, SettingResult.Applied)]
    [InlineData(Racing, SettingResult.Locked)]
    public async Task A_profile_sets_the_mode_first_and_reports_what_the_mode_locks(uint mode, SettingResult sharpness)
    {
        var monitor = Monitor(mode == Racing ? Scenery : Racing);
        using var session = await Refreshed(monitor);
        var profile = new Profile
        {
            Id = "p",
            Name = "p",
            Monitors =
            [
                new(session.Id, "a", new Dictionary<string, uint> { [Ids.Sharpness] = 50, [Ids.GameVisual] = mode }),
            ],
        };

        var report = await new ProfileApplier(new() { Clock = new FakeClock() })
            .ApplyAsync(profile, [new(session, "a")]).Soon();

        var results = report.Monitors[0].Settings.ToDictionary(s => s.FeatureId, s => s.Result);
        Assert.Equal(SettingResult.Applied, results[Ids.GameVisual]);
        Assert.Equal(sharpness, results[Ids.Sharpness]);
        Assert.Equal(mode == Racing ? 0 : 1, monitor.Writes.Count(w => w.Code == Vcp.Sharpness));
    }
}
