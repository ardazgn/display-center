using DisplayCenter.Core.Capabilities;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Sessions;
using DisplayCenter.Core.Simulation;
using Ids = DisplayCenter.Core.Features.FeatureCatalog.Ids;

namespace DisplayCenter.Core.Tests;

/// <summary>Capabilities strings read from real monitors; see docs/hardware.</summary>
public class HardwareSampleTests
{
    internal const string Vg27Vqm =
        "(prot(monitor) type(LCD)model(VG27VQM) cmds(01 02 03 07 0C F3) vcp(02 04 05 08 10 12 14(05 06 08 0B)" +
        " 16 18 1A 52 60(03 0F 11) 62 86(02 0B) 87(00 0A 14 1E 28 32 3C 46 50 5A 64) 8A 8D(01 02) 90AC AE B5(" +
        "00 01) B6 C6 C8 CC(01 02 03 04 05 06 07 08 09 0A 0C 0D 11 12 14 1A 1E 1F 23 26 27) D6(01 05) DC(01 0" +
        "2 03 04 05 06 07 08) DF E0(00 01 02 03 04 05) E1(00 01) E2(00 01) E3(00 01 02 03 04 05 06) E4(00 01 " +
        "02 03 04 05) E5(00 01 02 03) E6(00 01 02 03 04) E7(00 01) E8(01 02 03 04) E9(FE) EA(00 01 02) EB(00 " +
        "01 02 03 04 05 06 07) EC(01) EFF0(00 01) F1(00 01) F2(FE) F3(FE) F4(FE) F5(FE) F6(FE) F8(01 02))mccs" +
        "_ver(2.2)asset_eep(32)mpu(01)mswhql(1))";

    internal const string Vg24V =
        "(prot(monitor)type(lcd)model(VG24VQ)cmds(01 02 03 07 0C 4E F3 E3)vcp(02 04 05 08 0B 0C 10 12 14(01 0" +
        "4 05 06 08 0B) 16 18 1A 52 60(0F 11 12) 6C 6E 70 87 AC AE B6 C0 C6 C8 C9 CA F0(00 01) CC(00 01 02 03" +
        " 04 0A 05 06 07 08 09 0A 0C 0D 11 12 14 1A 1E 1F 23 23 EF) 62FF)mswhql(1)mccs_ver(2.1)asset_eep(32)m" +
        "pu_ver(01))";

    [Fact]
    public void The_vg27vqm_string_is_parsed()
    {
        var parsed = CapabilitiesParser.Parse(Vg27Vqm);

        Assert.Equal("VG27VQM", parsed.Model);
        Assert.Equal("2.2", parsed.MccsVersion);
        Assert.Equal([0x03, 0x0F, 0x11], parsed.Codes[Vcp.InputSource]);

        // Written without a space in the string.
        Assert.Contains((byte)0x90, parsed.Codes.Keys);
        Assert.Contains((byte)0xAC, parsed.Codes.Keys);
        Assert.Empty(parsed.Codes[0xEF]);
        Assert.Equal([0, 1], parsed.Codes[0xF0]);

        Assert.DoesNotContain(Vcp.AsusElmb, parsed.Codes.Keys);
        Assert.DoesNotContain(Vcp.Gamma, parsed.Codes.Keys);
        Assert.Equal([0, 1, 2, 3], parsed.Codes[Vcp.AsusShadowBoost]);
    }

    [Fact]
    public void The_vg24v_string_is_parsed()
    {
        var parsed = CapabilitiesParser.Parse(Vg24V);

        Assert.Equal("VG24VQ", parsed.Model);
        Assert.Equal("2.1", parsed.MccsVersion);
        Assert.Equal([0x0F, 0x11, 0x12], parsed.Codes[Vcp.InputSource]);
        Assert.Contains(Vcp.AudioVolume, parsed.Codes.Keys);
        Assert.Contains((byte)0xFF, parsed.Codes.Keys);
        Assert.Equal([0, 1], parsed.Codes[0xF0]);
    }

