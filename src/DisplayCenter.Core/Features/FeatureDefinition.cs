namespace DisplayCenter.Core.Features;

public enum FeatureKind
{
    /// <summary>A continuous value from 0 to the maximum the monitor reports.</summary>
    Range,

    /// <summary>One of a list of values advertised by the monitor.</summary>
    Enum,

    /// <summary>A two-state setting.</summary>
    Switch,

    /// <summary>A selection held in the low byte of a register whose high byte must be preserved.</summary>
    ByteField,
}

/// <summary>A selectable value. <paramref name="Key"/> is a neutral localization key.</summary>
public sealed record EnumOption(ushort Value, string Key);

/// <summary>Static description of a monitor setting. All instances live in <see cref="FeatureCatalog"/>.</summary>
public sealed record FeatureDefinition
{
    public required string Id { get; init; }

    public required byte Code { get; init; }

    public required FeatureKind Kind { get; init; }

    /// <summary>Offered only on monitors whose EDID manufacturer is ASUS.</summary>
    public bool IsAsus { get; init; }

    /// <summary>A reported maximum of 0 means the setting is unavailable. Never set for standard enums or switches.</summary>
    public bool LockedWhenMaximumZero { get; init; }

    /// <summary>Changing it switches the monitor's picture mode: verify patiently, then re-read the other settings.</summary>
    public bool IsModeLike { get; init; }

    /// <summary>False when a read after writing proves nothing (input source).</summary>
    public bool VerifyByReadBack { get; init; } = true;

    /// <summary>Bits of the current value that carry this setting. The rest is ignored when reading.</summary>
    public ushort ValueMask { get; init; } = 0xFFFF;

    /// <summary>Names for the values the application knows about. Switches list exactly their two states.</summary>
    public IReadOnlyList<EnumOption> KnownOptions { get; init; } = [];
}
