using DisplayCenter.Core.Ddc;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Sessions;

namespace DisplayCenter.Core.Tests;

public class ResilientChannelTests
{
    private readonly FakeClock _clock = new();

    [Fact]
    public void Calls_are_spaced_by_the_minimum_interval()
    {
        var monitor = Samples.Asus();
        using var channel = new ResilientChannel(monitor.Open, clock: _clock);

        channel.Get(Vcp.Brightness);
        channel.Get(Vcp.Brightness);
        channel.Set(Vcp.Brightness, 1);

        Assert.Equal([TimeSpan.FromMilliseconds(40), TimeSpan.FromMilliseconds(40)], _clock.Delays);
    }

    [Fact]
    public void Transient_failures_are_retried_on_the_same_handle()
    {
        var monitor = Samples.Asus();
        int opened = 0;
        using var channel = new ResilientChannel(() => Count(ref opened, monitor.Open()), clock: _clock);
        monitor.FailNextCalls(3);

        Assert.Equal(70u, channel.Get(Vcp.Brightness).Current);
        Assert.Equal(1, opened);
        Assert.Equal(4, monitor.CallCount);
    }

    [Fact]
    public void A_stale_handle_is_replaced()
    {
        var monitor = Samples.Asus();
        int opened = 0;
        using var channel = new ResilientChannel(() => Count(ref opened, monitor.Open()), clock: _clock);
        channel.Get(Vcp.Brightness);
        monitor.InvalidateHandles();

        channel.Set(Vcp.Brightness, 25);

        Assert.Equal(2, opened);
        Assert.Equal(25u, monitor.CurrentValue(Vcp.Brightness));
    }

    [Fact]
    public void Gives_up_after_one_reconnect()
    {
        var monitor = Samples.Asus();
        int opened = 0;
        using var channel = new ResilientChannel(() => Count(ref opened, monitor.Open()), clock: _clock);
        monitor.FailNextCalls(100);

        Assert.Throws<DdcException>(() => channel.Get(Vcp.Brightness));
        Assert.Equal(2, opened);
        Assert.Equal(8, monitor.CallCount);
    }

    [Fact]
    public void A_vanished_monitor_is_reported_as_a_DDC_failure()
    {
        using var missing = new ResilientChannel(() => null, clock: _clock);
        using var broken = new ResilientChannel(() => throw new InvalidOperationException("gone"), clock: _clock);

        Assert.Throws<DdcException>(() => missing.Get(Vcp.Brightness));
        Assert.IsType<InvalidOperationException>(Assert.Throws<DdcException>(() => broken.GetCapabilities()).InnerException);
    }

    private static IDdcChannel Count(ref int counter, IDdcChannel channel)
    {
        counter++;
        return channel;
    }
}
