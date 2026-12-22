using System.Collections.Frozen;
using Ids = DisplayCenter.Core.Features.FeatureCatalog.Ids;

namespace DisplayCenter.Core.Features;

/// <summary>
/// Manufacturer-specific features somebody has checked on real hardware, per EDID model. Standard MCCS
/// features mean the same everywhere and need no entry. Add an id only after the setting was tried on that
/// model in both directions, and record the evidence in docs/hardware.
/// </summary>
public static class VerifiedFeatures
{
    private static readonly FrozenDictionary<string, FrozenSet<string>> ByModel =
        new Dictionary<string, FrozenSet<string>>
        {
            // ASUS VG27VQM. ELMB stays out until this application has switched it both ways.
            ["AUS27EA"] = new[]
            {
                Ids.GameVisual, Ids.BlueLight, Ids.ShadowBoost, Ids.Overdrive, Ids.Crosshair, Ids.Timer,
                Ids.FpsCounter,
            }.ToFrozenSet(),
            ["AUS2420"] = FrozenSet<string>.Empty, // ASUS VG24V
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    public static bool IsVerified(string? model, FeatureDefinition definition) =>
        IsVerified(ByModel, model, definition);

    internal static bool IsVerified(
        IReadOnlyDictionary<string, FrozenSet<string>> table, string? model, FeatureDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return !definition.IsAsus
            || (model is not null && table.TryGetValue(model, out var verified) && verified.Contains(definition.Id));
    }
}
