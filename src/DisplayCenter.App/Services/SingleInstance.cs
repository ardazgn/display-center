namespace DisplayCenter.App.Services;

internal enum InstanceRequest
{
    ShowPanel,
    ShowWindow,
}

/// <summary>
/// One running copy per user session. A second start asks the first one to show itself and leaves. Demo mode
/// has names of its own, so it runs beside the real application.
/// </summary>
internal sealed class SingleInstance : IDisposable
{
    private readonly Mutex _mutex;
    private readonly EventWaitHandle _panel;
    private readonly EventWaitHandle _window;
    private readonly List<RegisteredWaitHandle> _waits = [];

    public SingleInstance(string name)
    {
        // "Local" is the Windows session: other users on the machine have their own copy.
        _mutex = new Mutex(initiallyOwned: false, $@"Local\{name}", out bool created);
        IsFirst = created;
        _panel = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\{name}.ShowPanel");
        _window = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\{name}.ShowWindow");
    }

    public static string NameFor(bool demo) => demo ? "DisplayCenter.Demo" : "DisplayCenter";

    /// <summary>The mutex did not exist before: nobody else is running.</summary>
    public bool IsFirst { get; }

    /// <summary>Asks the first instance to show something.</summary>
    public void Signal(InstanceRequest request) =>
        (request == InstanceRequest.ShowWindow ? _window : _panel).Set();

    /// <summary>Calls <paramref name="requested"/> on a pool thread for every request.</summary>
    public void Listen(Action<InstanceRequest> requested)
    {
        foreach (var (handle, request) in new[]
        {
            (_panel, InstanceRequest.ShowPanel), (_window, InstanceRequest.ShowWindow),
        })
        {
            _waits.Add(ThreadPool.RegisterWaitForSingleObject(
                handle, (_, _) => requested(request), null, Timeout.Infinite, executeOnlyOnce: false));
        }
    }

    public void Dispose()
    {
        foreach (var wait in _waits)
        {
            wait.Unregister(null);
        }

        _panel.Dispose();
        _window.Dispose();
        _mutex.Dispose();
    }
}
