using DisplayCenter.Core.Profiles;
using DisplayCenter.Core.Scheduling;
using DisplayCenter.Core.Sessions;

namespace DisplayCenter.App.Services;

/// <summary>What one run of an entry did.</summary>
/// <param name="Entry">The entry.</param>
/// <param name="Report">Null if its profile is gone.</param>
/// <param name="Manual">The user pressed "Try now".</param>
internal sealed record ScheduleRun(ScheduleEntry Entry, ProfileReport? Report, bool Manual);

/// <summary>Why an entry was not saved.</summary>
internal enum ScheduleError
{
    None,
    NoAction,
    NoDays,
    NoMonitor,
    SameTime,
    NotSaved,
}

/// <summary>
/// Keeps the schedule and runs it: one timer to the next entry, no longer than a minute. An entry is applied
/// once, to each monitor as it is there to be read; editing the schedule never writes. UI thread only; events
/// are raised on it.
/// </summary>
internal sealed class ScheduleService : IDisposable
{
    internal static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(1);

    /// <summary>A sleep that never reports its end must not stop the schedule for good.</summary>
    internal static readonly TimeSpan LongestHold = TimeSpan.FromMinutes(2);

    private readonly ScheduleStore _store;
    private readonly MonitorService _monitors;
    private readonly ProfileService _profiles;
    private readonly IUiDispatcher _ui;
    private readonly ITickScheduler _ticker;
    private readonly TimeProvider _time;
    private readonly Log _log;
    private DateTimeOffset? _heldSince;
    private bool _started;
    private bool _disposed;

    public ScheduleService(
        ScheduleStore store,
        MonitorService monitors,
        ProfileService profiles,
        IUiDispatcher ui,
        ITickScheduler ticker,
        TimeProvider time,
        Log log)
    {
        _store = store;
        _monitors = monitors;
        _profiles = profiles;
        _ui = ui;
        _ticker = ticker;
        _time = time;
        _log = log;
        Data = store.Load();
        if (store.Damaged)
        {
            log.Warning("Schedule: part of the file could not be read.");
        }
    }

    /// <summary>The schedule changed, or something that decides what is next.</summary>
    public event EventHandler? Changed;

    public event EventHandler<ScheduleRun>? Ran;

    /// <summary>A write is about to happen.</summary>
    public event EventHandler? Starting;

    public ScheduleData Data { get; private set; }

    public DateTimeOffset Now => _time.GetUtcNow();

    public TimeZoneInfo Zone => _time.LocalTimeZone;

    public bool IsPaused => Data.PausedUntil is { } until && until > Now;

    public Occurrence? Next => ScheduleCalculator.NextToRun(Data, Now, Zone);

    /// <summary>The entry that holds now; null while the schedule is off or paused.</summary>
    public ScheduleEntry? InForce =>
        Data.Enabled && !IsPaused ? ScheduleCalculator.InForce(Data.Entries, Now, Zone)?.Entry : null;

    /// <summary>The applies started so far, for tests.</summary>
    public Task Running { get; private set; } = Task.CompletedTask;

    /// <summary>Starts running: what is in force is applied once the monitors have been read, if it is due.</summary>
    public void Start()
    {
        if (_started)
        {
            return;
        }

        _started = true;
        _monitors.MonitorsChanged += OnMonitorsChanged;
        Check();
    }

    /// <summary>Wait, for example while the PC sleeps and until the monitors have been read again.</summary>
    public void Hold() => _heldSince = Now;

    public void Release()
    {
        _heldSince = null;
        Check();
    }

    /// <summary>Looks at the clock and the monitors, and applies what is due.</summary>
    public void Check()
    {
        if (!_started || _disposed)
        {
            return;
        }

        // The time zone may have changed since it was last read.
        TimeZoneInfo.ClearCachedData();
        var now = Now;
        if (_heldSince is { } held && now - held < LongestHold && now >= held)
        {
            Arm();
            return;
        }

        _heldSince = null;
        var decision = ScheduleCalculator.Evaluate(Data, now, Zone);
        bool changed = !ReferenceEquals(decision.Data, Data);
        Data = decision.Data;
        ProfileTarget[] targets = [];
        if (decision.Due is { } due)
        {
            var served = Data.Last!.Served;
            targets = [.. ScheduledSettings.Targets(due.Entry, Ready()).Where(t => !served.Contains(t.Session.Id))];
            if (targets.Length > 0)
            {
                // Noted before writing, so that nothing is ever applied twice.
                Data = Data with { Last = Data.Last with { Served = [.. served, .. targets.Select(t => t.Session.Id)] } };
                changed = true;
            }
        }

        if (changed)
        {
            Keep();
        }

        Arm();
        if (targets.Length > 0)
        {
            Run(decision.Due!.Entry, targets, manual: false);
        }
    }

    /// <summary>Turning the schedule on applies the entry in force now.</summary>
    public bool SetEnabled(bool enabled) => Change(
        data => data with { Enabled = enabled, PausedUntil = null }, apply: enabled);

