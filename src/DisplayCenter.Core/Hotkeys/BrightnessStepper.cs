using DisplayCenter.Core.Sessions;
using DisplayCenter.Core.Timing;

namespace DisplayCenter.Core.Hotkeys;

/// <summary>A monitor's brightness as currently known.</summary>
/// <param name="Value">The session's value, which may be pending or stale.</param>
/// <param name="Maximum">Must be above 0; leave locked and unread monitors out.</param>
public sealed record BrightnessReading(MonitorId Id, uint Value, uint Maximum);

/// <summary>The value to request from a monitor.</summary>
public sealed record BrightnessTarget(MonitorId Id, uint Value);

/// <summary>
/// Arithmetic for brightness up and down on several monitors. It remembers what it asked for, so quick presses
/// add up exactly even while readings lag behind, and monitors keep their distance from each other when one
/// reaches an end of its range. Not thread safe.
/// </summary>
/// <remarks>
/// Each monitor has a level in percent that may lie outside 0-100; the monitor shows it clamped. Levels stop
/// moving once every monitor is at the same end, so the first press in the other direction is always visible.
/// </remarks>
public sealed class BrightnessStepper
{
    private readonly Dictionary<MonitorId, int> _levels = [];
    private readonly IClock _clock;
    private readonly TimeSpan _memory;
    private long _lastStep;

    /// <param name="clock">For telling a burst of presses from a later one.</param>
    /// <param name="memory">
    /// How long after a press readings are not believed over what was requested. Later, a reading that differs
    /// means the value was changed elsewhere (slider, monitor buttons, profile) and is taken over.
    /// </param>
    public BrightnessStepper(IClock? clock = null, TimeSpan? memory = null)
    {
        _clock = clock ?? SystemClock.Instance;
        _memory = memory ?? TimeSpan.FromSeconds(2);
    }

    /// <summary>Forgets what was requested. Call when brightness is set by other means.</summary>
    public void Reset() => _levels.Clear();

    /// <summary>
    /// Moves all monitors by <paramref name="delta"/> percentage points and returns what each should now be.
    /// Monitors already at the end are included with their unchanged value.
    /// </summary>
    public IReadOnlyList<BrightnessTarget> Step(IReadOnlyList<BrightnessReading> monitors, int delta)
    {
        ArgumentNullException.ThrowIfNull(monitors);
        var usable = monitors.Where(m => m.Maximum > 0).ToList();
        if (usable.Count == 0)
        {
            return [];
        }

        bool recent = _levels.Count > 0 && _clock.GetElapsedTime(_lastStep) < _memory;
        var levels = new int[usable.Count];
        for (int i = 0; i < usable.Count; i++)
        {
            var monitor = usable[i];
            levels[i] = _levels.TryGetValue(monitor.Id, out int level)
                && (recent || ToValue(level, monitor.Maximum) == monitor.Value)
                    ? level
                    : ToLevel(monitor.Value, monitor.Maximum);
        }

        int move = delta > 0
            ? Math.Min(delta, Math.Max(0, 100 - levels.Min()))
            : Math.Max(delta, Math.Min(0, -levels.Max()));
        _lastStep = _clock.GetTimestamp();

        var targets = new BrightnessTarget[usable.Count];
        for (int i = 0; i < usable.Count; i++)
        {
            _levels[usable[i].Id] = levels[i] + move;
            targets[i] = new BrightnessTarget(usable[i].Id, ToValue(levels[i] + move, usable[i].Maximum));
        }

        return targets;
    }

    private static uint ToValue(int level, uint maximum) =>
        (uint)Math.Round(Math.Clamp(level, 0, 100) * (double)maximum / 100, MidpointRounding.AwayFromZero);

    private static int ToLevel(uint value, uint maximum) =>
        (int)Math.Round(Math.Min(value, maximum) * 100.0 / maximum, MidpointRounding.AwayFromZero);
}
