using DisplayCenter.Core.Timing;

namespace DisplayCenter.Core.Tests;

/// <summary>
/// Time that passes only when a test says so: a delay blocks its thread until then. For waits that a test wants
/// to step through, such as the reads after an input switch.
/// </summary>
internal sealed class ManualClock : IClock
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly object _gate = new();
    private readonly List<long> _sleepers = [];
    private long _now;

    public TimeSpan Now => GetElapsedTime(0);

    public int Sleeping
    {
        get
        {
            lock (_gate)
            {
                return _sleepers.Count;
            }
        }
    }

    public long GetTimestamp()
    {
        lock (_gate)
        {
            return _now;
        }
    }

    public TimeSpan GetElapsedTime(long startingTimestamp) => TimeSpan.FromTicks(GetTimestamp() - startingTimestamp);

    public bool Delay(TimeSpan duration, CancellationToken cancellationToken = default)
    {
        using var wake = cancellationToken.Register(() =>
        {
            lock (_gate)
            {
                Monitor.PulseAll(_gate);
            }
        });
        lock (_gate)
        {
            long until = _now + duration.Ticks;
            _sleepers.Add(until);
            Monitor.PulseAll(_gate);
            while (_now < until && !cancellationToken.IsCancellationRequested)
            {
                Monitor.Wait(_gate, TimeSpan.FromMilliseconds(50));
            }

            _sleepers.Remove(until);
            return !cancellationToken.IsCancellationRequested;
        }
    }

    /// <summary>Waits until exactly one delay is pending and returns when it ends.</summary>
    public TimeSpan NextWake()
    {
        Assert.True(
            SpinWait.SpinUntil(
                () =>
                {
                    lock (_gate)
                    {
                        return _sleepers.Count == 1 && _sleepers[0] > _now;
                    }
                },
                Patience),
            "Nothing is waiting.");
        lock (_gate)
        {
            return TimeSpan.FromTicks(_sleepers[0]);
        }
    }

    /// <summary>Moves to the end of the pending delay, which lets its thread go on.</summary>
    public void Wake()
    {
        var until = NextWake();
        lock (_gate)
        {
            _now = until.Ticks;
            Monitor.PulseAll(_gate);
        }
    }
}
