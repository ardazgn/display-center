using DisplayCenter.Core.Profiles;
using DisplayCenter.Core.Scheduling;
using DisplayCenter.Core.Sessions;

namespace DisplayCenter.App.Services;

/// <summary>
/// Applies the profile chosen in Settings once per start, to each monitor as it is there to be read. What the
/// schedule has in force wins over the profile. A profile the user applies ends it. UI thread only.
/// </summary>
internal sealed class StartupProfileService : IDisposable
{
    private readonly SettingsService _settings;
    private readonly MonitorService _monitors;
    private readonly ProfileService _profiles;
    private readonly ScheduleService _schedule;
    private readonly IUiDispatcher _ui;
    private readonly Log _log;
    private readonly HashSet<MonitorId> _served = [];
    private readonly List<MonitorReport> _reports = [];
    private string? _id;
    private int _pending;
    private bool _started;
    private bool _finished;

    public StartupProfileService(
        SettingsService settings,
        MonitorService monitors,
        ProfileService profiles,
        ScheduleService schedule,
        IUiDispatcher ui,
        Log log)
    {
        _settings = settings;
        _monitors = monitors;
        _profiles = profiles;
        _schedule = schedule;
        _ui = ui;
        _log = log;
    }

    /// <summary>The applies started so far, for tests.</summary>
    public Task Running { get; private set; } = Task.CompletedTask;

    /// <summary>Takes the chosen profile as it is now: choosing another one counts from the next start.</summary>
    public void Start()
    {
        if (_started)
        {
            return;
        }

        _started = true;
        _id = _settings.Current.StartupProfile;
        if (_id is null)
        {
            return;
        }

        _monitors.MonitorsChanged += OnMonitorsChanged;
        _profiles.ApplyingChanged += OnApplyingChanged;
        Serve();
    }

    public void Dispose() => Finish();

    private void Finish()
    {
        _finished = true;
        _monitors.MonitorsChanged -= OnMonitorsChanged;
        _profiles.ApplyingChanged -= OnApplyingChanged;
    }

    private void OnMonitorsChanged(object? sender, EventArgs e) => Serve();

    private void OnApplyingChanged(object? sender, EventArgs e)
    {
        if (_profiles.ApplyingId is not null)
        {
            Finish();
        }
    }

    private void Serve()
    {
        if (_finished)
        {
            return;
        }

        if (_profiles.Find(_id!) is not { } stored)
        {
            _log.Warning("Profile at start: the profile is gone.");
            Finish();
            return;
        }

        ProfileTarget[] ready =
        [
            .. _monitors.Monitors
                .Where(m => m.Status == MonitorStatus.Ready)
                .Select(m => new ProfileTarget(m.Session, m.DisplayName)),
        ];
        ProfileTarget[] fresh = [.. ready.Where(t => !_served.Contains(t.Session.Id))];
        if (fresh.Length == 0)
        {
            return;
        }

        // Noted before writing, so that nothing is ever applied twice.
        _served.UnionWith(fresh.Select(t => t.Session.Id));

        var assigned = stored.Assign([.. ready.Select(t => t.Session.Id)]).Connected;
        var scheduled = Scheduled(ready);
        var targets = new List<ProfileTarget>();
        var monitors = new List<MonitorProfile>();
        foreach (var target in fresh)
        {
            var id = target.Session.Id;

            // A monitor the profile has nothing for is left to the schedule alone.
            if (!assigned.TryGetValue(id, out var own))
            {
                continue;
            }

            var settings = new Dictionary<string, uint>(own);
            foreach (var (feature, value) in scheduled.GetValueOrDefault(id) ?? new Dictionary<string, uint>())
            {
                settings[feature] = value;
            }

            targets.Add(target);
            monitors.Add(new MonitorProfile(id, target.Name, settings));
        }

        if (targets.Count == 0)
        {
            return;
        }

        // A profile the schedule has in force is the one to show, not this one.
        string? select = _schedule.InForce is { ProfileId: not null } ? null : stored.Id;
        _pending++;
        var run = ApplyAsync(
            new Profile { Id = stored.Id, Name = stored.Name, Monitors = monitors }, targets, select);
        Running = Running.IsCompleted ? run : Task.WhenAll(Running, run);
    }

    /// <summary>What the schedule entry in force sets, per monitor it is for.</summary>
    private Dictionary<MonitorId, IReadOnlyDictionary<string, uint>> Scheduled(IReadOnlyList<ProfileTarget> ready)
    {
        if (_schedule.InForce is not { } entry)
        {
            return [];
        }

        var stored = entry.ProfileId is { } id ? _profiles.Find(id) : null;
        return ScheduledSettings.Build(entry, ScheduledSettings.Targets(entry, ready), stored)
            .Monitors.ToDictionary(m => m.Id, m => m.Settings);
    }

    private async Task ApplyAsync(Profile profile, IReadOnlyList<ProfileTarget> targets, string? select)
    {
        var report = await _profiles
            .ApplyBehindAsync(profile, targets, "Profile at start", select)
            .ConfigureAwait(false);
        _ui.Post(() => Report(report));
    }

    /// <summary>
    /// Told when no run is still going, with everything from this start: a later success must not wipe an
    /// earlier failure from the page.
    /// </summary>
    private void Report(ProfileReport report)
    {
        _pending--;
        _reports.AddRange(report.Monitors);
        if (!_finished && _pending == 0 && _reports.Count > 0)
        {
            _profiles.ReportApplied(new ProfileReport(report.ProfileId, [.. _reports]));
        }
    }
}
