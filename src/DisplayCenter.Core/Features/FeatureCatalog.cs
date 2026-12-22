using DisplayCenter.Core.Capabilities;

namespace DisplayCenter.Core.Features;

/// <summary>A feature a particular monitor offers, with the options that can be picked on it.</summary>
/// <param name="IsVerified">False for a manufacturer-specific feature nobody has checked on this model.</param>
public sealed record SupportedFeature(
    FeatureDefinition Definition, IReadOnlyList<EnumOption> Options, bool IsVerified)
{
    /// <summary>
    /// For a range feature whose capabilities list values: the only values the monitor accepts, ascending.
    /// Empty when any value up to the maximum is fine.
    /// </summary>
    public IReadOnlyList<uint> AllowedValues { get; init; } = [];

    /// <summary>
    /// The monitor does not list the code (<see cref="ModelFacts.UnlistedCodes"/>), so the setting is offered
    /// only once a read of it has been answered.
    /// </summary>
    public bool OnlyIfAnswered { get; init; }
}

public enum FeatureAvailability
{
    Available,
    Locked,
}

/// <summary>Every setting the application knows, declared as data.</summary>
public static class FeatureCatalog
{
    public static class Ids
    {
        public const string Brightness = "brightness";
        public const string Contrast = "contrast";
        public const string Input = "input";
        public const string ColorPreset = "color-preset";
        public const string RedGain = "red-gain";
        public const string GreenGain = "green-gain";
        public const string BlueGain = "blue-gain";
        public const string Volume = "volume";
        public const string Mute = "mute";
        public const string Sharpness = "sharpness";
        public const string Gamma = "gamma";
        public const string Saturation = "saturation";
        public const string GameVisual = "asus.gamevisual";
        public const string BlueLight = "asus.blue-light";
        public const string ShadowBoost = "asus.shadow-boost";
        public const string Elmb = "asus.elmb";
        public const string Overdrive = "asus.overdrive";
        public const string Crosshair = "asus.crosshair";
        public const string Timer = "asus.timer";
        public const string FpsCounter = "asus.fps-counter";
    }

