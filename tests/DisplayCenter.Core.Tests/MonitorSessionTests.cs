using DisplayCenter.Core.Features;
using DisplayCenter.Core.Sessions;
using DisplayCenter.Core.Simulation;
using Ids = DisplayCenter.Core.Features.FeatureCatalog.Ids;

namespace DisplayCenter.Core.Tests;

public class MonitorSessionTests
{
    [Fact]
    public async Task Refresh_discovers_and_reads_features()
    {
        using var session = Samples.Session(Samples.Asus());

        Assert.True(await session.RefreshAsync().Soon());

        Assert.Equal("PG32UCWM", session.Capabilities!.Model);
        AssertValue(session, Ids.Brightness, FeatureState.Confirmed, 70);
        AssertValue(session, Ids.GameVisual, FeatureState.Confirmed, 4); // low byte of 0x0104
        AssertValue(session, Ids.Input, FeatureState.Confirmed, 0x0F);   // maximum 0 is irrelevant here
        Assert.Null(session.GetFeature(Ids.Overdrive));                  // not advertised
    }

    [Fact]
    public async Task A_cached_capabilities_string_is_not_read_again()
    {
        var monitor = Samples.Asus();
        monitor.CapabilitiesUnreadable = true;
        using var session = Samples.Session(
            monitor, options: new() { Clock = new FakeClock(), CachedCapabilities = Samples.Pg32Ucwm });

        await session.RefreshAsync().Soon();

        Assert.NotNull(session.GetFeature(Ids.Sharpness));
    }

    [Fact]
    public async Task A_useless_cached_string_is_replaced_by_a_real_read()
    {
        using var session = Samples.Session(
            Samples.Asus(), options: new() { Clock = new FakeClock(), CachedCapabilities = "garbage" });

        await session.RefreshAsync().Soon();

        Assert.Equal("PG32UCWM", session.Capabilities!.Model);
    }

    [Fact]
    public async Task Unreadable_capabilities_fall_back_to_probing_and_recover_later()
    {
        var values = Samples.Values();
        values.Remove(Vcp.Contrast);
        var monitor = new SimulatedMonitor(Samples.Pg32Ucwm, values) { CapabilitiesUnreadable = true };
        using var session = Samples.Session(monitor);

        await session.RefreshAsync().Soon();

        Assert.Null(session.Capabilities);
        Assert.Equal([Ids.Brightness, Ids.Input], session.Features.Select(f => f.Id)); // contrast never answered
        Assert.Empty(session.GetFeature(Ids.Input)!.Options);
        Assert.Equal(SetOutcome.Refused, await session.SetAsync(Ids.Input, 0x11, confirmed: true).Soon());

        monitor.CapabilitiesUnreadable = false;
        await session.RefreshAsync().Soon();

        Assert.NotNull(session.GetFeature(Ids.Volume));
    }

    [Fact]
    public async Task A_silent_monitor_reports_that_nothing_could_be_read()
    {
        using var session = new MonitorSession(
            new("AUS27EA", "1"), () => null, new() { Clock = new FakeClock() });

        Assert.False(await session.RefreshAsync().Soon());
        Assert.Empty(session.Features);
    }

    [Fact]
    public async Task A_write_is_pending_at_once_and_confirmed_after_read_back()
    {
        var monitor = Samples.Asus();
        using var session = Samples.Session(monitor);
        await session.RefreshAsync().Soon();
        var changed = new List<string>();
        session.ValueChanged += (_, e) => changed.Add(e.FeatureId);
        using var gate = new Gate(monitor, c => c.Operation == SimulatedOperation.Write);

        var task = session.SetAsync(Ids.Brightness, 30);
        AssertValue(session, Ids.Brightness, FeatureState.Pending, 30);
        gate.Release();

        Assert.Equal(SetOutcome.Applied, await task.Soon());
        AssertValue(session, Ids.Brightness, FeatureState.Confirmed, 30);
        Assert.Equal([Ids.Brightness, Ids.Brightness], changed);
    }

