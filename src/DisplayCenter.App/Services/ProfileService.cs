using System.IO;
using DisplayCenter.Core.Profiles;
using DisplayCenter.Core.Sessions;

namespace DisplayCenter.App.Services;

/// <summary>
/// The stored profiles and applying them. Events are raised on the UI thread. <see cref="ApplyAsync"/> is for
/// user actions alone; <see cref="ApplyBehindAsync"/> is for the schedule and the profile at start.
/// </summary>
internal sealed class ProfileService
{
    private readonly ProfileStore _store;
    private readonly SettingsService _settings;
    private readonly ProfileApplier _applier;
    private readonly MonitorService _monitors;
    private readonly IUiDispatcher _ui;
    private readonly Log _log;
    private int _generation;
    private string? _lastApplied;

    public ProfileService(
        ProfileStore store,
        SettingsService settings,
        MonitorService monitors,
        IUiDispatcher ui,
        Log log,
        ProfileApplierOptions? options = null)
    {
        _store = store;
        _settings = settings;
        _monitors = monitors;
        _ui = ui;
        _log = log;
        _applier = new ProfileApplier(options);
        if (store.LoadStatus is ProfileLoadStatus.Recovered or ProfileLoadStatus.Unreadable)
        {
            log.Warning($"Profiles: {store.LoadStatus}.");
        }
    }

    /// <summary>The list, a profile in it or its order changed.</summary>
    public event EventHandler? Changed;

    /// <summary>A profile started to be applied, or the last one finished.</summary>
    public event EventHandler? ApplyingChanged;

    /// <summary>Another profile was selected. It may come without any value changing.</summary>
    public event EventHandler? SelectedChanged;

    /// <summary>
    /// The newest apply, or the profile at start, finished; runs that were superseded do not report.
    /// </summary>
    public event EventHandler<ProfileReport>? Applied;

    public IReadOnlyList<Profile> Profiles => _store.Profiles;

    public ProfileLoadStatus LoadStatus => _store.LoadStatus;

    /// <summary>The profile being applied, or null.</summary>
    public string? ApplyingId { get; private set; }

    /// <summary>
    /// The profile applied last, whatever was changed since; without one, the profile the monitors are set to.
    /// Null if there is neither.
    /// </summary>
    public Profile? Selected => Stored ?? ProfileMatcher.FindActive(Profiles, Snapshots());

    /// <summary>A profile is selected and a monitor is known to be set to something else.</summary>
    public bool IsSelectedChanged => Selected is { } selected && ProfileMatcher.Differs(selected, Snapshots());

    private Profile? Stored => _settings.Current.SelectedProfile is { } id ? Find(id) : null;

    /// <summary>The profiles for the tray menu, the selected one checked.</summary>
    public IReadOnlyList<TrayProfile> TrayProfiles()
    {
        string? selected = Selected?.Id;
        return [.. Profiles.Select(p => new TrayProfile(p.Id, p.Name, p.Id == selected))];
    }

    private MonitorSnapshot[] Snapshots() =>
        [.. _monitors.Monitors
            .Where(m => m.Status == MonitorStatus.Ready)
            .Select(m => new MonitorSnapshot(m.Id, m.Session.Features))];

    public Profile? Find(string id) => Profiles.FirstOrDefault(p => p.Id == id);

    /// <summary>The profile after the one being applied, applied last or selected.</summary>
    public Profile? Next() =>
        ProfileMatcher.Next(Profiles, ApplyingId ?? _lastApplied ?? Selected?.Id);

    /// <returns>The stored profile, or null if it could not be saved.</returns>
    public Profile? Add(Profile profile)
    {
        Profile? added = null;
        Save(() =>
        {
            added = _store.Add(profile);
            return true;
        });

        // A new profile is made from what the monitors are set to.
        if (added is not null && Stored is null && ProfileMatcher.IsActive(added, Snapshots()))
        {
            Select(added.Id);
        }

        return added;
    }

    public bool Update(Profile profile) => Save(() => _store.Update(profile));

