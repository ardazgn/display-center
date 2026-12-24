using DisplayCenter.Core.Hotkeys;
using DisplayCenter.Core.Overlay;

namespace DisplayCenter.Core.Settings;

public enum LanguageChoice
{
    Auto,
    En,
    Tr,
}

public enum ThemeChoice
{
    Auto,
    Light,
    Dark,
}

/// <summary>Everything the user can configure. Instances read from disk are always within range.</summary>
public sealed record AppSettings
{
    public const int DefaultBrightnessStep = 10;
    public const int MinimumBrightnessStep = 1;
    public const int MaximumBrightnessStep = 25;

    public LanguageChoice Language { get; init; } = LanguageChoice.Auto;

    public ThemeChoice Theme { get; init; } = ThemeChoice.Auto;

    /// <summary>One slider moves the brightness of all monitors.</summary>
    public bool LinkedBrightness { get; init; }

    /// <summary>Percentage points added to the linked brightness, per monitor key.</summary>
    public IReadOnlyDictionary<string, int> BrightnessOffsets { get; init; } = new Dictionary<string, int>();

    public int BrightnessStep { get; init; } = DefaultBrightnessStep;

    /// <summary>Offer manufacturer features nobody has verified on the model.</summary>
    public bool ShowExperimental { get; init; }

    /// <summary>A small confirmation on screen after a hotkey.</summary>
    public bool ShowHud { get; init; } = true;

    /// <summary>The user's hotkey assignments; empty means the defaults. See <see cref="HotkeyMap"/>.</summary>
    public IReadOnlyList<HotkeyEntry> Hotkeys { get; init; } = [];

    public CrosshairSettings Crosshair { get; init; } = new();

    public TimerSettings Timer { get; init; } = new();

    public FpsCounterSettings FpsCounter { get; init; } = new();

    /// <summary>Id of the profile applied each time the app starts; null for none.</summary>
    public string? StartupProfile { get; init; }

    /// <summary>Id of the profile applied last; null for none.</summary>
    public string? SelectedProfile { get; init; }

    /// <summary>The same settings with every value forced into its valid range.</summary>
    public AppSettings Normalized() => this with
    {
        Language = Enum.IsDefined(Language) ? Language : LanguageChoice.Auto,
        Theme = Enum.IsDefined(Theme) ? Theme : ThemeChoice.Auto,
        BrightnessStep = Math.Clamp(BrightnessStep, MinimumBrightnessStep, MaximumBrightnessStep),
        BrightnessOffsets = (BrightnessOffsets ?? new Dictionary<string, int>())
            .ToDictionary(p => p.Key, p => Math.Clamp(p.Value, -100, 100)),
        Hotkeys = [.. (Hotkeys ?? []).Where(h => h is { Action: not null })],
        Crosshair = (Crosshair ?? new CrosshairSettings()).Normalized(),
        Timer = (Timer ?? new TimerSettings()).Normalized(),
        FpsCounter = (FpsCounter ?? new FpsCounterSettings()).Normalized(),
        StartupProfile = string.IsNullOrWhiteSpace(StartupProfile) ? null : StartupProfile,
        SelectedProfile = string.IsNullOrWhiteSpace(SelectedProfile) ? null : SelectedProfile,
    };
}