    [Fact]
    public async Task A_failed_write_reverts_to_the_confirmed_value()
    {
        var monitor = Samples.Asus();
        using var session = Samples.Session(monitor);
        await session.RefreshAsync().Soon();
        monitor.FailNextCalls(100);

        Assert.Equal(SetOutcome.Failed, await session.SetAsync(Ids.Brightness, 30).Soon());

        AssertValue(session, Ids.Brightness, FeatureState.Failed, 70);
    }

    [Fact]
    public async Task An_ignored_write_is_detected()
    {
        var monitor = Samples.Asus();
        using var session = Samples.Session(monitor);
        await session.RefreshAsync().Soon();
        monitor.IgnoreWrites(Vcp.Contrast);

        Assert.Equal(SetOutcome.Failed, await session.SetAsync(Ids.Contrast, 10).Soon());

        AssertValue(session, Ids.Contrast, FeatureState.Failed, 80);
    }

    [Fact]
    public async Task A_slow_mode_switch_is_verified_patiently()
    {
        var monitor = Samples.Asus();
        var clock = new FakeClock();
        using var session = Samples.Session(monitor, options: new() { Clock = clock });
        await session.RefreshAsync().Soon();
        monitor.ApplyWritesAfterReads(Vcp.ColorPreset, 3);

        Assert.Equal(SetOutcome.Applied, await session.SetAsync(Ids.ColorPreset, 0x05).Soon());

        Assert.Equal(4, clock.Delays.Count(d => d == TimeSpan.FromMilliseconds(500)));
    }

    [Fact]
    public async Task GameVisual_preserves_the_high_byte_and_rereads_the_other_settings()
    {
        var monitor = Samples.Asus();
        // The preset brings its own brightness.
        monitor.OnCall = c =>
        {
            if (c.Operation == SimulatedOperation.Write && c.Code == Vcp.DisplayMode)
            {
                monitor.SetValue(Vcp.Brightness, 90, 100);
            }
        };
        using var session = Samples.Session(monitor, options: Samples.Experimental());
        await session.RefreshAsync().Soon();

        Assert.Equal(SetOutcome.Applied, await session.SetAsync(Ids.GameVisual, 1).Soon());
        await session.FlushAsync().Soon();

        Assert.Equal(0x0101u, Assert.Single(monitor.Writes).Value);
        AssertValue(session, Ids.GameVisual, FeatureState.Confirmed, 1);
        AssertValue(session, Ids.Brightness, FeatureState.Confirmed, 90);
    }

    [Fact]
    public async Task A_stale_read_back_does_not_clobber_a_newer_value()
    {
        var monitor = Samples.Asus();
        using var session = Samples.Session(monitor);
        await session.RefreshAsync().Soon();
        var seen = new List<uint?>();
        session.ValueChanged += (_, e) => seen.Add(session.GetFeature(e.FeatureId)!.Value);
        // Hold the read-back of the first write.
        using var gate = new Gate(monitor, c => c.Operation == SimulatedOperation.Read && c.Code == Vcp.Brightness);

        var first = session.SetAsync(Ids.Brightness, 30);
        gate.WaitUntilHeld();
        var second = session.SetAsync(Ids.Brightness, 40);
        gate.Release();
        await Task.WhenAll(first, second).Soon();

        // Pending 30, pending 40, confirmed 40: the read-back of 30 never shows.
        Assert.Equal([30u, 40u, 40u], seen);
        Assert.Equal([30u, 40u], monitor.Writes.Select(w => w.Value));
        AssertValue(session, Ids.Brightness, FeatureState.Confirmed, 40);
    }

    [Fact]
    public async Task A_failure_after_a_superseded_success_reverts_to_what_the_monitor_has()
    {
        var monitor = Samples.Asus();
        using var session = Samples.Session(monitor);
        await session.RefreshAsync().Soon();
        using var gate = new Gate(monitor, c => c.Operation == SimulatedOperation.Read && c.Code == Vcp.Brightness);

        var first = session.SetAsync(Ids.Brightness, 30);
        gate.WaitUntilHeld();
        var second = session.SetAsync(Ids.Brightness, 40);
        monitor.IgnoreWrites(Vcp.Brightness);
        gate.Release();
        await Task.WhenAll(first, second).Soon();

        AssertValue(session, Ids.Brightness, FeatureState.Failed, 30);
    }