    public static IReadOnlyList<FeatureDefinition> All { get; } =
    [
        Range(Ids.Brightness, Vcp.Brightness),
        Range(Ids.Contrast, Vcp.Contrast),
        new()
        {
            Id = Ids.Input,
            Code = Vcp.InputSource,
            Kind = FeatureKind.Enum,
            VerifyByReadBack = false,
            ValueMask = 0x00FF,
            KnownOptions = Options(
                Ids.Input,
                (0x01, "vga1"), (0x02, "vga2"), (0x03, "dvi1"), (0x04, "dvi2"), (0x0F, "displayport1"),
                (0x10, "displayport2"), (0x11, "hdmi1"), (0x12, "hdmi2"), (0x1A, "usbc1")),
        },
        new()
        {
            Id = Ids.ColorPreset,
            Code = Vcp.ColorPreset,
            Kind = FeatureKind.Enum,
            IsModeLike = true,
            ValueMask = 0x00FF,
            KnownOptions = Options(
                Ids.ColorPreset,
                (0x01, "srgb"), (0x02, "native"), (0x03, "4000k"), (0x04, "5000k"), (0x05, "6500k"),
                (0x06, "7500k"), (0x07, "8200k"), (0x08, "9300k"), (0x09, "10000k"), (0x0A, "11500k"),
                (0x0B, "user1"), (0x0C, "user2"), (0x0D, "user3")),
        },
        Range(Ids.RedGain, Vcp.RedGain),
        Range(Ids.GreenGain, Vcp.GreenGain),
        Range(Ids.BlueGain, Vcp.BlueGain),
        Range(Ids.Saturation, Vcp.Saturation),
        Range(Ids.Volume, Vcp.AudioVolume),
        new()
        {
            Id = Ids.Mute,
            Code = Vcp.AudioMute,
            Kind = FeatureKind.Switch,
            ValueMask = 0x00FF,
            KnownOptions = Options(Ids.Mute, (1, "on"), (2, "off")),
        },
        Range(Ids.Sharpness, Vcp.Sharpness),
        new()
        {
            Id = Ids.Gamma,
            Code = Vcp.Gamma,
            Kind = FeatureKind.Enum,
            KnownOptions = Options(
                Ids.Gamma, (0x5000, "1_8"), (0x6400, "2_0"), (0x7800, "2_2"), (0x8C00, "2_4"), (0xA000, "2_6")),
        },
        new()
        {
            Id = Ids.GameVisual,
            Code = Vcp.DisplayMode,
            Kind = FeatureKind.ByteField,
            IsAsus = true,
            IsModeLike = true,
            ValueMask = 0x00FF,
            KnownOptions = Options(
                Ids.GameVisual,
                (1, "cinema"), (2, "scenery"), (3, "srgb"), (4, "user"), (5, "racing"), (6, "rts-rpg"),
                (7, "fps"), (8, "moba"), (9, "night-vision"), (10, "srgb-calibrated")),
        },
        AsusRange(Ids.BlueLight, Vcp.AsusBlueLight),
        AsusRange(Ids.ShadowBoost, Vcp.AsusShadowBoost),
        new()
        {
            Id = Ids.Elmb,
            Code = Vcp.AsusElmb,
            Kind = FeatureKind.Switch,
            IsAsus = true,
            LockedWhenMaximumZero = true,
            // It may lock or change other settings, so all of them are read again after it is written.
            IsModeLike = true,
            KnownOptions = Options(Ids.Elmb, (0, "off"), (1, "on")),
        },
        AsusRange(Ids.Overdrive, Vcp.AsusOverdrive),
        AsusEnum(
            Ids.Crosshair,
            Vcp.AsusCrosshair,
            (0, "off"),

            // The older style set (VG27VQM lists 0-6). Which number draws which shape is not known.
            (1, "style-1"), (2, "style-2"), (3, "style-3"), (4, "style-4"), (5, "style-5"), (6, "style-6"),
            (7, "blue-dot"), (8, "green-dot"), (9, "blue-mini-duplex"), (10, "green-mini-duplex"),
            (11, "blue-heavy-duplex"), (12, "green-heavy-duplex"), (13, "adaptive-dot"),
            (14, "adaptive-small"), (15, "adaptive-large")),
        AsusEnum(
            Ids.Timer,
            Vcp.AsusTimer,
            (0, "off"), (1, "30min"), (2, "40min"), (3, "50min"), (4, "60min"), (5, "90min")),
        AsusEnum(Ids.FpsCounter, Vcp.AsusFpsCounter, (0, "off"), (1, "number"), (2, "bar")),
    ];

    /// <summary>Settings probed by reading them when the capabilities string cannot be read.</summary>
    public static IReadOnlyList<SupportedFeature> Fallback { get; } =
    [
        new(Get(Ids.Brightness), [], IsVerified: true),
        new(Get(Ids.Contrast), [], IsVerified: true),
        new(Get(Ids.Input), [], IsVerified: true),
    ];

    public static FeatureDefinition Get(string id) =>
        All.FirstOrDefault(f => f.Id == id) ?? throw new ArgumentException($"Unknown feature '{id}'.", nameof(id));