    [Fact]
    public void The_vg27vqm_offers_these_features()
    {
        var features = FeatureCatalog.Discover(CapabilitiesParser.Parse(Vg27Vqm), isAsus: true, "AUS27EA");

        Assert.Equal(
            [
                Ids.Brightness, Ids.Contrast, Ids.Input, Ids.ColorPreset, Ids.RedGain, Ids.GreenGain, Ids.BlueGain,
                Ids.Saturation, Ids.Volume, Ids.Mute, Ids.Sharpness, Ids.GameVisual, Ids.BlueLight, Ids.ShadowBoost, Ids.Overdrive,
                Ids.Crosshair, Ids.Timer, Ids.FpsCounter, Ids.Elmb,
            ],
            features.Select(f => f.Definition.Id));
        Assert.All(features, f => Assert.Equal(f.Definition.Id != Ids.Elmb, f.IsVerified));
        Assert.Equal([Ids.Elmb], features.Where(f => f.OnlyIfAnswered).Select(f => f.Definition.Id));
        Assert.Equal(
            [1, 2, 3, 4, 5, 6, 7, 8],
            features.Single(f => f.Definition.Id == Ids.GameVisual).Options.Select(o => (int)o.Value));

        // This model lists the older crosshair styles; which shape is which is not known.
        Assert.Equal(
            ["asus.crosshair.off", .. Enumerable.Range(1, 6).Select(n => $"asus.crosshair.style-{n}")],
            features.Single(f => f.Definition.Id == Ids.Crosshair).Options.Select(o => o.Key));

        // The timer counts minutes. Saved values are the register numbers, not these names.
        Assert.Equal(
            [(0, "off"), (1, "30min"), (2, "40min"), (3, "50min"), (4, "60min"), (5, "90min")],
            features.Single(f => f.Definition.Id == Ids.Timer).Options
                .Select(o => ((int)o.Value, o.Key["asus.timer.".Length..])));
    }

    [Fact]
    public void The_vg24v_offers_no_asus_features()
    {
        var features = FeatureCatalog.Discover(CapabilitiesParser.Parse(Vg24V), isAsus: true, "AUS2420");

        Assert.Equal(
            [
                Ids.Brightness, Ids.Contrast, Ids.Input, Ids.ColorPreset, Ids.RedGain, Ids.GreenGain, Ids.BlueGain,
                Ids.Volume, Ids.Sharpness,
            ],
            features.Select(f => f.Definition.Id));
    }

    [Fact]
    public async Task A_sharpness_above_its_maximum_is_reported_as_read()
    {
        // Observed on the VG24V.
        var monitor = new SimulatedMonitor(
            Vg24V, new Dictionary<byte, Ddc.VcpReply> { [Vcp.Sharpness] = new(125, 100) });
        using var session = Samples.Session(monitor, "AUS2420");

        await session.RefreshAsync().Soon();

        var sharpness = session.GetFeature(Ids.Sharpness)!;
        Assert.Equal((FeatureState.Confirmed, 125u, 100u), (sharpness.State, sharpness.Value!.Value, sharpness.Maximum!.Value));
    }

    [Fact]
    public async Task Blue_light_stops_at_the_last_listed_value_not_at_the_reported_maximum()
    {
        var (monitor, session) = await Vg27(new() { [Vcp.AsusBlueLight] = new(0, 5) });
        using var owned = session;

        var blueLight = session.GetFeature(Ids.BlueLight)!;
        Assert.Equal(4u, blueLight.Maximum);
        Assert.Equal([0u, 1u, 2u, 3u, 4u], blueLight.AllowedValues);

        Assert.Equal(SetOutcome.Applied, await session.SetAsync(Ids.BlueLight, 5).Soon());
        Assert.Equal(4u, Assert.Single(monitor.Writes).Value);
    }

