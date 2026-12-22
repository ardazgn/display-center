using DisplayCenter.Core.Features;
using DisplayCenter.Core.Sessions;
using DisplayCenter.Core.Timing;
using Ids = DisplayCenter.Core.Features.FeatureCatalog.Ids;

namespace DisplayCenter.Core.Profiles;

public sealed record ProfileApplierOptions
{
    public IClock Clock { get; init; } = SystemClock.Instance;

    /// <summary>Pause after a mode change, on top of the session's verification, before going on.</summary>
    public TimeSpan SettleDelay { get; init; } = TimeSpan.FromSeconds(1);
}

/// <summary>
/// Applies profiles to open sessions, one at a time per monitor and in parallel across monitors. Use one
/// instance for the whole application: starting a profile cancels what is left of the previous one.
/// </summary>
public sealed class ProfileApplier
{
    private readonly object _gate = new();
    private readonly Dictionary<MonitorId, Task> _tails = [];
    private readonly ProfileApplierOptions _options;
    private CancellationTokenSource? _current;
    private readonly List<CancellationTokenSource> _behind = [];

    public ProfileApplier(ProfileApplierOptions? options = null) => _options = options ?? new ProfileApplierOptions();

    /// <summary>
    /// Writes only values that differ. Within a monitor: GameVisual, then color preset, then a blue light filter
    /// being turned off, each left to settle, then everything else (a filter being turned on last), and finally a
    /// read-back of the whole set. A cancelled apply does not throw: the report says which settings were not
    /// reached.
    /// </summary>
    public Task<ProfileReport> ApplyAsync(
        Profile profile, IReadOnlyList<ProfileTarget> targets, CancellationToken cancellationToken = default) =>
        RunAsync(profile, targets, interrupt: true, cancellationToken);

    /// <summary>
    /// The same for something the user did not just ask for, such as the schedule: it cancels nothing and waits
    /// its turn on each monitor. A later <see cref="ApplyAsync"/> cancels what is left of it.
    /// </summary>
    public Task<ProfileReport> ApplyBehindAsync(
        Profile profile, IReadOnlyList<ProfileTarget> targets, CancellationToken cancellationToken = default) =>
        RunAsync(profile, targets, interrupt: false, cancellationToken);

    private async Task<ProfileReport> RunAsync(
        Profile profile, IReadOnlyList<ProfileTarget> targets, bool interrupt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(targets);
        var assignment = profile.Assign([.. targets.Select(t => t.Session.Id)]);
        var work = new List<Job>();
        CancellationTokenSource cancellation;
        CancellationToken token;

        lock (_gate)
        {
            cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            token = cancellation.Token;
            if (interrupt)
            {
                _current?.Cancel();
                _behind.ForEach(c => c.Cancel());
                _current = cancellation;
            }
            else
            {
                _behind.Add(cancellation);
            }

            // Queued here, all at once, so that two calls can never wait for each other.
            foreach (var target in targets)
            {
                var id = target.Session.Id;
                if (assignment.Connected.TryGetValue(id, out var settings))
                {
                    var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    work.Add(new Job(target, settings, _tails.GetValueOrDefault(id, Task.CompletedTask), done));
                    _tails[id] = done.Task;
                }
            }
        }

        try
        {
            var reports = await Task.WhenAll(work.Select(async w =>
            {
                try
                {
                    // Completed even if that run failed, so this never throws.
                    await w.Before.ConfigureAwait(false);
                    var run = new MonitorRun(w.Target.Session, w.Settings, _options, token);
                    return new MonitorReport(
                        w.Target.Session.Id, w.Target.Name, await run.ExecuteAsync().ConfigureAwait(false));
                }
                finally
                {
                    w.Done.SetResult();
                }
            })).ConfigureAwait(false);

            var absent = assignment.Absent.Select(m => new MonitorReport(
                m.Id,
                m.Name,
                [.. m.Settings.Select(s => new SettingReport(s.Key, s.Value, SettingResult.MonitorAbsent))]));
            return new ProfileReport(profile.Id, [.. reports, .. absent]);
        }
        finally
        {
            lock (_gate)
            {
                if (_current == cancellation)
                {
                    _current = null;
                }

                _behind.Remove(cancellation);

                cancellation.Dispose();
            }
        }
    }

    private sealed record Job(
        ProfileTarget Target,
        IReadOnlyDictionary<string, uint> Settings,
        Task Before,
        TaskCompletionSource Done);

