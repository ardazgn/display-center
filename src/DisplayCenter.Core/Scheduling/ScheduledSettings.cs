using DisplayCenter.Core.Features;
using DisplayCenter.Core.Profiles;
using DisplayCenter.Core.Sessions;

namespace DisplayCenter.Core.Scheduling;

/// <summary>Turns an entry into a profile that exists only to be applied, so that the same rules hold.</summary>
public static class ScheduledSettings
{
    /// <summary>The connected monitors an entry is for.</summary>
    public static IReadOnlyList<ProfileTarget> Targets(ScheduleEntry entry, IReadOnlyList<ProfileTarget> connected)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(connected);
        if (entry.Monitors.Count == 0)
        {
            return connected;
        }

        // The same matching as for profiles, which finds a monitor again after it moved to another port.
        var chosen = new Profile
        {
            Id = entry.Id,
            Name = entry.Id,
            Monitors = [.. entry.Monitors.Select(m => new MonitorProfile(
                m.Id, m.Name, new Dictionary<string, uint> { [FeatureCatalog.Ids.Brightness] = 0 }))],
        };
        var matched = chosen.Assign([.. connected.Select(t => t.Session.Id)]).Connected;
        return [.. connected.Where(t => matched.ContainsKey(t.Session.Id))];
    }

    /// <summary>
    /// What to apply to the targets. Monitors without the setting, or whose setting may not be written, are
    /// left out of it rather than reported as failures. Empty if the entry's profile is gone.
    /// </summary>
    public static Profile Build(ScheduleEntry entry, IReadOnlyList<ProfileTarget> targets, Profile? stored)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(targets);
        var monitors = new List<MonitorProfile>();
        var assigned = entry.ProfileId is not null
            ? stored?.Assign([.. targets.Select(t => t.Session.Id)]).Connected
            : null;
        foreach (var target in targets)
        {
            var id = target.Session.Id;
            var settings = entry.ProfileId is null
                ? Values(entry, target.Session)
                : assigned?.GetValueOrDefault(id);
            if (settings is { Count: > 0 })
            {
                monitors.Add(new MonitorProfile(id, target.Name, settings));
            }
        }

        return new Profile { Id = "schedule:" + entry.Id, Name = entry.Name, Monitors = monitors };
    }

    private static Dictionary<string, uint> Values(ScheduleEntry entry, MonitorSession session)
    {
        var values = new Dictionary<string, uint>();
        if (entry.Brightness is { } percent
            && session.GetFeature(FeatureCatalog.Ids.Brightness) is { Maximum: > 0 and var maximum })
        {
            values[FeatureCatalog.Ids.Brightness] =
                (uint)Math.Round(percent * (double)maximum / 100, MidpointRounding.AwayFromZero);
        }

        if (entry.BlueLight is { } level
            && session.GetFeature(FeatureCatalog.Ids.BlueLight) is { } filter
            && (filter.IsVerified || session.AllowsUnverified))
        {
            values[FeatureCatalog.Ids.BlueLight] = filter.Coerce((uint)level);
        }

        return values;
    }
}
