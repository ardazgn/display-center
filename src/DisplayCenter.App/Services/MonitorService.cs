using DisplayCenter.Core.Capabilities;
using DisplayCenter.Core.Discovery;
using DisplayCenter.Core.Safety;
using DisplayCenter.Core.Sessions;

namespace DisplayCenter.App.Services;

internal enum MonitorStatus
{
    /// <summary>First read in progress.</summary>
    Loading,
    Ready,

    /// <summary>Found, but not a single setting could be read.</summary>
    NotResponding,
}

/// <summary>One monitor and its session. <see cref="Info"/> and <see cref="Status"/> change on the UI thread.</summary>
internal sealed class ManagedMonitor
{
    public ManagedMonitor(DetectedMonitor info, Resolution? resolution, MonitorSession session)
    {
        Info = info;
        Resolution = resolution;
        Session = session;
    }

    public DetectedMonitor Info { get; set; }

    public Resolution? Resolution { get; set; }

    public MonitorSession Session { get; }

    public MonitorStatus Status { get; set; } = MonitorStatus.Loading;

    public MonitorId Id => Info.Id;

    /// <summary>The name shown to the user.</summary>
    public string DisplayName
    {
        get
        {
            string name = Info.FriendlyName.Length > 0 ? Info.FriendlyName : Id.Model;
            return Id.IsAsus && !name.StartsWith("ASUS", StringComparison.OrdinalIgnoreCase) ? "ASUS " + name : name;
        }
    }

    /// <summary>The capabilities string is being read again, so the cache has to be rewritten.</summary>
    public bool RereadCapabilities { get; init; }

    /// <summary>Key of this monitor in the settings.</summary>
    public string Key => $"{Id.Model}|{Id.Instance}";
}

/// <summary>
/// Owns the monitor sessions. Enumeration, opening, reading and closing happen off the UI thread; events are
/// posted to it. <see cref="RescanAsync"/> keeps the sessions of monitors that are still there, so that it can
/// be called again on display changes and resume.
/// </summary>
internal sealed class MonitorService : IDisposable
{
    private readonly IMonitorSource _source;
    private readonly IUiDispatcher _ui;
    private readonly CapabilitiesCache? _cache;
    private readonly Func<MonitorSessionOptions> _options;
    private readonly Log _log;
    private readonly SemaphoreSlim _scan = new(1, 1);
    private readonly object _gate = new();
    private readonly Dictionary<MonitorId, ManagedMonitor> _open = [];
    private bool _disposed;
    private int _known;

    public MonitorService(
        IMonitorSource source,
        IUiDispatcher ui,
        CapabilitiesCache? cache,
        Func<MonitorSessionOptions> options,
        Log log)
    {
        _source = source;
        _ui = ui;
        _cache = cache;
        _options = options;
        _log = log;
    }

    /// <summary>The monitors, in enumeration order. UI thread.</summary>
    public IReadOnlyList<ManagedMonitor> Monitors { get; private set; } = [];

    /// <summary>True until the first enumeration has finished.</summary>
    public bool IsScanningFirstTime { get; private set; } = true;

    /// <summary>The list of monitors or the status of one changed.</summary>
    public event EventHandler? MonitorsChanged;

    public event EventHandler<(ManagedMonitor Monitor, string FeatureId)>? ValueChanged;

    /// <summary>Enumerates, opens what is new, closes what is gone and reads all settings. Writes nothing.</summary>
    /// <param name="reopen">Close every session and start over, for example when session options changed.</param>
    /// <param name="rereadCapabilities">Do not trust the capabilities cache; implies <paramref name="reopen"/>.</param>
    /// <param name="keepTrying">
    /// More attempts will follow: a monitor that does not answer stays "loading" instead of "not responding".
    /// </param>
    /// <returns>How many monitors did not answer, plus how many of the known ones were not found.</returns>
    public async Task<int> RescanAsync(bool reopen = false, bool rereadCapabilities = false, bool keepTrying = false)
    {
        await _scan.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed)
            {
                return 0;
            }

            var found = await Task.Run(() => Open(reopen || rereadCapabilities, rereadCapabilities))
                .ConfigureAwait(false);
            int missing = Math.Max(0, _known - found.Count);
            if (!keepTrying || missing == 0)
            {
                _known = found.Count;
            }

