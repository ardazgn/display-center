using Ids = DisplayCenter.Core.Features.FeatureCatalog.Ids;

namespace DisplayCenter.Core.Features;

/// <summary>
/// Things observed on one EDID model that its capabilities string does not say. Add an entry only with evidence
/// from that model, recorded in docs/hardware; nothing here is carried over to other models.
/// </summary>
public static class ModelFacts
{
    /// <summary>
    /// Codes the model answers although it does not list them. Discovery still asks for each with a read and
    /// offers the setting only if the monitor answers.
    /// </summary>
    public static IReadOnlyList<byte> UnlistedCodes(string? model) =>
        Is(model, "AUS27EA")
            // ASUS VG27VQM, 2026-12-22: 0xEE went 0, 1, 0 as ELMB was switched on and off in ASUS's own program.
            ? [Vcp.AsusElmb]
            : [];

    /// <summary>The key of the name of one value of a range setting, or null if the number says it all.</summary>
    public static string? ValueName(string? model, string featureId, uint value) =>
        // ASUS VG27VQM, 2026-12-22: 0xE5 read 3 (of 3) with Dynamic Shadow Boost on; 1 and 2 are the fixed levels.
        HasValueNames(model, featureId) && value == 3 ? featureId + ".dynamic" : null;

    public static bool HasValueNames(string? model, string featureId) =>
        Is(model, "AUS27EA") && featureId == Ids.ShadowBoost;

    /// <summary>
    /// The setting that fixes this one while it reads the given value, or null. The monitor still accepts a write
    /// and reports a maximum, so nothing else would tell.
    /// </summary>
    public static (string FeatureId, uint Value)? LockedWhile(string? model, string featureId) =>
        // ASUS VG27VQM, 2026-12-22: sharpness stayed 0 with GameVisual on Racing (5) and changed on another mode.
        Is(model, "AUS27EA") && featureId == Ids.Sharpness ? (Ids.GameVisual, 5u) : null;

    private static bool Is(string? model, string known) => string.Equals(model, known, StringComparison.OrdinalIgnoreCase);
}
