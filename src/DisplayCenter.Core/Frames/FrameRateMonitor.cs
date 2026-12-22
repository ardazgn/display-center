using System.Diagnostics;
using DisplayCenter.Core.Timing;

namespace DisplayCenter.Core.Frames;

/// <param name="Source">Whether frames are being received at all.</param>
/// <param name="Target">The program being measured, or null if none has been chosen yet.</param>
/// <param name="Frames">Its numbers; no data if it has presented nothing for about a second.</param>
public readonly record struct FrameRateReading(FrameSourceStatus Source, FrameTarget? Target, FrameSnapshot Frames);

/// <summary>
/// The frame rate of the foreground program: a source, statistics per process and the choice of target.
/// Call <see cref="Poll"/> a few times a second, always from the same thread, so that the target can be
/// debounced.
/// </summary>
public sealed class FrameRateMonitor : IDisposable
{
    private readonly IFrameSource _source;
    private readonly IForegroundWindows _windows;
    private readonly IClock _clock;
    private readonly TargetSelector _selector;
    private readonly ProcessFrameTable _table;

    /// <param name="source">Disposed with this object.</param>
    /// <param name="windows">The foreground window.</param>
    /// <param name="ownProcessId">Never measured.</param>
    /// <param name="clock">Its timestamps must be on the same scale as the source's.</param>
    /// <param name="ticksPerSecond">The scale of those timestamps.</param>
    public FrameRateMonitor(
        IFrameSource source, IForegroundWindows windows, int ownProcessId, IClock clock, long ticksPerSecond)
    {
        _source = source;
        _windows = windows;
        _clock = clock;
        _selector = new TargetSelector(ownProcessId, clock);
        _table = new ProcessFrameTable(ticksPerSecond);
        _source.Presented += OnPresented;
    }

    /// <summary>A monitor on the real trace session, ignoring this process.</summary>
    public static FrameRateMonitor CreateForCurrentProcess() => new(
        new EtwFrameSource(),
        new WindowsForegroundWindows(),
        Environment.ProcessId,
        SystemClock.Instance,
        Stopwatch.Frequency);

    public FrameSourceStatus Status => _source.Status;

    public FrameSourceStatus Start() => _source.Start();

    public void Stop()
    {
        _source.Stop();
        _table.Clear();
    }

    public FrameRateReading Poll()
    {
        var target = _selector.Update(_windows.GetForeground());
        var frames = target is null
            ? FrameSnapshot.NoData
            : _table.Snapshot(target.ProcessId, _clock.GetTimestamp());
        return new FrameRateReading(_source.Status, target, frames);
    }

    public void Dispose()
    {
        _source.Presented -= OnPresented;
        _source.Dispose();
    }

    private void OnPresented(FramePresent present) => _table.Add(present);
}