    /// <summary>One profile on one monitor.</summary>
    private sealed class MonitorRun(
        MonitorSession session,
        IReadOnlyDictionary<string, uint> settings,
        ProfileApplierOptions options,
        CancellationToken token)
    {
        private readonly Dictionary<string, SettingResult> _results = [];
        private bool _wrote;
        private bool _wrongMode;

        public async Task<IReadOnlyList<SettingReport>> ExecuteAsync()
        {
            string[] ordered = [.. settings.Keys.OrderBy(Rank)];
            try
            {
                await ApplyAllAsync(ordered).ConfigureAwait(false);
            }
            catch (Exception e) when (e is ObjectDisposedException or OperationCanceledException)
            {
                // The session was closed underneath, typically because the monitor was unplugged.
            }

            var unreached = token.IsCancellationRequested ? SettingResult.Cancelled : SettingResult.Failed;
            return [.. ordered.Select(id => new SettingReport(id, settings[id], _results.GetValueOrDefault(id, unreached)))];
        }

        /// <summary>
        /// An ASUS filter may lock or alter the brightness, so it goes off before anything else is written and
        /// comes on after everything else.
        /// </summary>
        private bool TurnsFilterOff(string id) => id == Ids.BlueLight && settings[id] == 0;

        private int Rank(string id)
        {
            if (id == Ids.GameVisual)
            {
                return 0;
            }

            if (id == Ids.ColorPreset)
            {
                return 1;
            }

            if (id == Ids.BlueLight)
            {
                return settings[id] == 0 ? 2 : int.MaxValue;
            }

            int index = 0;
            while (index < FeatureCatalog.All.Count && FeatureCatalog.All[index].Id != id)
            {
                index++;
            }

            return index + 3;
        }

        private static bool IsMode(string id) => id is Ids.GameVisual or Ids.ColorPreset;

        private async Task ApplyAllAsync(string[] ordered)
        {
            if (token.IsCancellationRequested)
            {
                return;
            }

            if (session.Features.Count == 0)
            {
                await session.RefreshAsync(CancellationToken.None).ConfigureAwait(false);
            }

            foreach (string id in ordered.Where(id => IsMode(id) || TurnsFilterOff(id)))
            {
                if (token.IsCancellationRequested)
                {
                    return;
                }

                await ReadAsync([id]).ConfigureAwait(false);
                if (await ApplyAsync(id).ConfigureAwait(false))
                {
                    await Task.Run(() => options.Clock.Delay(options.SettleDelay, token), CancellationToken.None)
                        .ConfigureAwait(false);
                }

                _wrongMode |= IsMode(id)
                    && _results[id] is SettingResult.Failed or SettingResult.Locked or SettingResult.Unverified;
            }

            // Only now: a mode change brings its own values for the other settings.
            string[] rest = [.. ordered.Where(id => !IsMode(id) && !TurnsFilterOff(id))];
            await ApplyEachAsync(rest).ConfigureAwait(false);

            // One setting can unlock another that came before it.
            string[] locked = [.. rest.Where(id =>
                _results.TryGetValue(id, out var r) && r == SettingResult.Locked)];
            if (_wrote && locked.Length > 0)
            {
                await ApplyEachAsync(locked).ConfigureAwait(false);
            }

            if (_wrote)
            {
                await VerifyAsync(ordered).ConfigureAwait(false);
            }
        }

        private async Task ApplyEachAsync(string[] ids)
        {
            if (token.IsCancellationRequested || ids.Length == 0)
            {
                return;
            }

            await ReadAsync(ids).ConfigureAwait(false);
            foreach (string id in ids)
            {
                if (token.IsCancellationRequested)
                {
                    return;
                }

                await ApplyAsync(id).ConfigureAwait(false);
            }
        }

        private Task ReadAsync(string[] ids) => session.RefreshFeaturesAsync(ids, CancellationToken.None);

        /// <summary>Returns true if a write may have reached the monitor.</summary>
        private async Task<bool> ApplyAsync(string id)
        {
            uint requested = settings[id];
            var feature = Profile.CanContain(id) ? session.GetFeature(id) : null;
            SettingResult? known = feature switch
            {
                null => SettingResult.NotSupported,
                { State: FeatureState.Confirmed } when ProfileValues.Matches(feature, requested) => SettingResult.AlreadySet,
                { State: FeatureState.Locked } => SettingResult.Locked,
                _ when !ProfileValues.IsOffered(feature, requested) => SettingResult.NotSupported,

                // Without a current value there is no telling whether a write is needed.
                { State: FeatureState.Unknown or FeatureState.Failed } => SettingResult.Failed,
                _ when _wrongMode => SettingResult.Skipped,
                _ => null,
            };
            if (known is { } result)
            {
                _results[id] = result;
                return false;
            }

            var outcome = await session.SetAsync(id, requested).ConfigureAwait(false);
            _results[id] = outcome switch
            {
                SetOutcome.Applied => SettingResult.Applied,
                SetOutcome.DryRun => SettingResult.DryRun,
                SetOutcome.Locked => SettingResult.Locked,
                SetOutcome.Unverified => SettingResult.Unverified,
                SetOutcome.NotSupported or SetOutcome.Refused => SettingResult.NotSupported,
                _ => SettingResult.Failed,
            };

            bool wrote = outcome is SetOutcome.Applied or SetOutcome.Sent or SetOutcome.Failed;
            _wrote |= wrote;
            return wrote;
        }

        /// <summary>A later write can undo an earlier one, so success is only claimed after reading it all again.</summary>
        private async Task VerifyAsync(string[] ordered)
        {
            string[] claimed = [.. ordered.Where(id =>
                _results.TryGetValue(id, out var r) && r is SettingResult.Applied or SettingResult.AlreadySet)];
            if (token.IsCancellationRequested || claimed.Length == 0)
            {
                return;
            }

            await ReadAsync(claimed).ConfigureAwait(false);
            foreach (string id in claimed)
            {
                var feature = session.GetFeature(id)!;
                if (feature.State == FeatureState.Locked)
                {
                    _results[id] = SettingResult.Locked;
                }
                else if (feature.State != FeatureState.Confirmed || !ProfileValues.Matches(feature, settings[id]))
                {
                    _results[id] = SettingResult.Failed;
                }
            }
        }
    }
}
