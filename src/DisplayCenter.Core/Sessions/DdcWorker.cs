namespace DisplayCenter.Core.Sessions;

/// <summary>
/// One background thread and one serial queue per monitor. Queued work with the same key coalesces: the
/// newest delegate replaces the older one, moves to the back of the queue, and both callers get the same
/// task. Work that already started is never replaced.
/// </summary>
public sealed class DdcWorker : IDisposable
{
    private readonly object _gate = new();
    private readonly LinkedList<WorkItem> _queue = new();
    private readonly Dictionary<string, LinkedListNode<WorkItem>> _keyed = [];
    private readonly CancellationTokenSource _stopping = new();
    private readonly TimeSpan _shutdownTimeout;
    private readonly Action? _onExit;
    private readonly Thread _thread;
    private bool _disposed;
    private bool _abandoned;
    private WorkItem? _current;

    /// <param name="name">Thread name, for diagnostics.</param>
    /// <param name="shutdownTimeout">How long <see cref="Dispose"/> waits for queued work to finish.</param>
    /// <param name="onExit">Runs on the worker thread after the last item.</param>
    public DdcWorker(string name, TimeSpan? shutdownTimeout = null, Action? onExit = null)
    {
        _shutdownTimeout = shutdownTimeout ?? TimeSpan.FromSeconds(2);
        _onExit = onExit;
        _thread = new Thread(Run) { IsBackground = true, Name = name };
        _thread.Start();
    }

    /// <summary>
    /// Queues work. The token passed to it is cancelled when the worker is being disposed: work should then
    /// skip anything optional (waits, verification) but still perform its write.
    /// </summary>
    public Task<T> RunAsync<T>(Func<CancellationToken, T> work, string? key = null)
    {
        ArgumentNullException.ThrowIfNull(work);
        lock (_gate)
        {
            if (_disposed)
            {
                return Task.FromException<T>(new ObjectDisposedException(nameof(DdcWorker)));
            }

            if (key is not null && _keyed.TryGetValue(key, out var existing))
            {
                var queued = existing.Value as WorkItem<T>
                    ?? throw new InvalidOperationException($"Work key '{key}' is reused with another result type.");
                queued.Work = work;
                _queue.Remove(existing);
                _queue.AddLast(existing);
                return queued.Task;
            }

            var item = new WorkItem<T>(key, work);
            var node = _queue.AddLast(item);
            if (key is not null)
            {
                _keyed[key] = node;
            }

            Monitor.Pulse(_gate);
            return item.Task;
        }
    }

    /// <summary>
    /// Stops accepting work and lets queued writes finish, waiting at most the shutdown timeout. A call stuck
    /// in the driver is left behind on the background thread; its task and all remaining ones are cancelled.
    /// Safe to call from the worker thread.
    /// </summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            Monitor.PulseAll(_gate);
        }

        _stopping.Cancel();
        if (Thread.CurrentThread != _thread && !_thread.Join(_shutdownTimeout))
        {
            lock (_gate)
            {
                _abandoned = true;
                _current?.Cancel();
                CancelQueued();
            }
        }
    }

    private void Run()
    {
        var token = _stopping.Token;
        while (Take() is { } item)
        {
            item.Execute(token);
        }

        try
        {
            _onExit?.Invoke();
        }
        catch (Exception)
        {
            // Nobody can observe a failure here, and an unhandled one would end the process.
        }
    }

    private WorkItem? Take()
    {
        lock (_gate)
        {
            while (_queue.Count == 0 && !_disposed)
            {
                Monitor.Wait(_gate);
            }

            if (_abandoned || _queue.First is not { } node)
            {
                CancelQueued();
                return null;
            }

            _queue.RemoveFirst();
            if (node.Value.Key is { } key)
            {
                _keyed.Remove(key);
            }

            _current = node.Value;
            return _current;
        }
    }

    private void CancelQueued()
    {
        foreach (var item in _queue)
        {
            item.Cancel();
        }

        _queue.Clear();
        _keyed.Clear();
    }

    private abstract class WorkItem(string? key)
    {
        public string? Key { get; } = key;

        public abstract void Execute(CancellationToken token);

        public abstract void Cancel();
    }

    private sealed class WorkItem<T>(string? key, Func<CancellationToken, T> work) : WorkItem(key)
    {
        // Continuations must not run on the worker thread, or a caller could block it.
        private readonly TaskCompletionSource<T> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Func<CancellationToken, T> Work { get; set; } = work;

        public Task<T> Task => _completion.Task;

        public override void Execute(CancellationToken token)
        {
            try
            {
                _completion.TrySetResult(Work(token));
            }
            catch (Exception e)
            {
                // Whatever the work throws belongs to its caller; the thread must survive.
                _completion.TrySetException(e);
            }
        }

        public override void Cancel() => _completion.TrySetCanceled();
    }
}