            _ui.Post(() => Publish(found));
            var answered = await Task.WhenAll(found.Select(f => RefreshAsync(f.Monitor, keepTrying)))
                .ConfigureAwait(false);
            return missing + answered.Count(a => !a);
        }
        catch (Exception e)
        {
            _log.Error("Scanning for monitors failed", e);
            _ui.Post(() =>
            {
                // Sessions closed by this scan must not stay on screen: nothing would answer them.
                Monitors = [.. Monitors.Where(IsOpen)];
                IsScanningFirstTime = false;
                MonitorsChanged?.Invoke(this, EventArgs.Empty);
            });
            return 1;
        }
        finally
        {
            _scan.Release();
        }
    }

    /// <summary>Reads the settings again, for changes made with the monitor's own buttons. Writes nothing.</summary>
    public Task RefreshAllAsync() => Task.WhenAll(Monitors.Select(m => RefreshAsync(m, keepTrying: false)));

    private bool IsOpen(ManagedMonitor monitor)
    {
        lock (_gate)
        {
            return _open.TryGetValue(monitor.Id, out var open) && ReferenceEquals(open, monitor);
        }
    }

    public void Dispose()
    {
        ManagedMonitor[] monitors;
        lock (_gate)
        {
            _disposed = true;
            monitors = [.. _open.Values];
            _open.Clear();
        }

        Parallel.ForEach(monitors, m => m.Session.Dispose());
    }

    private List<(ManagedMonitor Monitor, DetectedMonitor Info, Resolution? Resolution)> Open(
        bool reopen, bool rereadCapabilities)
    {
        var detected = _source.Enumerate();
        var result = new List<(ManagedMonitor, DetectedMonitor, Resolution?)>();
        var closing = new List<ManagedMonitor>();
        lock (_gate)
        {
            var present = detected.Select(d => d.Id).ToHashSet();
            foreach (var (id, monitor) in _open.ToArray())
            {
                if (reopen || !present.Contains(id))
                {
                    closing.Add(monitor);
                    _open.Remove(id);
                }
            }
        }

        // Close before opening, so that one monitor never has two sessions talking to it.
        foreach (var monitor in closing)
        {
            monitor.Session.ValueChanged -= OnValueChanged;
            monitor.Session.Dispose();
        }

        foreach (var info in detected)
        {
            var resolution = _source.GetResolution(info);
            lock (_gate)
            {
                if (_disposed)
                {
                    break;
                }

                if (!_open.TryGetValue(info.Id, out var monitor))
                {
                    var options = _options() with
                    {
                        CachedCapabilities = _cache?.TryLoad(info.Id.Model),
                        RereadCapabilities = rereadCapabilities,
                    };
                    monitor = new ManagedMonitor(info, resolution, info.OpenSession(options))
                    {
                        RereadCapabilities = rereadCapabilities,
                    };
                    monitor.Session.ValueChanged += OnValueChanged;
                    _open.Add(info.Id, monitor);
                }

                result.Add((monitor, info, resolution));
            }
        }

        _log.Info($"Scan found {result.Count} monitor(s): " +
            string.Join(", ", result.Select(r => $"{r.Item2.Id.Model} ({r.Item2.Connection})")));
        return result;
    }

    private void Publish(List<(ManagedMonitor Monitor, DetectedMonitor Info, Resolution? Resolution)> found)
    {
        foreach (var (monitor, info, resolution) in found)
        {
            monitor.Info = info;
            monitor.Resolution = resolution;
            if (monitor.Status == MonitorStatus.NotResponding)
            {
                monitor.Status = MonitorStatus.Loading;
            }
        }

        Monitors = [.. found.Select(f => f.Monitor)];
        IsScanningFirstTime = false;
        MonitorsChanged?.Invoke(this, EventArgs.Empty);
    }

    private async Task<bool> RefreshAsync(ManagedMonitor monitor, bool keepTrying)
    {
        bool answered;
        try
        {
            answered = await monitor.Session.RefreshAsync().ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            return true;
        }
        catch (OperationCanceledException)
        {
            return true;
        }
        catch (Exception e)
        {
            _log.Error($"Reading {monitor.Id.Model} failed", e);
            answered = false;
        }

        if (monitor.Session.Capabilities is { } capabilities && _cache is not null
            && (monitor.RereadCapabilities || _cache.TryLoad(monitor.Id.Model) is null))
        {
            _cache.Save(monitor.Id.Model, capabilities.Raw);
        }

        var unread = monitor.Session.Features
            .Where(f => f.State is FeatureState.Failed or FeatureState.Unknown)
            .Select(f => f.Id)
            .ToList();
        if (!answered)
        {
            _log.Warning($"{monitor.Id.Model}: no setting could be read; DDC/CI may be off or blocked.");
        }
        else if (unread.Count > 0)
        {
            _log.Warning($"{monitor.Id.Model}: could not read {string.Join(", ", unread)}.");
        }

        _ui.Post(() =>
        {
            monitor.Status = answered ? MonitorStatus.Ready
                : keepTrying ? MonitorStatus.Loading
                : MonitorStatus.NotResponding;
            MonitorsChanged?.Invoke(this, EventArgs.Empty);
        });
        return answered;
    }

    private void OnValueChanged(object? sender, FeatureValueChangedEventArgs e)
    {
        ManagedMonitor? monitor;
        lock (_gate)
        {
            monitor = _open.Values.FirstOrDefault(m => ReferenceEquals(m.Session, sender));
        }

        if (monitor is not null)
        {
            _ui.Post(() => ValueChanged?.Invoke(this, (monitor, e.FeatureId)));
        }
    }

    /// <summary>Session options the application uses; dry run comes from the environment.</summary>
    public static MonitorSessionOptions SessionOptions(bool experimental, Log log) => new()
    {
        AllowUnverified = experimental,
        Guard = WriteGuardOptions.FromEnvironment(w => log.Info($"Dry run: VCP 0x{w.Code:X2} = {w.Value}")),
    };
}