    /// <summary>Turning an entry on applies the entry in force now.</summary>
    public bool SetEntryEnabled(string id, bool enabled) => Change(
        data => data with { Entries = [.. data.Entries.Select(e => e.Id == id ? e with { Enabled = enabled } : e)] },
        apply: enabled);

    /// <summary>Adds or replaces an entry. Writes to no monitor.</summary>
    public ScheduleError Save(ScheduleEntry entry)
    {
        entry = entry.Normalized();
        if (!entry.HasAction)
        {
            return ScheduleError.NoAction;
        }

        if (entry.Days == Weekdays.None)
        {
            return ScheduleError.NoDays;
        }

        if (Data.Entries.Any(entry.Collides))
        {
            return ScheduleError.SameTime;
        }

        bool saved = Change(data => data with
        {
            Entries = Sorted(data.Entries.Any(e => e.Id == entry.Id)
                ? data.Entries.Select(e => e.Id == entry.Id ? entry : e)
                : data.Entries.Append(entry)),
        });
        return saved ? ScheduleError.None : ScheduleError.NotSaved;
    }

    public bool Delete(string id) =>
        Change(data => data with { Entries = [.. data.Entries.Where(e => e.Id != id)] });

    /// <summary>Entries to start from; the schedule stays off until the user turns it on.</summary>
    public bool CreateExample(IEnumerable<ScheduleEntry> entries) =>
        Change(data => data with { Enabled = false, Entries = Sorted(entries) });

    /// <summary>Nothing runs until midnight, and what would have run is skipped.</summary>
    public void SetPaused(bool paused)
    {
        Data = Data with { PausedUntil = paused ? ScheduleCalculator.Tomorrow(Now, Zone) : null };
        Keep();
        Check();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The user asked to see what an entry does.</summary>
    public void TryNow(string id)
    {
        if (Data.Entries.FirstOrDefault(e => e.Id == id) is { } entry)
        {
            Run(entry, [.. ScheduledSettings.Targets(entry, Ready())], manual: true);
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _monitors.MonitorsChanged -= OnMonitorsChanged;
        _ticker.Cancel();
    }

    private static ScheduleEntry[] Sorted(IEnumerable<ScheduleEntry> entries) => [.. entries.OrderBy(e => e.Time)];

    private void OnMonitorsChanged(object? sender, EventArgs e) => Check();

    private ProfileTarget[] Ready() =>
    [
        .. _monitors.Monitors
            .Where(m => m.Status == MonitorStatus.Ready)
            .Select(m => new ProfileTarget(m.Session, m.DisplayName)),
    ];

    private bool Change(Func<ScheduleData, ScheduleData> change, bool apply = false)
    {
        var before = Data;
        var after = change(before);
        if (apply)
        {
            after = after with { Last = null };
        }
        else if (ScheduleCalculator.InForce(after.Entries, Now, Zone) is { } current && current.Is(after.Last))
        {
            // Monitors that are here do not get an edited entry; one that is away still gets it on return.
            after = after with
            {
                Last = after.Last! with { Served = [.. after.Last.Served.Union(Ready().Select(t => t.Session.Id))] },
            };
        }
        else
        {
            after = ScheduleCalculator.Settle(after, Now, Zone);
        }

        Data = after;
        bool saved = Keep();
        if (!saved)
        {
            Data = before;
        }

        Check();
        Changed?.Invoke(this, EventArgs.Empty);
        return saved;
    }

    private bool Keep()
    {
        bool saved = _store.Save(Data);
        if (!saved)
        {
            _log.Warning("The schedule could not be saved.");
        }

        return saved;
    }

    private void Arm()
    {
        var wait = LongestWait;
        if (Next is { } next && next.At - Now < wait)
        {
            wait = next.At - Now;
        }

        _ticker.Schedule(wait > TimeSpan.FromSeconds(1) ? wait : TimeSpan.FromSeconds(1), OnTick);
    }

    private void OnTick()
    {
        Check();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Run(ScheduleEntry entry, ProfileTarget[] targets, bool manual)
    {
        Starting?.Invoke(this, EventArgs.Empty);
        var run = ApplyAsync(entry, targets, manual);
        Running = Running.IsCompleted ? run : Task.WhenAll(Running, run);
    }

    private async Task ApplyAsync(ScheduleEntry entry, ProfileTarget[] targets, bool manual)
    {
        Profile? stored = entry.ProfileId is { } id ? _profiles.Find(id) : null;
        ProfileReport? report = null;
        if (entry.ProfileId is null || stored is not null)
        {
            report = await _profiles
                .ApplyBehindAsync(ScheduledSettings.Build(entry, targets, stored), targets, "Schedule", entry.ProfileId)
                .ConfigureAwait(false);
        }
        else
        {
            _log.Warning("Schedule: the profile of an entry is gone.");
        }

        _ui.Post(() => Ran?.Invoke(this, new ScheduleRun(entry, report, manual)));
    }
}
