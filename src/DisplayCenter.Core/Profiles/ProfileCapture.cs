using DisplayCenter.Core.Features;
using DisplayCenter.Core.Sessions;

namespace DisplayCenter.Core.Profiles;

/// <summary>Builds a profile from what the monitors are set to now.</summary>
public static class ProfileCapture
{
    /// <summary>
    /// Reads the chosen features again and records those that could be confirmed. Left out: the input source,
    /// locked or unreadable settings, and unverified features unless the session allows them.
    /// </summary>
    /// <returns>A new profile; monitors that contributed nothing are not in it.</returns>
    public static async Task<Profile> CaptureAsync(
        string name,
        IReadOnlyList<ProfileTarget> targets,
        IReadOnlyCollection<string> featureIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(featureIds);
        string[] chosen = [.. featureIds.Where(Profile.CanContain).Distinct()];

        var monitors = await Task.WhenAll(targets.Select(async target =>
        {
            var session = target.Session;
            await session.RefreshFeaturesAsync(chosen, cancellationToken).ConfigureAwait(false);
            var settings = new Dictionary<string, uint>();
            foreach (string id in chosen)
            {
                if (session.GetFeature(id) is { State: FeatureState.Confirmed, Value: { } value } feature
                    && (feature.IsVerified || session.AllowsUnverified))
                {
                    settings[id] = value;
                }
            }

            return new MonitorProfile(session.Id, target.Name, settings);
        })).ConfigureAwait(false);

        return new Profile
        {
            Id = Profile.NewId(),
            Name = name.Trim(),
            Monitors = [.. monitors.Where(m => m.Settings.Count > 0)],
        };
    }
}