    [Theory]
    [InlineData(0u, 0u)]
    [InlineData(4u, 0u)]
    [InlineData(5u, 10u)]
    [InlineData(53u, 50u)]
    [InlineData(57u, 60u)]
    [InlineData(1000u, 100u)]
    public async Task Sharpness_requests_snap_to_the_listed_steps(uint requested, uint written)
    {
        var (monitor, session) = await Vg27(new() { [Vcp.Sharpness] = new(30, 100) });
        using var owned = session;

        Assert.Equal(11, session.GetFeature(Ids.Sharpness)!.AllowedValues.Count);
        Assert.Equal(SetOutcome.Applied, await session.SetAsync(Ids.Sharpness, requested).Soon());

        Assert.Equal(written, Assert.Single(monitor.Writes).Value);
        Assert.Equal(written, session.GetFeature(Ids.Sharpness)!.Value);
    }

    [Fact]
    public async Task Ranges_without_listed_values_stay_continuous()
    {
        var (_, session) = await Vg27(new() { [Vcp.Brightness] = new(8, 100) });
        using var owned = session;

        var brightness = session.GetFeature(Ids.Brightness)!;
        Assert.Empty(brightness.AllowedValues);
        Assert.Equal(53u, brightness.Coerce(53));
        Assert.Equal(brightness, session.GetFeature(Ids.Brightness));
    }

    [Fact]
    public void A_list_that_does_not_fit_the_maximum_is_not_believed()
    {
        Assert.Equal(3u, RangeValues.Coerce(3, 5, [10, 20]));
    }

    [Fact]
    public async Task The_vg27vqm_crosshair_styles_can_be_selected()
    {
        var (monitor, session) = await Vg27(new() { [Vcp.AsusCrosshair] = new(0, 5) });
        using var owned = session;

        Assert.Equal(SetOutcome.Applied, await session.SetAsync(Ids.Crosshair, 6).Soon());
        Assert.Equal(6u, monitor.CurrentValue(Vcp.AsusCrosshair));
    }

    [Fact]
    public async Task GameVisual_on_the_vg27vqm_offers_eight_modes_and_reads_the_current_one()
    {
        var (_, session) = await Vg27(new() { [Vcp.DisplayMode] = new(5, 8) });
        using var owned = session;

        var gameVisual = session.GetFeature(Ids.GameVisual)!;
        Assert.Equal((FeatureState.Confirmed, 5u), (gameVisual.State, gameVisual.Value!.Value));
        Assert.Equal([1, 2, 3, 4, 5, 6, 7, 8], gameVisual.Options.Select(o => (int)o.Value));
    }

    [Fact]
    public async Task A_value_above_the_maximum_never_causes_a_write_by_itself()
    {
        // Observed on the VG24V: sharpness 125 of 100.
        var monitor = new SimulatedMonitor(
            Vg24V, new Dictionary<byte, Ddc.VcpReply> { [Vcp.Sharpness] = new(125, 100) });
        using var session = Samples.Session(monitor, "AUS2420");

        await session.RefreshAsync().Soon();
        await session.RefreshAsync().Soon();
        await session.RefreshFeaturesAsync([Ids.Sharpness]).Soon();
        await session.FlushAsync().Soon();

        Assert.Empty(monitor.Writes);
        var sharpness = session.GetFeature(Ids.Sharpness)!;
        Assert.Equal((125u, 100u), (sharpness.Value!.Value, sharpness.Coerce(sharpness.Value.Value)));
    }

    private static async Task<(SimulatedMonitor Monitor, MonitorSession Session)> Vg27(
        Dictionary<byte, Ddc.VcpReply> values)
    {
        var monitor = new SimulatedMonitor(Vg27Vqm, values);
        var session = Samples.Session(
            monitor, options: new() { Clock = new FakeClock(), AllowUnverified = true });
        await session.RefreshAsync().Soon();
        return (monitor, session);
    }
}
