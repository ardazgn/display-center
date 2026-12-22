using DisplayCenter.Core.Timing;

namespace DisplayCenter.Core.Frames;

/// <summary>
/// Whether the on-screen counter is shown for a reading. It is shown for a target that has numbers, is in front
/// and, unless any program is wanted, looks full screen. A target that leaves the front keeps the counter for
/// <see cref="Grace"/>, which is longer than the target's debounce, so that a short visit elsewhere does not
/// make it blink. Not thread safe.
/// </summary>
public sealed class CounterVisibility(IClock clock)
{
    public static readonly TimeSpan Grace = TimeSpan.FromMilliseconds(750);

    private int? _shown;
    private long? _leftAt;

    public bool Update(FrameRateReading reading, bool anyProgram)
    {
        if (reading.Source.State != FrameSourceState.Running
            || reading.Target is not { } target
            || !reading.Frames.HasData
            || !(anyProgram || target.LooksFullScreen))
        {
            return Hide();
        }

        if (target.IsForeground)
        {
            _shown = target.ProcessId;
            _leftAt = null;
            return true;
        }

        if (_shown != target.ProcessId)
        {
            return Hide();
        }

        _leftAt ??= clock.GetTimestamp();
        return clock.GetElapsedTime(_leftAt.Value) < Grace || Hide();
    }

    private bool Hide()
    {
        _shown = null;
        _leftAt = null;
        return false;
    }
}