    /// <summary>The advertised features. ASUS features are included only when <paramref name="isAsus"/> is true.</summary>
    /// <param name="capabilities">What the monitor advertises.</param>
    /// <param name="isAsus">Whether the EDID manufacturer is ASUS.</param>
    /// <param name="model">EDID model, used to look up which ASUS features are verified.</param>
    public static IReadOnlyList<SupportedFeature> Discover(
        MonitorCapabilities capabilities, bool isAsus, string? model = null)
    {
        ArgumentNullException.ThrowIfNull(capabilities);
        var result = new List<SupportedFeature>();
        foreach (var definition in All)
        {
            if ((definition.IsAsus && !isAsus) || !capabilities.Codes.TryGetValue(definition.Code, out var listed))
            {
                continue;
            }

            result.Add(Supported(definition, listed, model));
        }

        foreach (byte code in ModelFacts.UnlistedCodes(model))
        {
            if (capabilities.Codes.ContainsKey(code))
            {
                continue;
            }

            result.AddRange(All
                .Where(d => d.Code == code && (isAsus || !d.IsAsus))
                .Select(d => Supported(d, [], model) with { OnlyIfAnswered = true }));
        }

        return result;
    }

    /// <summary>Whether a value just read from the monitor means the setting can be changed now.</summary>
    public static FeatureAvailability Evaluate(FeatureDefinition definition, uint current, uint maximum)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (definition.LockedWhenMaximumZero && maximum == 0)
        {
            return FeatureAvailability.Locked;
        }

        return definition.IsAsus && (current & 0xFF) == Vcp.AsusLockedValue
            ? FeatureAvailability.Locked
            : FeatureAvailability.Available;
    }

    private static SupportedFeature Supported(
        FeatureDefinition definition, IReadOnlyList<ushort> listed, string? model) =>
        new(definition, OptionsFor(definition, listed), VerifiedFeatures.IsVerified(model, definition))
        {
            AllowedValues = AllowedValuesFor(definition, listed),
        };

    private static IReadOnlyList<EnumOption> OptionsFor(FeatureDefinition definition, IReadOnlyList<ushort> listed)
    {
        IEnumerable<ushort> values;
        switch (definition.Kind)
        {
            case FeatureKind.Switch:
                return definition.KnownOptions;
            case FeatureKind.Enum:
                values = listed.Select(v => (ushort)(v & definition.ValueMask));
                break;
            case FeatureKind.ByteField:
                // Values with a high byte belong to the other setting in the register. When there are any,
                // a plain 0 is that setting's first value (0000 0100 0200) and not a mode.
                bool hasHighByteValues = listed.Any(v => v > 0xFF);
                values = listed.Where(v => v <= 0xFF && (v != 0 || !hasHighByteValues));
                break;
            default:
                return [];
        }

        return [.. values.Distinct().Select(v =>
            definition.KnownOptions.FirstOrDefault(o => o.Value == v) ?? new EnumOption(v, $"{definition.Id}.unknown"))];
    }

    private static uint[] AllowedValuesFor(FeatureDefinition definition, IReadOnlyList<ushort> listed)
    {
        if (definition.Kind != FeatureKind.Range)
        {
            return [];
        }

        // One value would leave nothing to choose, and two that are far apart are more likely the ends of the
        // range than the only two settings. Neither is taken as the set of values.
        uint[] values = [.. listed.Select(v => (uint)v).Distinct().Order()];
        return values.Length > 2 || (values.Length == 2 && values[1] - values[0] == 1) ? values : [];
    }

    private static EnumOption[] Options(string featureId, params (int Value, string Name)[] options) =>
        [.. options.Select(o => new EnumOption((ushort)o.Value, $"{featureId}.{o.Name}"))];

    private static FeatureDefinition Range(string id, byte code) =>
        new() { Id = id, Code = code, Kind = FeatureKind.Range, LockedWhenMaximumZero = true };

    private static FeatureDefinition AsusRange(string id, byte code) => Range(id, code) with { IsAsus = true };

    private static FeatureDefinition AsusEnum(string id, byte code, params (int Value, string Name)[] options) =>
        new()
        {
            Id = id,
            Code = code,
            Kind = FeatureKind.Enum,
            IsAsus = true,
            LockedWhenMaximumZero = true,
            ValueMask = 0x00FF,
            KnownOptions = Options(id, options),
        };
}
