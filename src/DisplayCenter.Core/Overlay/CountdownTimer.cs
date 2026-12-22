using System.Globalization;
using DisplayCenter.Core.Native;

namespace DisplayCenter.Core.Overlay;

/// <summary>Time since some fixed moment. It never goes back, and it goes on while the PC sleeps.</summary>
public interface IElapsedClock
{
    TimeSpan Now { get; }
}

/// <summary>
/// Windows' interrupt time (QueryInterruptTime): monotonic, not moved by changes of the date or time, and it
/// includes the time spent in sleep and hibernation. A running timer therefore counts sleep as elapsed time.
/// Environment.TickCount64 and the "unbiased" interrupt time are not used, because they may leave sleep out.
/// </summary>
public sealed class InterruptClock : IElapsedClock
{
    public static InterruptClock Instance { get; } = new();

    public TimeSpan Now
    {
        get
        {
            // The unit, 100 nanoseconds, is the tick of TimeSpan.
            Kernel32.QueryInterruptTime(out ulong time);
            return TimeSpan.FromTicks((long)time);
        }
    }
}

public enum TimerState
{
    Ready,
    Running,
    Paused,
    Finished,
}

/// <summary>
/// A timer that counts down from, or up to, a duration. It stores only when it started and how much had passed
/// before, and reads the clock when asked, so it needs no ticking to be right. Not thread safe.
/// </summary>
public sealed class CountdownTimer(IElapsedClock clock)
{
    private TimeSpan _duration = TimeSpan.FromMinutes(5);
    private TimeSpan _banked;
    private TimeSpan _since;
    private TimerState _state;

    /// <summary>Changing it sets the timer back.</summary>
    public TimeSpan Duration
    {
        get => _duration;
        set
        {
            var seconds = Math.Clamp(value.TotalSeconds, TimerSettings.MinimumSeconds, TimerSettings.MaximumSeconds);
            var clamped = TimeSpan.FromSeconds(seconds);
            if (clamped != _duration)
            {
                _duration = clamped;
                Reset();
            }
        }
    }

    public TimerState State => _state == TimerState.Running && Elapsed >= _duration ? TimerState.Finished : _state;

    /// <summary>At most the duration.</summary>
    public TimeSpan Elapsed
    {
        get
        {
            var elapsed = _state == TimerState.Running ? _banked + (clock.Now - _since) : _banked;
            return elapsed < _duration ? elapsed : _duration;
        }
    }

    public TimeSpan Remaining => _duration - Elapsed;

    /// <summary>Starts or continues. A finished timer starts over.</summary>
    public void Start()
    {
        var state = State;
        if (state == TimerState.Running)
        {
            return;
        }

        if (state == TimerState.Finished)
        {
            _banked = TimeSpan.Zero;
        }

        _since = clock.Now;
        _state = TimerState.Running;
    }

    public void Pause()
    {
        if (State == TimerState.Running)
        {
            _banked = Elapsed;
            _state = TimerState.Paused;
        }
    }

    public void Reset()
    {
        _banked = TimeSpan.Zero;
        _state = TimerState.Ready;
    }

    /// <summary>
    /// What the display shows: whole seconds left, rounded up so that zero means "done", or whole seconds passed.
    /// </summary>
    public string Text(bool countUp)
    {
        long seconds = countUp
            ? Elapsed.Ticks / TimeSpan.TicksPerSecond
            : (Remaining.Ticks + TimeSpan.TicksPerSecond - 1) / TimeSpan.TicksPerSecond;
        long hours = seconds / 3600;

        // The width follows the duration, so the panel does not change size while it runs.
        return _duration.TotalHours >= 1
            ? string.Create(CultureInfo.InvariantCulture, $"{hours}:{seconds / 60 % 60:00}:{seconds % 60:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{seconds / 60:00}:{seconds % 60:00}");
    }

    /// <summary>How long until the text next changes or the time is up; null while not running.</summary>
    public TimeSpan? UntilNextChange(bool countUp)
    {
        if (State != TimerState.Running)
        {
            return null;
        }

        long second = TimeSpan.TicksPerSecond;
        long part = countUp ? second - (Elapsed.Ticks % second) : Remaining.Ticks % second;
        var next = TimeSpan.FromTicks(part == 0 ? second : part);
        return next < Remaining ? next : Remaining;
    }
}
