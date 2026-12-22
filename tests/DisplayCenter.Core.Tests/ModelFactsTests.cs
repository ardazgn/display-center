using DisplayCenter.Core.Capabilities;
using DisplayCenter.Core.Ddc;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Sessions;
using DisplayCenter.Core.Simulation;
using Ids = DisplayCenter.Core.Features.FeatureCatalog.Ids;

namespace DisplayCenter.Core.Tests;

public sealed class ModelFactsTests
{
    /// <summary>Lists neither 0xEE nor anything else unusual, like the VG27VQM's string.</summary>
    private const string Listed = "(vcp(10 DC(01 05) E5(00 01 02 03)))";

    private static SimulatedMonitor Monitor(VcpReply? elmb, string capabilities = Listed)
    {
        var values = new Dictionary<byte, VcpReply>
        {
            [Vcp.Brightness] = new(30, 100),
            [Vcp.DisplayMode] = new(5, 8),
            [Vcp.AsusShadowBoost] = new(0, 3),
        };
        if (elmb is { } reply)
        {
            values[Vcp.AsusElmb] = reply;
        }

        return new SimulatedMonitor(capabilities, values);
    }

    private static async Task<MonitorSession> Refreshed(SimulatedMonitor monitor, string model = "AUS27EA")
    {
        var session = Samples.Session(
            monitor, model, new() { Clock = new FakeClock(), AllowUnverified = true });
        await session.RefreshAsync().Soon();
        return session;
    }

    [Fact]
    public async Task An_unlisted_code_that_answers_is_offered_as_experimental()
    {
        var monitor = Monitor(new(0, 1));
        using var session = await Refreshed(monitor);

        var elmb = session.GetFeature(Ids.Elmb)!;
        Assert.Equal((FeatureState.Confirmed, 0u, false), (elmb.State, elmb.Value!.Value, elmb.IsVerified));
        Assert.Equal(Ids.Elmb, session.Features[^1].Definition.Id);
        Assert.Empty(monitor.Writes);
    }

    [Fact]
    public async Task An_unlisted_code_that_does_not_answer_is_not_offered()
    {
        var monitor = Monitor(elmb: null);
        var announced = new List<string>();
        using var session = Samples.Session(
            monitor, options: new() { Clock = new FakeClock(), AllowUnverified = true });
        session.ValueChanged += (_, e) => announced.Add(e.FeatureId);
        await session.RefreshAsync().Soon();

        Assert.Null(session.GetFeature(Ids.Elmb));
        Assert.DoesNotContain(session.Features, f => f.Definition.Id == Ids.Elmb);
        Assert.DoesNotContain(Ids.Elmb, announced);
        Assert.Equal(SetOutcome.NotSupported, await session.SetAsync(Ids.Elmb, 1).Soon());
        Assert.Empty(monitor.Writes);

        // It is asked again at the next refresh, so one missed read does not lose it for good.
        monitor.SetValue(Vcp.AsusElmb, 0, 1);
        await session.RefreshAsync().Soon();
        Assert.NotNull(session.GetFeature(Ids.Elmb));
    }

    [Fact]
    public async Task A_maximum_of_zero_locks_it()
    {
        var monitor = Monitor(new(0, 0));
        using var session = await Refreshed(monitor);

        Assert.Equal(FeatureState.Locked, session.GetFeature(Ids.Elmb)!.State);
        Assert.Equal(SetOutcome.Locked, await session.SetAsync(Ids.Elmb, 1).Soon());
        Assert.Empty(monitor.Writes);
    }

    [Fact]
    public async Task The_other_settings_are_read_again_after_it_is_written()
    {
        var monitor = Monitor(new(0, 1));
        using var session = await Refreshed(monitor);
        monitor.SetValue(Vcp.Brightness, 12, 100);
        monitor.Lock(Vcp.AsusShadowBoost);

        Assert.Equal(SetOutcome.Applied, await session.SetAsync(Ids.Elmb, 1).Soon());
        await session.FlushAsync().Soon();

        Assert.Equal(12u, session.GetFeature(Ids.Brightness)!.Value);
        Assert.Equal(FeatureState.Locked, session.GetFeature(Ids.ShadowBoost)!.State);
    }

    [Theory]
    [InlineData("AUS2420")]
    [InlineData("AUS0000")]
    public async Task No_other_model_is_asked(string model)
    {
        var monitor = Monitor(new(0, 1));
        using var session = await Refreshed(monitor, model);

        Assert.Null(session.GetFeature(Ids.Elmb));
        Assert.Empty(ModelFacts.UnlistedCodes(model));
    }

    [Fact]
    public void A_listed_code_is_not_added_twice_and_standard_only_skips_it()
    {
        var listed = FeatureCatalog.Discover(
            CapabilitiesParser.Parse("(vcp(10 EE(00 01)))"), isAsus: true, "AUS27EA");
        Assert.False(listed.Single(f => f.Definition.Id == Ids.Elmb).OnlyIfAnswered);

        var standard = FeatureCatalog.Discover(CapabilitiesParser.Parse(Listed), isAsus: false, "AUS27EA");
        Assert.DoesNotContain(standard, f => f.Definition.Id == Ids.Elmb);
    }

    [Theory]
    [InlineData("AUS27EA", 3u, "asus.shadow-boost.dynamic")]
    [InlineData("AUS27EA", 2u, null)]
    [InlineData("AUS27EA", 0u, null)]
    [InlineData("AUS2420", 3u, null)]
    [InlineData("AUS0000", 3u, null)]
    [InlineData(null, 3u, null)]
    public void Only_the_vg27vqm_has_a_named_shadow_boost_level(string? model, uint value, string? expected)
    {
        Assert.Equal(expected, ModelFacts.ValueName(model, Ids.ShadowBoost, value));
        Assert.Null(ModelFacts.ValueName(model, Ids.Overdrive, value));
    }
}
