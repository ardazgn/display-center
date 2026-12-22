using DisplayCenter.Core.Features;
using DisplayCenter.Core.Sessions;

namespace DisplayCenter.Core.Profiles;

/// <summary>A connected monitor that profiles can read and change.</summary>
/// <param name="Session">The open session.</param>
/// <param name="Name">Display name of the monitor.</param>
public sealed record ProfileTarget(MonitorSession Session, string Name);

internal static class ProfileValues
{
    /// <summary>
    /// Whether the monitor already has what was asked for. The raw value counts as well as the writable one,
    /// so that a value some monitor reports above its own maximum is never "corrected" by a write.
    /// </summary>
    public static bool Matches(FeatureValue feature, uint requested) =>
        feature.Value is { } current && (current == requested || current == feature.Coerce(requested));

    /// <summary>Whether this monitor could ever hold the value.</summary>
    public static bool IsOffered(FeatureValue feature, uint requested) =>
        feature.Definition.Kind == FeatureKind.Range || feature.Options.Any(o => o.Value == requested);
}
