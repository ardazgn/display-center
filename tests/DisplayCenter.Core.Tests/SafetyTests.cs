using DisplayCenter.Core.Ddc;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Safety;
using DisplayCenter.Core.Sessions;

namespace DisplayCenter.Core.Tests;

public class SafetyTests
{
    private static readonly byte[] Writable =
    [
        Vcp.Brightness, Vcp.Contrast, Vcp.ColorPreset, Vcp.RedGain, Vcp.GreenGain, Vcp.BlueGain, Vcp.InputSource,
        Vcp.AudioVolume, Vcp.Gamma, Vcp.Sharpness, Vcp.Saturation, Vcp.AudioMute, Vcp.DisplayMode, Vcp.AsusOverdrive,
        Vcp.AsusCrosshair, Vcp.AsusTimer, Vcp.AsusShadowBoost, Vcp.AsusBlueLight, Vcp.AsusFpsCounter, Vcp.AsusElmb,
    ];

    private static readonly byte[] Dangerous =
    [
        Vcp.FactoryReset, Vcp.LuminanceContrastReset, Vcp.GeometryReset, Vcp.ColorReset, Vcp.TvReset, Vcp.PowerMode,
        Vcp.OsdLanguage, Vcp.AsusOsdKey, Vcp.AsusModeReset, Vcp.AsusOverlayPosition, Vcp.AsusToggles1, Vcp.AsusToggles2,
    ];

    [Fact]
    public void Every_unlisted_code_is_refused_through_the_whole_stack_even_when_confirmed()
    {
        Assert.Empty(Dangerous.Intersect(Writable));
        var monitor = Samples.Asus();
        using var channel = new ResilientChannel(monitor.Open, asusMonitor: true, clock: new FakeClock());

        for (int code = 0; code <= 0xFF; code++)
        {
            if (Writable.Contains((byte)code))
            {
                continue;
            }

            foreach (uint value in new uint[] { 0, 1, 0xFF })
            {
                Assert.Throws<WriteRefusedException>(() => channel.Set((byte)code, value, confirmed: true));
                Assert.Throws<WriteRefusedException>(() => ((IDdcChannel)channel).Set((byte)code, value));
            }
        }

        Assert.Empty(monitor.Writes);
        Assert.Equal(0, monitor.CallCount); // refused writes are not retried and never reach the handle
    }

    [Fact]
    public void Input_source_needs_confirmation_on_each_write()
    {
        var monitor = Samples.Asus();
        using var channel = new ResilientChannel(monitor.Open, clock: new FakeClock());

        Assert.Throws<WriteRefusedException>(() => channel.Set(Vcp.InputSource, 0x11));
        channel.Set(Vcp.InputSource, 0x11, confirmed: true);
        Assert.Throws<WriteRefusedException>(() => channel.Set(Vcp.InputSource, 0x12));

        Assert.Equal([0x11u], monitor.Writes.Select(w => w.Value));
    }

    [Fact]
    public void Vendor_codes_are_refused_on_other_brands()
    {
        Assert.Equal(WriteDecision.Forbidden, WritePolicy.Evaluate(Vcp.AsusBlueLight, 1));
        Assert.Equal(WriteDecision.Allowed, WritePolicy.Evaluate(Vcp.AsusBlueLight, 1, asusMonitor: true));
    }

    [Theory]
    [InlineData(Vcp.Brightness, 0x10000u)]
    [InlineData(Vcp.AudioMute, 0u)]
    [InlineData(Vcp.InputSource, 0u)]
    [InlineData(Vcp.AsusElmb, 2u)]
    public void Values_out_of_bounds_are_forbidden(byte code, uint value) =>
        Assert.Equal(WriteDecision.Forbidden, WritePolicy.Evaluate(code, value, asusMonitor: true));

    [Fact]
    public void Dry_run_records_and_writes_nothing_but_still_enforces_the_policy()
    {
        var monitor = Samples.Asus();
        var log = new List<DryRunWrite>();
        using var guarded = GuardedChannel.Wrap(monitor.Open(), options: new() { DryRun = true, DryRunLog = log.Add });

        Assert.Equal(WriteOutcome.DryRun, guarded.Set(Vcp.Brightness, 10, confirmed: false));
        Assert.Throws<WriteRefusedException>(() => guarded.Set(Vcp.FactoryReset, 1, confirmed: true));

        Assert.Equal([new DryRunWrite(Vcp.Brightness, 10)], log);
        Assert.Empty(monitor.Writes);
    }

    [Fact]
    public void Rewrapping_a_dry_run_guard_cannot_turn_dry_run_off()
    {
        var monitor = Samples.Asus();
        var dry = GuardedChannel.Wrap(monitor.Open(), options: new() { DryRun = true });
        using var channel = new ResilientChannel(() => dry, clock: new FakeClock());

        Assert.Equal(WriteOutcome.DryRun, channel.Set(Vcp.Brightness, 10));
        Assert.Empty(monitor.Writes);
    }

    [Fact]
    public async Task A_dry_run_session_writes_nothing()
    {
        var monitor = Samples.Asus();
        using var session = Samples.Session(
            monitor, options: Samples.Experimental() with { Guard = new() { DryRun = true } });
        await session.RefreshAsync().Soon();

        Assert.Equal(SetOutcome.DryRun, await session.SetAsync(FeatureCatalog.Ids.Brightness, 10).Soon());
        Assert.Equal(SetOutcome.DryRun, await session.SetAsync(FeatureCatalog.Ids.GameVisual, 7).Soon());
        Assert.Equal(SetOutcome.DryRun, await session.SetAsync(FeatureCatalog.Ids.Input, 0x11, confirmed: true).Soon());

        Assert.Empty(monitor.Writes);
        Assert.Equal(10u, session.GetFeature(FeatureCatalog.Ids.Brightness)!.Value);
    }
}
