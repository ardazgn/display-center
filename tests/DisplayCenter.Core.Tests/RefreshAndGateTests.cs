using System.Collections.Frozen;
using DisplayCenter.Core.Ddc;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Sessions;
using DisplayCenter.Core.Simulation;
using Ids = DisplayCenter.Core.Features.FeatureCatalog.Ids;

namespace DisplayCenter.Core.Tests;

public class RefreshAndGateTests
{
    [Fact]
    public async Task A_refresh_gives_up_after_two_unreachable_features()
    {
        var monitor = Samples.Asus();
        using var session = Samples.Session(monitor);
        await session.RefreshAsync().Soon();
        monitor.FailNextCalls(int.MaxValue);
        int before = monitor.CallCount;

        Assert.False(await session.RefreshAsync().Soon());

        // Two features, each four attempts on the old handle and four on a new one.
        Assert.Equal(16, monitor.CallCount - before);
        Assert.All(session.Features, f => Assert.Equal(FeatureState.Failed, f.State));
        Assert.Equal(70u, session.GetFeature(Ids.Brightness)!.Value);
    }

    [Fact]
    public async Task An_unreachable_monitor_still_lists_its_features()
    {
        var monitor = Samples.Asus();
        monitor.FailNextCalls(int.MaxValue);
        using var session = Samples.Session(
            monitor, options: new() { Clock = new FakeClock(), CachedCapabilities = Samples.Pg32Ucwm });
        var announced = new List<string>();
        session.ValueChanged += (_, e) => announced.Add(e.FeatureId);

        Assert.False(await session.RefreshAsync().Soon());

        Assert.Equal(16, monitor.CallCount);
        Assert.Equal(session.Features.Count, announced.Count);
        Assert.All(session.Features, f => Assert.Equal(FeatureState.Unknown, f.State));
    }

    [Fact]
    public async Task Unsupported_codes_do_not_stop_a_refresh()
    {
        // Contrast, input and color preset are advertised but not there.
        var values = Samples.Values();
        values.Remove(Vcp.Contrast);
        values.Remove(Vcp.InputSource);
        values.Remove(Vcp.ColorPreset);
        var monitor = new SimulatedMonitor(Samples.Pg32Ucwm, values);
        using var session = Samples.Session(monitor);

        Assert.True(await session.RefreshAsync().Soon());

        Assert.Equal(FeatureState.Unknown, session.GetFeature(Ids.Contrast)!.State);
        Assert.Equal(FeatureState.Confirmed, session.GetFeature(Ids.Sharpness)!.State);
        Assert.Equal(1 + session.Features.Count, monitor.CallCount); // capabilities, then one read each
    }

    [Theory]
    [InlineData("AUS27EA")]
    [InlineData("AUS2420")]
    public void Nothing_is_verified_yet_on_the_known_models(string model)
    {
        foreach (var definition in FeatureCatalog.All)
        {
            Assert.Equal(!definition.IsAsus, VerifiedFeatures.IsVerified(model, definition));
        }
    }

    [Fact]
    public void A_table_entry_verifies_exactly_that_feature_on_that_model()
    {
        var table = new Dictionary<string, FrozenSet<string>>
        {
            ["AUS27EA"] = new[] { Ids.BlueLight }.ToFrozenSet(),
        };

        Assert.True(VerifiedFeatures.IsVerified(table, "AUS27EA", FeatureCatalog.Get(Ids.BlueLight)));
        Assert.False(VerifiedFeatures.IsVerified(table, "AUS27EA", FeatureCatalog.Get(Ids.Elmb)));
        Assert.False(VerifiedFeatures.IsVerified(table, "AUS2420", FeatureCatalog.Get(Ids.BlueLight)));
        Assert.False(VerifiedFeatures.IsVerified(table, null, FeatureCatalog.Get(Ids.BlueLight)));
    }

    [Fact]
    public async Task Unverified_features_are_marked_and_not_written_by_default()
    {
        var monitor = Samples.Asus();
        using var session = Samples.Session(monitor);
        await session.RefreshAsync().Soon();

        Assert.True(session.GetFeature(Ids.Brightness)!.IsVerified);
        Assert.False(session.GetFeature(Ids.BlueLight)!.IsVerified);
        Assert.False(session.GetFeature(Ids.GameVisual)!.IsVerified);

        Assert.Equal(SetOutcome.Unverified, await session.SetAsync(Ids.BlueLight, 2).Soon());
        Assert.Equal(SetOutcome.Unverified, await session.SetAsync(Ids.GameVisual, 1, confirmed: true).Soon());
        Assert.Empty(monitor.Writes);
        Assert.Equal(FeatureState.Confirmed, session.GetFeature(Ids.BlueLight)!.State);
    }

    [Fact]
    public async Task Experimental_sessions_may_write_unverified_features()
    {
        var monitor = Samples.Asus();
        using var session = Samples.Session(monitor, options: Samples.Experimental());
        await session.RefreshAsync().Soon();

        Assert.Equal(SetOutcome.Applied, await session.SetAsync(Ids.BlueLight, 2).Soon());
    }
}
