namespace DisplayCenter.Core.Frames;

/// <summary>What one stream of presents amounts to at a given moment. All values are null without data.</summary>
/// <param name="Fps">Frames per second over the last second of frames.</param>
/// <param name="FrameTimeMs">Average frame time over the same frames, in milliseconds.</param>
/// <param name="OnePercentLowFps">
/// The 1% low: of the frame times in the last ten seconds, take the slowest 1% (rounded up), average them
/// and express that average as frames per second. Null until there are 100 frame times, because with
/// fewer it would only be the single worst frame.
/// </param>
public readonly record struct FrameSnapshot(double? Fps, double? FrameTimeMs, double? OnePercentLowFps)
{
    public static FrameSnapshot NoData => default;

    public bool HasData => Fps is not null;
}

/// <summary>
/// Frame statistics of one swap chain, from the times of its presents. A frame time is the gap between
/// two presents. It belongs to a window if its later present does, and windows end at the newest present,
/// not at "now", so that the delay in delivering events does not lower the numbers.
/// Gaps longer than <see cref="StaleAfter"/> are pauses, not frames.
/// Memory is bounded: at most <see cref="Capacity"/> times are kept, so above about 1600 FPS the ten
/// second window gets shorter. Not thread safe.
/// </summary>
public sealed class FrameStatistics
{
    public const int Capacity = 16384;
    private const int InitialCapacity = 256;
    private const int MinimumFrameTimesForLow = 100;

    public static readonly TimeSpan ShortWindow = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan LongWindow = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Without a present for this long there is no data: about a second, plus the time events take to arrive.
    /// </summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(1.25);

    private readonly long _shortTicks;
    private readonly long _longTicks;
    private readonly long _staleTicks;
    private readonly double _ticksPerSecond;

    // A ring of present times in ascending order. It grows as needed and then stays.
    private long[] _times = new long[InitialCapacity];
    private long[]? _scratch;
    private int _start;
    private int _count;

    public FrameStatistics(long ticksPerSecond)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ticksPerSecond);
        _ticksPerSecond = ticksPerSecond;
        _shortTicks = ToTicks(ShortWindow, ticksPerSecond);
        _longTicks = ToTicks(LongWindow, ticksPerSecond);
        _staleTicks = ToTicks(StaleAfter, ticksPerSecond);
    }

    /// <summary>The newest present seen, or null before the first one.</summary>
    public long? Newest => _count == 0 ? null : At(_count - 1);

    internal static long ToTicks(TimeSpan span, long ticksPerSecond) => (long)(span.TotalSeconds * ticksPerSecond);

    /// <summary>
    /// Adds a present. Times may arrive out of order; a time already present, or too old to matter, is dropped.
    /// Allocates only while the ring grows.
    /// </summary>
    public void Add(long timestamp)
    {
        int index = _count;
        if (_count > 0)
        {
            if (timestamp < At(_count - 1) - _longTicks)
            {
                return;
            }

            while (index > 0 && At(index - 1) > timestamp)
            {
                index--;
            }

            if (index > 0 && At(index - 1) == timestamp)
            {
                return;
            }
        }

        if (_count == _times.Length)
        {
            if (_times.Length < Capacity)
            {
                Grow();
            }
            else if (index == 0)
            {
                return;
            }
            else
            {
                DropOldest();
                index--;
            }
        }

        for (int i = _count; i > index; i--)
        {
            _times[Slot(i)] = _times[Slot(i - 1)];
        }

        _times[Slot(index)] = timestamp;
        _count++;

        // Keep one present from before the long window: the first frame time inside it starts there.
        long cutoff = At(_count - 1) - _longTicks;
        while (_count > 1 && At(1) <= cutoff)
        {
            DropOldest();
        }
    }

    /// <summary>How many presents are newer than the given time.</summary>
    internal int CountAfter(long timestamp)
    {
        int n = 0;
        while (n < _count && At(_count - 1 - n) > timestamp)
        {
            n++;
        }

        return n;
    }

    public FrameSnapshot Snapshot(long now)
    {
        if (_count < 2 || now - At(_count - 1) > _staleTicks)
        {
            return FrameSnapshot.NoData;
        }

        long shortStart = At(_count - 1) - _shortTicks;
        long longStart = At(_count - 1) - _longTicks;
        long[] slowest = _scratch is { } s && s.Length >= _times.Length ? s : _scratch = new long[_times.Length];
        long shortSum = 0;
        int shortCount = 0;
        int longCount = 0;
        for (int i = _count - 1; i > 0; i--)
        {
            long end = At(i);
            if (end <= longStart)
            {
                break;
            }

            long frame = end - At(i - 1);
            if (frame > _staleTicks)
            {
                // A pause: what came before it is another run of frames.
                if (end > shortStart)
                {
                    shortStart = end;
                }

                continue;
            }

            slowest[longCount++] = frame;
            if (end > shortStart)
            {
                shortSum += frame;
                shortCount++;
            }
        }

        if (shortCount == 0)
        {
            return FrameSnapshot.NoData;
        }

        double frameSeconds = shortSum / _ticksPerSecond / shortCount;
        double? low = null;
        if (longCount >= MinimumFrameTimesForLow)
        {
            var times = slowest.AsSpan(0, longCount);
            times.Sort();
            int worst = (longCount + 99) / 100;
            long sum = 0;
            foreach (long frame in times[^worst..])
            {
                sum += frame;
            }

            low = worst * _ticksPerSecond / sum;
        }

        return new FrameSnapshot(1 / frameSeconds, frameSeconds * 1000, low);
    }

    private int Slot(int index) => (_start + index) & (_times.Length - 1);

    private long At(int index) => _times[Slot(index)];

    private void DropOldest()
    {
        _start = Slot(1);
        _count--;
    }

    private void Grow()
    {
        var larger = new long[_times.Length * 2];
        for (int i = 0; i < _count; i++)
        {
            larger[i] = At(i);
        }

        _times = larger;
        _start = 0;
    }
}
