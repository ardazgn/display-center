using DisplayCenter.Core.Frames;

namespace DisplayCenter.Core.Tests;

/// <summary>Frame times in the virtual clock's units.</summary>
internal static class Time
{
    public const long PerSecond = TimeSpan.TicksPerSecond;

    public static long Ms(double milliseconds) => (long)(milliseconds * TimeSpan.TicksPerMillisecond);
}

public sealed class FrameStatisticsTests
{
    private readonly FrameStatistics _statistics = new(Time.PerSecond);

    [Fact]
    public void A_steady_rate_is_measured()
    {
        long end = Add(0, 300, 10);

        var result = _statistics.Snapshot(end);

        Assert.Equal(100, result.Fps!.Value, 6);
        Assert.Equal(10, result.FrameTimeMs!.Value, 6);
        Assert.Equal(100, result.OnePercentLowFps!.Value, 6);
    }

    [Fact]
    public void The_rate_is_that_of_the_last_second_only()
    {
        long middle = Add(0, 200, 20);
        long end = Add(middle, 200, 10);

        Assert.Equal(100, _statistics.Snapshot(end).Fps!.Value, 6);
    }

    [Fact]
    public void Below_one_frame_a_second_apart_the_rate_still_works()
    {
        long end = Add(0, 4, 1100);

        var result = _statistics.Snapshot(end);

        Assert.Equal(1000.0 / 1100, result.Fps!.Value, 6);
        Assert.Null(result.OnePercentLowFps);
    }

    [Fact]
    public void The_low_is_the_average_of_the_slowest_percent_over_ten_seconds()
    {
        // 200 frame times, of which the slowest 2 count: 50 ms and 30 ms.
        long at = Add(0, 1, 10);
        at = Add(at, 1, 50);
        at = Add(at, 1, 30);
        long end = Add(at, 197, 10);

        var result = _statistics.Snapshot(end);

        Assert.Equal(25, result.OnePercentLowFps!.Value, 6);
        Assert.Equal(100, result.Fps!.Value, 6); // the slow frames are over a second old
    }

    [Fact]
    public void A_slow_frame_older_than_ten_seconds_is_forgotten()
    {
        long at = Add(0, 1, 10);
        at = Add(at, 1, 100);
        long end = Add(at, 1100, 10);

        Assert.Equal(100, _statistics.Snapshot(end).OnePercentLowFps!.Value, 6);
    }

    [Fact]
    public void There_is_no_low_with_few_frames()
    {
        long end = Add(0, 50, 10);

        Assert.Null(_statistics.Snapshot(end).OnePercentLowFps);
    }

    [Fact]
    public void Without_recent_frames_there_is_no_data()
    {
        long end = Add(0, 100, 10);

        Assert.True(_statistics.Snapshot(end + Time.Ms(1000)).HasData);
        Assert.Equal(FrameSnapshot.NoData, _statistics.Snapshot(end + Time.Ms(1300)));
    }

    [Fact]
    public void Nothing_or_a_single_frame_is_no_data()
    {
        Assert.False(_statistics.Snapshot(0).HasData);
        _statistics.Add(1);
        Assert.False(_statistics.Snapshot(1).HasData);
    }

    [Fact]
    public void A_pause_is_not_a_frame()
    {
        long at = Add(0, 200, 10);
        long resumed = at + Time.Ms(3000);
        _statistics.Add(resumed);

        Assert.False(_statistics.Snapshot(resumed).HasData);

        long end = Add(resumed, 10, 20);

        Assert.Equal(50, _statistics.Snapshot(end).Fps!.Value, 6);
        Assert.Equal(50, _statistics.Snapshot(end).OnePercentLowFps!.Value, 6); // 1 percent of 209 frames: 20 ms
    }

    [Fact]
    public void Order_of_arrival_and_duplicates_do_not_matter()
    {
        var times = Enumerable.Range(0, 500).Select(i => Time.Ms(i * 10)).ToArray();
        var shuffled = times.Concat(times.Take(100)).ToArray();
        new Random(1).Shuffle(shuffled);
        foreach (long time in shuffled)
        {
            _statistics.Add(time);
        }

        var result = _statistics.Snapshot(times[^1]);

        Assert.Equal(100, result.Fps!.Value, 6);
        Assert.Equal(100, result.OnePercentLowFps!.Value, 6);
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(5000)]
    public void Very_high_rates_stay_within_bounds(int fps)
    {
        long end = 0;
        for (int i = 0; i < fps * 20; i++)
        {
            end = i * (Time.PerSecond / fps);
            _statistics.Add(end);
        }

        Assert.Equal(fps, _statistics.Snapshot(end).Fps!.Value, 3);
        Assert.InRange(_statistics.CountAfter(-1), 1, FrameStatistics.Capacity);
    }

    [Fact]
    public void Adding_does_not_allocate_once_warm()
    {
        long end = Add(0, 20000, 1);
        long before = GC.GetAllocatedBytesForCurrentThread();

        Add(end, 20000, 1);

        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }

    [Fact]
    public void The_busiest_swap_chain_is_counted_not_the_sum()
    {
        var table = new ProcessFrameTable(Time.PerSecond);
        for (int i = 0; i <= 200; i++)
        {
            table.Add(new(1, 0xA, FrameApi.Dxgi, Time.Ms(i * 10)));
            if (i % 4 == 0)
            {
                table.Add(new(1, 0xB, FrameApi.Dxgi, Time.Ms(i * 10) + 1));
                table.Add(new(2, 0xA, FrameApi.Dxgi, Time.Ms(i * 10)));
            }
        }

        Assert.Equal(100, table.Snapshot(1, Time.Ms(2000)).Fps!.Value, 3);
        Assert.Equal(25, table.Snapshot(2, Time.Ms(2000)).Fps!.Value, 3);
        Assert.False(table.Snapshot(3, Time.Ms(2000)).HasData);
    }

    [Fact]
    public void A_swap_chain_that_stopped_gives_way()
    {
        var table = new ProcessFrameTable(Time.PerSecond);
        for (int i = 0; i < 100; i++)
        {
            table.Add(new(1, 0xA, FrameApi.Dxgi, Time.Ms(i * 5)));
        }

        for (int i = 0; i <= 100; i++)
        {
            table.Add(new(1, 0xA, FrameApi.Direct3D9, Time.Ms(2000 + (i * 20))));
        }

        Assert.Equal(50, table.Snapshot(1, Time.Ms(4000)).Fps!.Value, 3);
    }

    [Fact]
    public void The_number_of_processes_is_bounded()
    {
        var table = new ProcessFrameTable(Time.PerSecond);
        for (int i = 1; i <= 100; i++)
        {
            table.Add(new(i, 1, FrameApi.Dxgi, i));
        }

        Assert.Equal(ProcessFrameTable.MaximumProcesses, table.ProcessCount);
    }

    private long Add(long after, int frames, double milliseconds)
    {
        if (_statistics.Newest is null)
        {
            _statistics.Add(after);
        }

        for (int i = 0; i < frames; i++)
        {
            after += Time.Ms(milliseconds);
            _statistics.Add(after);
        }

        return after;
    }
}