    public bool Move(string id, int index) => Save(() => _store.Move(id, index));

    public bool Delete(string id) => Save(() =>
    {
        if (!_store.Delete(id))
        {
            return false;
        }

        if (_lastApplied == id)
        {
            _lastApplied = null;
        }

        if (_settings.Current.SelectedProfile == id)
        {
            _settings.Update(s => s with { SelectedProfile = null });
        }

        return true;
    });

    /// <returns>The report, or null if there is no such profile or another one was started meanwhile.</returns>
    public async Task<ProfileReport?> ApplyAsync(string id)
    {
        if (Find(id) is not { } profile)
        {
            return null;
        }

        int generation = ++_generation;
        _lastApplied = id;
        ApplyingId = id;
        ApplyingChanged?.Invoke(this, EventArgs.Empty);

        List<ProfileTarget> targets =
            [.. _monitors.Monitors.Select(m => new ProfileTarget(m.Session, m.DisplayName))];
        ProfileReport? report = null;
        try
        {
            report = await _applier.ApplyAsync(profile, targets).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            _log.Error("Applying a profile failed", e);
        }

        if (report is not null)
        {
            LogMisses("Profile", report);
        }

        bool newest = generation == Volatile.Read(ref _generation);
        _ui.Post(() =>
        {
            if (generation != _generation)
            {
                return;
            }

            ApplyingId = null;
            if (report is not null && Took(report))
            {
                Select(id);
            }

            ApplyingChanged?.Invoke(this, EventArgs.Empty);
            if (report is not null)
            {
                Applied?.Invoke(this, report);
            }
        });
        return newest ? report : null;
    }

    /// <summary>
    /// Applies what the user did not just ask for: it waits for what the user is applying instead of cancelling
    /// it, and is not shown as a profile being applied. An empty report if it could not run.
    /// </summary>
    /// <param name="what">Who asked, for the log.</param>
    /// <param name="select">
    /// The stored profile to select if any of it took and the user has applied none meanwhile; null to leave the
    /// selection alone.
    /// </param>
    public async Task<ProfileReport> ApplyBehindAsync(
        Profile profile, IReadOnlyList<ProfileTarget> targets, string what, string? select = null)
    {
        int generation = Volatile.Read(ref _generation);
        try
        {
            var report = await _applier.ApplyBehindAsync(profile, targets).ConfigureAwait(false);
            LogMisses(what, report);
            if (select is not null && Took(report))
            {
                _ui.Post(() =>
                {
                    if (generation == _generation)
                    {
                        Select(select);
                    }
                });
            }

            return report;
        }
        catch (Exception e)
        {
            _log.Error($"{what}: applying failed", e);
            return new ProfileReport(profile.Id, []);
        }
    }

    /// <summary>Tells the listeners what an apply made here did. UI thread.</summary>
    public void ReportApplied(ProfileReport report) => Applied?.Invoke(this, report);

    /// <summary>At least one setting is now as asked.</summary>
    private static bool Took(ProfileReport report) => report.Monitors.Any(
        m => m.Settings.Any(s => s.Result is SettingResult.Applied or SettingResult.AlreadySet));

    /// <summary>UI thread.</summary>
    private void Select(string id)
    {
        // It may have been deleted while it was being applied.
        if (Find(id) is null)
        {
            return;
        }

        _lastApplied = id;
        if (_settings.Current.SelectedProfile != id)
        {
            _settings.Update(s => s with { SelectedProfile = id });
            SelectedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void LogMisses(string what, ProfileReport report)
    {
        if (report.Succeeded)
        {
            return;
        }

        var missed = report.Monitors.SelectMany(m => m.Settings.Select(s => $"{m.Id.Model} {s.FeatureId}: {s.Result}"));
        _log.Warning($"{what} not fully applied: " + string.Join(", ", missed));
    }

    private bool Save(Func<bool> change)
    {
        bool changed;
        try
        {
            changed = change();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _log.Error("Profiles could not be saved", e);
            return false;
        }

        if (changed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }

        return changed;
    }
}
