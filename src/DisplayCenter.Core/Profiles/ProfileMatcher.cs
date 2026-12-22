using DisplayCenter.Core.Sessions;

namespace DisplayCenter.Core.Profiles;

/// <summary>What one monitor is set to, as <see cref="MonitorSession.Features"/> reports it.</summary>
public sealed record MonitorSnapshot(MonitorId Id, IReadOnlyList<FeatureValue> Features);

/// <summary>Questions about profiles that need no monitor access.</summary>
public static class ProfileMatcher
{
    /// <summary>
    /// Whether the connected monitors are set as the profile says. Monitors that are absent and settings a
    /// monitor cannot have are ignored; a setting that is locked, unread or still pending does not match.
    /// A profile with nothing to compare is not active.
    /// </summary>
    public static bool IsActive(Profile profile, IReadOnlyList<MonitorSnapshot> monitors) =>
        MatchingSettings(profile, monitors) > 0;

    /// <summary>
    /// The active profile: among those that match, the one with the most matching settings, else the first.
    /// </summary>
    public static Profile? FindActive(IReadOnlyList<Profile> profiles, IReadOnlyList<MonitorSnapshot> monitors)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        Profile? best = null;
        int bestCount = 0;
        foreach (var profile in profiles)
        {
            int count = MatchingSettings(profile, monitors);
            if (count > bestCount)
            {
                (best, bestCount) = (profile, count);
            }
        }

        return best;
    }

    /// <summary>
    /// The active profile and every other one that sets the connected monitors in exactly the same way, in list
    /// order. Empty if none is active.
    /// </summary>
    public static IReadOnlyList<Profile> FindAllActive(
        IReadOnlyList<Profile> profiles, IReadOnlyList<MonitorSnapshot> monitors)
    {
        if (FindActive(profiles, monitors) is not { } active)
        {
            return [];
        }

        MonitorId[] connected = [.. monitors.Select(m => m.Id)];
        var wanted = active.Assign(connected).Connected;
        return [.. profiles.Where(p => SameSettings(p.Assign(connected).Connected, wanted))];
    }

    private static bool SameSettings(
        IReadOnlyDictionary<MonitorId, IReadOnlyDictionary<string, uint>> first,
        IReadOnlyDictionary<MonitorId, IReadOnlyDictionary<string, uint>> second) =>
        first.Count == second.Count
        && first.All(monitor => second.TryGetValue(monitor.Key, out var other)
            && monitor.Value.Count == other.Count
            && monitor.Value.All(s => other.TryGetValue(s.Key, out uint value) && value == s.Value));

    /// <summary>
    /// The profile after <paramref name="currentId"/> in list order, wrapping around; the first one if the
    /// current one is unknown. Null if there are no profiles.
    /// </summary>
    public static Profile? Next(IReadOnlyList<Profile> profiles, string? currentId)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        if (profiles.Count == 0)
        {
            return null;
        }

        for (int i = 0; i < profiles.Count; i++)
        {
            if (profiles[i].Id == currentId)
            {
                return profiles[(i + 1) % profiles.Count];
            }
        }

        return profiles[0];
    }

    /// <summary>Number of settings compared, or 0 if any of them differs.</summary>
    private static int MatchingSettings(Profile profile, IReadOnlyList<MonitorSnapshot> monitors)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(monitors);
        var assignment = profile.Assign([.. monitors.Select(m => m.Id)]);
        int compared = 0;
        foreach (var monitor in monitors)
        {
            if (!assignment.Connected.TryGetValue(monitor.Id, out var settings))
            {
                continue;
            }

            foreach (var (id, requested) in settings)
            {
                var feature = monitor.Features.FirstOrDefault(f => f.Id == id);
                if (feature is null || !Profile.CanContain(id))
                {
                    continue;
                }

                if (feature.State == FeatureState.Confirmed && ProfileValues.Matches(feature, requested))
                {
                    compared++;
                }
                else if (ProfileValues.IsOffered(feature, requested))
                {
                    return 0;
                }
            }
        }

        return compared;
    }
}