    [Fact]
    public async Task Dragging_a_slider_writes_only_the_first_and_last_values()
    {
        var monitor = Samples.Asus();
        using var session = Samples.Session(monitor);
        await session.RefreshAsync().Soon();
        monitor.Latency = TimeSpan.FromMilliseconds(5);
        using var gate = new Gate(monitor, c => c.Operation == SimulatedOperation.Write);

        var tasks = new List<Task<SetOutcome>> { session.SetAsync(Ids.Brightness, 1) };
        gate.WaitUntilHeld();
        for (uint v = 2; v <= 30; v++)
        {
            tasks.Add(session.SetAsync(Ids.Brightness, v));
        }

        gate.Release();
        await Task.WhenAll(tasks).Soon();

        Assert.Equal([1u, 30u], monitor.Writes.Select(w => w.Value));
    }

    [Fact]
    public async Task Concurrent_writers_leave_the_monitor_matching_the_session()
    {
        var monitor = Samples.Asus();
        using var session = Samples.Session(monitor);
        await session.RefreshAsync().Soon();

        await Task.WhenAll(Enumerable.Range(0, 4).Select(t => Task.Run(async () =>
        {
            for (uint i = 0; i < 50; i++)
            {
                await session.SetAsync(Ids.Brightness, (uint)(t * 20) + (i % 20) + 1);
            }
        }))).Soon();
        await session.FlushAsync().Soon();

        AssertValue(session, Ids.Brightness, FeatureState.Confirmed, monitor.CurrentValue(Vcp.Brightness));
        Assert.DoesNotContain(monitor.Writes, w => w.Value == 0);
    }

    [Fact]
    public async Task Input_is_sent_only_when_confirmed_and_not_read_back()
    {
        // The later reads of the input have tests of their own; here they never come due.
        var monitor = Samples.Asus();
        using var session = Samples.Session(
            monitor, options: new() { Clock = new FakeClock(), InputFollowUp = new() { Clock = new ManualClock() } });
        await session.RefreshAsync().Soon();
        int calls = monitor.CallCount;

        Assert.Equal(SetOutcome.NeedsConfirmation, await session.SetAsync(Ids.Input, 0x11).Soon());
        AssertValue(session, Ids.Input, FeatureState.Confirmed, 0x0F);
        Assert.Equal(calls, monitor.CallCount);

        Assert.Equal(SetOutcome.Sent, await session.SetAsync(Ids.Input, 0x11, confirmed: true).Soon());
        await session.FlushAsync().Soon();
        Assert.Equal(calls + 1, monitor.CallCount); // the write and nothing else at once
    }

    [Fact]
    public async Task Values_the_feature_does_not_offer_are_not_written()
    {
        var monitor = Samples.Asus();
        using var session = Samples.Session(monitor);
        await session.RefreshAsync().Soon();

        Assert.Equal(SetOutcome.Refused, await session.SetAsync(Ids.Input, 0x10, confirmed: true).Soon());
        Assert.Equal(SetOutcome.NotSupported, await session.SetAsync("nonsense", 1).Soon());
        Assert.Empty(monitor.Writes);

        await session.SetAsync(Ids.Brightness, 500).Soon();
        Assert.Equal(100u, monitor.CurrentValue(Vcp.Brightness)); // clamped to the maximum
    }

