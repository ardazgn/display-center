using DisplayCenter.Core.Settings;

namespace DisplayCenter.App.Services;

/// <summary>Holds the current settings and saves them a moment after the last change.</summary>
internal sealed class SettingsService : IDisposable
{
    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(400);

    private readonly object _gate = new();
    private readonly SettingsStore _store;
    private readonly Log _log;
    private readonly Timer _timer;
    private bool _dirty;

    public SettingsService(SettingsStore store, Log log)
    {
        _store = store;
        _log = log;
        Current = store.Load();
        _timer = new Timer(_ => Flush());
    }

    public AppSettings Current { get; private set; }

    public event EventHandler? Changed;

    /// <summary>Call on the UI thread.</summary>
    public void Update(Func<AppSettings, AppSettings> change)
    {
        lock (_gate)
        {
            Current = change(Current).Normalized();
            _dirty = true;
        }

        _timer.Change(SaveDelay, Timeout.InfiniteTimeSpan);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Flush()
    {
        lock (_gate)
        {
            if (!_dirty)
            {
                return;
            }

            _dirty = false;
            if (!_store.Save(Current))
            {
                _log.Warning("Settings could not be saved.");
            }
        }
    }

    public void Dispose()
    {
        _timer.Dispose();
        Flush();
    }
}
