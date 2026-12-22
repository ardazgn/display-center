using DisplayCenter.Core.Frames;
using DisplayCenter.Core.Timing;

namespace DisplayCenter.App.Services;

/// <summary>
/// One background thread per start: it opens the trace session, polls it about four times a second and closes
/// it again. Stopping only signals the thread, and a new one first waits for the old one, so that two sessions
/// never overlap. While stopped there is no thread.
/// </summary>
internal sealed class FrameFeed(Func<FrameRateMonitor> create, IUiDispatcher ui, Log log) : IFrameFeed
{
    internal static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(250);

    /// <summary>Closing the session can wait five seconds for its reader.</summary>
    private static readonly TimeSpan ExitWait = TimeSpan.FromSeconds(6);

    private CancellationTokenSource? _current;
    private Thread? _thread;

    public void Start(Action<FrameSample> report)
    {
        Stop();
        var stop = new CancellationTokenSource();
        var previous = _thread;
        _current = stop;
        _thread = new Thread(() => Run(previous, report, stop.Token)) { IsBackground = true, Name = "Frame rate" };
        _thread.Start();
    }

    public void Stop()
    {
        // Not disposed: the thread may still be looking at it, and without a timer it holds nothing.
        _current?.Cancel();
        _current = null;
    }

    /// <summary>Stops and waits, so that no session is left behind when the program ends.</summary>
    public void Dispose()
    {
        Stop();
        _thread?.Join(ExitWait);
    }

    private void Run(Thread? previous, Action<FrameSample> report, CancellationToken stop)
    {
        previous?.Join();
        if (stop.IsCancellationRequested)
        {
            return;
        }

        void Send(FrameSample sample) => ui.Post(() =>
        {
            if (!stop.IsCancellationRequested)
            {
                report(sample);
            }
        });

        try
        {
            using var monitor = create();
            var sampler = new FrameSampler(monitor, SystemClock.Instance);
            var last = default(FrameSourceStatus);
            do
            {
                var sample = sampler.Step();
                if (sample.Reading.Source != last)
                {
                    last = sample.Reading.Source;
                    log.Info($"Frame rate measuring: {last.State}, error {last.ErrorCode}.");
                }

                Send(sample);
                if (sample.Finished)
                {
                    return;
                }
            }
            while (!stop.WaitHandle.WaitOne(PollInterval));
        }
        catch (Exception e)
        {
            // A thread of our own: anything unhandled here would end the program.
            log.Error("Frame rate measuring failed", e);
            var status = new FrameSourceStatus(FrameSourceState.Failed, e.HResult);
            Send(new FrameSample(new FrameRateReading(status, null, FrameSnapshot.NoData), Finished: true));
        }
    }
}
