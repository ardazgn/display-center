namespace DisplayCenter.Core.Frames;

/// <summary>
/// Presents from a real-time ETW session on the DXGI and Direct3D 9 providers. Nothing is injected into
/// or read from other processes.
///
/// The session has one fixed name. It outlives a process that is killed, so <see cref="Start"/> stops a
/// left-over one; a second running instance is told apart by a named handle and left alone (Failed, 183).
/// It stops on <see cref="Stop"/>, <see cref="Dispose"/> and normal process exit.
///
/// Delay: events sit in the session's buffers until these are flushed. Windows flushes at least once a
/// second (FlushTimer, whole seconds only); we also ask every quarter second, so a present normally arrives
/// within about 0.25 s, and within about 1 s if that request fails. Timestamps are taken at the present,
/// so the delay does not change the numbers, only how late they are.
/// </summary>
public sealed class EtwFrameSource : IFrameSource
{
    internal const string SessionName = "DisplayCenter-FrameRate";

    private const int AccessDenied = 5;
    private const int AlreadyExists = 183;
    private const int Aborted = 1223;
    private static readonly TimeSpan FlushInterval = TimeSpan.FromMilliseconds(250);

    private readonly IEtwApi _api;
    private readonly Lock _gate = new();
    private Run? _run;
    private bool _disposed;

    public EtwFrameSource()
        : this(new WindowsEtwApi())
    {
    }

    internal EtwFrameSource(IEtwApi api) => _api = api;

    public FrameSourceStatus Status { get; private set; }

    public event Action<FramePresent>? Presented;

    public event Action<FrameSourceStatus>? StatusChanged;

    public FrameSourceStatus Start()
    {
        FrameSourceStatus status;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_run is not null)
            {
                return Status;
            }

            int error = TryStart();
            Status = status = error switch
            {
                0 => new(FrameSourceState.Running),
                AccessDenied => new(FrameSourceState.NoPermission, error),
                _ => new(FrameSourceState.Failed, error),
            };
        }

        StatusChanged?.Invoke(status);
        return status;
    }

    public void Stop()
    {
        Run? run;
        lock (_gate)
        {
            run = _run;
            if (run is null)
            {
                if (Status.State == FrameSourceState.Stopped)
                {
                    return;
                }
            }
            else
            {
                Release(run);
            }

            Status = new(FrameSourceState.Stopped);
        }

        // Outside the lock: the reading thread takes it when it ends.
        if (run is not null && run.Thread != Thread.CurrentThread)
        {
            run.Thread.Join(TimeSpan.FromSeconds(5));
        }

        StatusChanged?.Invoke(new(FrameSourceState.Stopped));
    }

    public void Dispose()
    {
        Stop();
        lock (_gate)
        {
            _disposed = true;
        }
    }

    private int TryStart()
    {
        IDisposable? claim = _api.Claim(SessionName);
        if (claim is null)
        {
            return AlreadyExists;
        }

        int error = _api.StartSession(SessionName, out ulong session);
        if (error == AlreadyExists)
        {
            // Nobody holds the name, so this is what a crashed or killed run left behind.
            _api.StopSession(SessionName);
            error = _api.StartSession(SessionName, out session);
        }

        if (error != 0)
        {
            claim.Dispose();
            return error;
        }

        IEtwConsumer? consumer = null;
        try
        {
            error = _api.EnableProvider(
                session,
                PresentDecoder.DxgiProvider,
                PresentDecoder.Keywords,
                [PresentDecoder.DxgiPresent, PresentDecoder.DxgiPresentMultiplaneOverlay]);
            if (error == 0)
            {
                error = _api.EnableProvider(
                    session, PresentDecoder.Direct3D9Provider, PresentDecoder.Keywords, [PresentDecoder.Direct3D9Present]);
            }

            if (error == 0)
            {
                consumer = _api.Open(SessionName, OnEvent, out error);
            }
        }
        finally
        {
            // Never leave a session behind that nobody reads.
            if (consumer is null)
            {
                _api.StopSession(SessionName);
                claim.Dispose();
            }
        }

        if (consumer is null)
        {
            return error;
        }

        var run = new Run(consumer, claim);
        run.Thread = new Thread(() => Read(run)) { IsBackground = true, Name = "Frame events" };
        run.Flush = new Timer(_ => _api.Flush(session), null, FlushInterval, FlushInterval);
        _run = run;
        AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
        run.Thread.Start();
        return 0;
    }

    /// <summary>Stops the session of a run. Call with the lock held.</summary>
    private void Release(Run run)
    {
        _run = null;
        AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;
        run.Flush?.Dispose();
        _api.StopSession(SessionName);
        run.Claim.Dispose();
    }

    private void Read(Run run)
    {
        int error = run.Consumer.Process();
        FrameSourceStatus? ended = null;
        lock (_gate)
        {
            // Still the current run: we did not stop it, somebody else ended the session.
            if (_run == run)
            {
                Release(run);
                ended = Status = new(FrameSourceState.Failed, error == 0 ? Aborted : error);
            }
        }

        // Only the reading thread closes the trace, after it has finished with it.
        run.Consumer.Dispose();
        if (ended is { } status)
        {
            StatusChanged?.Invoke(status);
        }
    }

    private void OnEvent(in EtwEvent e)
    {
        if (PresentDecoder.TryDecode(e, out var present))
        {
            Presented?.Invoke(present);
        }
    }

    private void OnProcessExit(object? sender, EventArgs e) => Stop();

    private sealed class Run(IEtwConsumer consumer, IDisposable claim)
    {
        public IEtwConsumer Consumer { get; } = consumer;

        public IDisposable Claim { get; } = claim;

        public Thread Thread { get; set; } = null!;

        public Timer? Flush { get; set; }
    }
}