    [Fact]
    public async Task Locked_settings_are_reported_and_not_written()
    {
        var monitor = Samples.Asus();
        monitor.Lock(Vcp.AsusShadowBoost);
        using var session = Samples.Session(monitor, options: Samples.Experimental());
        await session.RefreshAsync().Soon();

        Assert.Equal(FeatureState.Locked, session.GetFeature(Ids.ShadowBoost)!.State);
        Assert.Equal(SetOutcome.Locked, await session.SetAsync(Ids.ShadowBoost, 1).Soon());

        // Locked after the last refresh: found out by the pre-read of the byte-field write.
        monitor.Lock(Vcp.DisplayMode);
        Assert.Equal(SetOutcome.Locked, await session.SetAsync(Ids.GameVisual, 1).Soon());
        AssertValue(session, Ids.GameVisual, FeatureState.Locked, 4);
        Assert.Empty(monitor.Writes);
    }

    [Fact]
    public async Task Saturation_is_read_written_and_locked_like_the_other_picture_settings()
    {
        var monitor = Samples.Asus();
        using var session = Samples.Session(monitor);
        await session.RefreshAsync().Soon();
        Assert.Equal(SetOutcome.Applied, await session.SetAsync(Ids.Saturation, 60).Soon());
        Assert.Equal(60u, monitor.CurrentValue(Vcp.Saturation));

        // A picture mode that locks it is noticed when the mode is changed.
        monitor.Lock(Vcp.Saturation);
        await session.SetAsync(Ids.GameVisual, 1).Soon();
        await session.FlushAsync().Soon();

        Assert.Equal(FeatureState.Locked, session.GetFeature(Ids.Saturation)!.State);
        Assert.Equal(SetOutcome.Locked, await session.SetAsync(Ids.Saturation, 70).Soon());
        Assert.Single(monitor.Writes, w => w.Code == Vcp.Saturation);
    }

    [Fact]
    public async Task A_stale_handle_does_not_surface_to_the_caller()
    {
        var monitor = Samples.Asus();
        using var session = Samples.Session(monitor);
        await session.RefreshAsync().Soon();
        monitor.InvalidateHandles();

        Assert.Equal(SetOutcome.Applied, await session.SetAsync(Ids.Volume, 10).Soon());
    }

    [Fact]
    public async Task A_throwing_subscriber_does_not_break_writes()
    {
        using var session = Samples.Session(Samples.Asus());
        session.ValueChanged += (_, _) => throw new InvalidOperationException();

        await session.RefreshAsync().Soon();

        Assert.Equal(SetOutcome.Applied, await session.SetAsync(Ids.Mute, 1).Soon());
    }

    [Fact]
    public async Task Disposal_during_a_long_verification_wait_returns_promptly()
    {
        var monitor = Samples.Asus();
        // Real clock: the verify wait must be cancelled, not slept through.
        var session = Samples.Session(monitor, options: new()
        {
            ModeVerifyDelay = TimeSpan.FromMinutes(5),
            ShutdownTimeout = TimeSpan.FromMinutes(5),
        });
        await session.RefreshAsync().Soon();
        using var written = new ManualResetEventSlim();
        monitor.OnCall = c =>
        {
            if (c.Operation == SimulatedOperation.Write)
            {
                written.Set();
            }
        };

        var task = session.SetAsync(Ids.ColorPreset, 0x05);
        Assert.True(written.Wait(TimeSpan.FromSeconds(10)));
        await Task.Run(session.Dispose).Soon();

        Assert.Equal(SetOutcome.Sent, await task.Soon());
    }

    [Fact]
    public async Task Disposal_still_sends_the_last_queued_value()
    {
        var monitor = Samples.Asus();
        var session = Samples.Session(monitor);
        await session.RefreshAsync().Soon();
        using var gate = new Gate(monitor, c => c.Operation == SimulatedOperation.Write);
        _ = session.SetAsync(Ids.Brightness, 10);
        gate.WaitUntilHeld();
        _ = session.SetAsync(Ids.Brightness, 20);

        var disposing = Task.Run(session.Dispose);
        gate.Release();
        await disposing.Soon();

        Assert.Equal(20u, monitor.CurrentValue(Vcp.Brightness));
    }

    private static void AssertValue(MonitorSession session, string id, FeatureState state, uint value)
    {
        var feature = session.GetFeature(id)!;
        Assert.Equal((state, (uint?)value), (feature.State, feature.Value));
    }
}
