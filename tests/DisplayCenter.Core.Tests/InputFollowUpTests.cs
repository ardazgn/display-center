using DisplayCenter.Core.Ddc;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Sessions;
using DisplayCenter.Core.Simulation;
using Ids = DisplayCenter.Core.Features.FeatureCatalog.Ids;

namespace DisplayCenter.Core.Tests;

/// <summary>The input source is read again for a while after it is switched.</summary>
public sealed class InputFollowUpTests
{
    private const uint Hdmi1 = 0x11;
    private const uint Hdmi2 = 0x12;
    private const uint DisplayPort = 0x0F;

    private readonly ManualClock _clock = new();
    private readonly SimulatedMonitor _monitor = new(
        "(prot(monitor)vcp(10 60(0F 11 12)))",
        new Dictionary<byte, VcpReply> { [Vcp.Brightness] = new(30, 100), [Vcp.InputSource] = new(Hdmi1, 3) });

    [Fact]
    public async Task A_monitor_that_stays_on_the_new_input_is_read_at_growing_intervals_and_then_left_alone()
    {
        using var session = await Open();
        Assert.Equal(SetOutcome.Sent, await Switch(session, Hdmi2));
        int calls = _monitor.CallCount;

        foreach (int second in new[] { 3, 6, 10, 20, 35, 60 })
        {
            Assert.Equal(TimeSpan.FromSeconds(second), _clock.NextWake());
            _clock.Wake();
        }

        await Until(() => _monitor.CallCount == calls + 6);
        await session.FlushAsync().Soon();
        Assert.Equal(0, _clock.Sleeping);
        AssertInput(session, Hdmi2, returnedFrom: null);
    }

    [Fact]
    public async Task A_monitor_that_goes_back_by_itself_is_shown_as_it_is_and_the_note_goes_away_later()
    {
        _monitor.FallsBack(Vcp.InputSource, _clock, TimeSpan.FromSeconds(8), Hdmi2);
        using var session = await Open();
        await Switch(session, Hdmi2);

        // Reads at 3 and 6 s agree with the request; that does not end it.
        await Read(2);
        AssertInput(session, Hdmi2, returnedFrom: null);

        await Read(1);
        AssertInput(session, Hdmi1, returnedFrom: Hdmi2);

        await Read(2);
        _clock.Wake(); // The last read, at 60 s.
        Assert.Equal(TimeSpan.FromSeconds(120), _clock.NextWake());
        AssertInput(session, Hdmi1, returnedFrom: Hdmi2);

        _clock.Wake();
        await Until(() => session.GetFeature(Ids.Input)!.ReturnedFrom is null);
        AssertInput(session, Hdmi1, returnedFrom: null);
    }

    [Fact]
    public async Task Silence_while_away_changes_nothing_and_costs_one_attempt_per_read()
    {
        _monitor.FallsBack(Vcp.InputSource, _clock, TimeSpan.FromSeconds(8), Hdmi2);
        using var session = await Open();
        await Switch(session, Hdmi2);
        _monitor.FailNextCalls(int.MaxValue);
        int calls = _monitor.CallCount;

        await Read(2);
        Assert.Equal(calls + 2, _monitor.CallCount);
        AssertInput(session, Hdmi2, returnedFrom: null);

        // A full refresh, as when the quick panel opens, finds it silent too and does not mind.
        Assert.True(await session.RefreshAsync().Soon());
        Assert.All(session.Features, f => Assert.Equal(FeatureState.Confirmed, f.State));

        _monitor.FailNextCalls(0);
        await Read(1);
        AssertInput(session, Hdmi1, returnedFrom: Hdmi2);
    }

    [Fact]
    public async Task A_newer_switch_replaces_the_reads_and_the_note_of_the_older_one()
    {
        _monitor.FallsBack(Vcp.InputSource, _clock, TimeSpan.FromSeconds(2), Hdmi2);
        using var session = await Open();
        await Switch(session, Hdmi2);
        await Read(1);
        AssertInput(session, Hdmi1, returnedFrom: Hdmi2);

        await Switch(session, DisplayPort);

        AssertInput(session, DisplayPort, returnedFrom: null);
        await Until(() => _clock.Sleeping == 1 && _clock.NextWake() == TimeSpan.FromSeconds(6));
        int calls = _monitor.CallCount;
        await Read(1);
        Assert.Equal(calls + 1, _monitor.CallCount);
        AssertInput(session, DisplayPort, returnedFrom: null);
    }

    [Fact]
    public async Task Disposing_the_session_ends_the_reads()
    {
        using var session = await Open();
        await Switch(session, Hdmi2);
        _clock.NextWake();
        int calls = _monitor.CallCount;

        session.Dispose();

        await Until(() => _clock.Sleeping == 0);
        Assert.Equal(calls, _monitor.CallCount);
    }

    [Fact]
    public async Task A_dry_run_is_not_followed_up()
    {
        using var session = await Open(new() { DryRun = true });

        Assert.Equal(SetOutcome.DryRun, await Switch(session, Hdmi2));

        Assert.Equal(0, _clock.Sleeping);
    }

    private static void AssertInput(MonitorSession session, uint value, uint? returnedFrom)
    {
        var input = session.GetFeature(Ids.Input)!;
        Assert.Equal((FeatureState.Confirmed, (uint?)value, returnedFrom), (input.State, input.Value, input.ReturnedFrom));
    }

    private static Task<SetOutcome> Switch(MonitorSession session, uint input) =>
        session.SetAsync(Ids.Input, input, confirmed: true).Soon();

    private static async Task Until(Func<bool> condition)
    {
        for (int i = 0; i < 1000 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }

    /// <summary>Lets this many reads happen; the next one is then waiting.</summary>
    private async Task Read(int count)
    {
        for (int i = 0; i < count; i++)
        {
            _clock.Wake();
            _clock.NextWake();
            await Task.Yield();
        }
    }

    private async Task<MonitorSession> Open(Safety.WriteGuardOptions? guard = null)
    {
        var session = Samples.Session(
            _monitor,
            options: new()
            {
                Clock = new FakeClock(),
                Guard = guard ?? new(),
                InputFollowUp = new() { Clock = _clock },
            });
        await session.RefreshAsync().Soon();
        return session;
    }
}
