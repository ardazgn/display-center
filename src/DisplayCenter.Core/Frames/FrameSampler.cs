using DisplayCenter.Core.Timing;

namespace DisplayCenter.Core.Frames;

/// <param name="Reading">What the monitor said.</param>
/// <param name="Finished">
/// Nothing more will come: there is no permission, or the session failed and the retries are used up.
/// </param>
public readonly record struct FrameSample(FrameRateReading Reading, bool Finished);

/// <summary>
/// Drives a <see cref="FrameRateMonitor"/>: starts it, polls it and, when its session fails or is taken away,
/// starts it again a limited number of times, waiting longer each time. Call <see cref="Step"/> a few times a
/// second, always from the same thread.
/// </summary>
public sealed class FrameSampler(FrameRateMonitor monitor, IClock clock)
{
    /// <summary>How long to wait before each retry. After the last one it gives up.</summary>
    public static IReadOnlyList<TimeSpan> RetryDelays { get; } =
    [
        TimeSpan.FromSeconds(2),
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(15),
        TimeSpan.FromSeconds(30),
        TimeSpan.FromSeconds(60),
    ];

    /// <summary>A session that has run this long has recovered: the next failure starts over.</summary>
    public static readonly TimeSpan Recovered = TimeSpan.FromMinutes(1);

    private bool _started;
    private int _retries;
    private long? _failedAt;
    private long? _runningSince;

    public FrameSample Step()
    {
        if (!_started)
        {
            _started = true;
            monitor.Start();
        }

        switch (monitor.Status.State)
        {
            case FrameSourceState.Failed when _retries < RetryDelays.Count:
                _runningSince = null;
                if (_failedAt is not { } since)
                {
                    _failedAt = clock.GetTimestamp();
                }
                else if (clock.GetElapsedTime(since) >= RetryDelays[_retries])
                {
                    _retries++;
                    _failedAt = null;
                    monitor.Stop();
                    monitor.Start();
                }

                break;
            case FrameSourceState.Running:
                _failedAt = null;
                _runningSince ??= clock.GetTimestamp();
                if (clock.GetElapsedTime(_runningSince.Value) >= Recovered)
                {
                    _retries = 0;
                }

                break;
        }

        var reading = monitor.Poll();
        bool finished = reading.Source.State == FrameSourceState.NoPermission
            || (reading.Source.State == FrameSourceState.Failed && _retries >= RetryDelays.Count);
        return new FrameSample(reading, finished);
    }
}
