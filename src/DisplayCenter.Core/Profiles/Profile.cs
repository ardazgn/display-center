using DisplayCenter.Core.Features;
using DisplayCenter.Core.Sessions;

namespace DisplayCenter.Core.Profiles;

/// <summary>The settings a profile holds for one monitor.</summary>
/// <param name="Id">Which monitor. See <see cref="Profile.Assign"/> for how it is found again.</param>
/// <param name="Name">Display name when the settings were saved, to show a monitor that is not connected.</param>
/// <param name="Settings">Feature id to value; only what the user chose to include.</param>
public sealed record MonitorProfile(MonitorId Id, string Name, IReadOnlyDictionary<string, uint> Settings);

/// <summary>Which settings of a profile go to which connected monitor.</summary>
/// <param name="Connected">Connected monitors that have something to apply.</param>
/// <param name="Absent">Stored monitors that are not connected.</param>
public sealed record ProfileAssignment(
    IReadOnlyDictionary<MonitorId, IReadOnlyDictionary<string, uint>> Connected,
    IReadOnlyList<MonitorProfile> Absent);

/// <summary>A named set of settings.</summary>
public sealed record Profile
{
    private const string DevicePathPrefix = @"\\?\";

    /// <summary>Stable across renames; hotkeys refer to it.</summary>
    public required string Id { get; init; }

    public required string Name { get; init; }

    public IReadOnlyList<MonitorProfile> Monitors { get; init; } = [];

    /// <summary>Applied to connected monitors that have no settings of their own.</summary>
    public IReadOnlyDictionary<string, uint> AllMonitors { get; init; } = new Dictionary<string, uint>();

    public static string NewId() => Guid.NewGuid().ToString("N");

    /// <summary>
    /// The input source needs an explicit confirmation every time, so no profile may carry it.
    /// </summary>
    public static bool CanContain(string featureId) => featureId != FeatureCatalog.Ids.Input;

    /// <summary>
    /// Matches stored settings to connected monitors. An exact identity wins. A monitor without a usable
    /// serial number is identified by its device path, which changes with the port: such a stored or connected
    /// identity also matches if exactly one unclaimed monitor of that model is on each side.
    /// </summary>
    public ProfileAssignment Assign(IReadOnlyCollection<MonitorId> connected)
    {
        ArgumentNullException.ThrowIfNull(connected);
        var matches = new Dictionary<MonitorId, MonitorProfile>();
        var unmatched = new List<MonitorProfile>();
        foreach (var stored in Monitors)
        {
            if (connected.Contains(stored.Id))
            {
                matches.TryAdd(stored.Id, stored);
            }
            else
            {
                unmatched.Add(stored);
            }
        }

        var free = connected.Where(id => !matches.ContainsKey(id)).ToList();
        var absent = new List<MonitorProfile>();
        foreach (var stored in unmatched)
        {
            var candidates = free.Where(id => id.Model == stored.Id.Model).ToList();
            bool only = candidates.Count == 1
                && unmatched.Count(m => m.Id.Model == stored.Id.Model) == 1
                && (IsDevicePath(stored.Id) || IsDevicePath(candidates[0]));
            if (only)
            {
                matches[candidates[0]] = stored;
            }
            else
            {
                absent.Add(stored);
            }
        }

        var result = new Dictionary<MonitorId, IReadOnlyDictionary<string, uint>>();
        foreach (var id in connected)
        {
            var settings = matches.TryGetValue(id, out var own) ? own.Settings : AllMonitors;
            if (settings.Count > 0)
            {
                result[id] = settings;
            }
        }

        return new ProfileAssignment(result, absent);
    }

    private static bool IsDevicePath(MonitorId id) =>
        id.Instance.StartsWith(DevicePathPrefix, StringComparison.Ordinal);
}
