using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using DisplayCenter.Core.Sessions;

namespace DisplayCenter.Core.Hotkeys;

public enum HotkeyActionKind
{
    ToggleQuickPanel,
    BrightnessUp,
    BrightnessDown,
    NextProfile,
    ApplyProfile,
    SwitchInput,
    ToggleCrosshair,
    StartPauseTimer,
    ResetTimer,
    ToggleTimer,
    ToggleFpsCounter,
}

/// <summary>What a hotkey does. Create instances through the static members.</summary>
public sealed record HotkeyAction
{
    private HotkeyAction(HotkeyActionKind kind) => Kind = kind;

    public HotkeyActionKind Kind { get; }

    /// <summary>For <see cref="HotkeyActionKind.ApplyProfile"/>.</summary>
    public string? ProfileId { get; private init; }

    /// <summary>For <see cref="HotkeyActionKind.SwitchInput"/>.</summary>
    public MonitorId? Monitor { get; private init; }

    /// <summary>For <see cref="HotkeyActionKind.SwitchInput"/>: the input source value.</summary>
    public uint Input { get; private init; }

    public static HotkeyAction ToggleQuickPanel { get; } = new(HotkeyActionKind.ToggleQuickPanel);

    public static HotkeyAction BrightnessUp { get; } = new(HotkeyActionKind.BrightnessUp);

    public static HotkeyAction BrightnessDown { get; } = new(HotkeyActionKind.BrightnessDown);

    public static HotkeyAction NextProfile { get; } = new(HotkeyActionKind.NextProfile);

    public static HotkeyAction ToggleCrosshair { get; } = new(HotkeyActionKind.ToggleCrosshair);

    public static HotkeyAction StartPauseTimer { get; } = new(HotkeyActionKind.StartPauseTimer);

    public static HotkeyAction ResetTimer { get; } = new(HotkeyActionKind.ResetTimer);

    /// <summary>Shows or hides the timer.</summary>
    public static HotkeyAction ToggleTimer { get; } = new(HotkeyActionKind.ToggleTimer);

    /// <summary>Shows or hides the frame rate counter.</summary>
    public static HotkeyAction ToggleFpsCounter { get; } = new(HotkeyActionKind.ToggleFpsCounter);

    public static HotkeyAction ApplyProfile(string profileId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(profileId);
        return new(HotkeyActionKind.ApplyProfile) { ProfileId = profileId };
    }

    public static HotkeyAction SwitchInput(MonitorId monitor, uint input)
    {
        ArgumentNullException.ThrowIfNull(monitor);
        return new(HotkeyActionKind.SwitchInput) { Monitor = monitor, Input = input };
    }

    /// <summary>The stored form, for example "apply-profile:abc" or "switch-input:17:AUS27EA:serial".</summary>
    public override string ToString() => Kind switch
    {
        HotkeyActionKind.ToggleQuickPanel => "toggle-panel",
        HotkeyActionKind.BrightnessUp => "brightness-up",
        HotkeyActionKind.BrightnessDown => "brightness-down",
        HotkeyActionKind.NextProfile => "next-profile",
        HotkeyActionKind.ToggleCrosshair => "toggle-crosshair",
        HotkeyActionKind.StartPauseTimer => "timer-start-pause",
        HotkeyActionKind.ResetTimer => "timer-reset",
        HotkeyActionKind.ToggleTimer => "toggle-timer",
        HotkeyActionKind.ToggleFpsCounter => "toggle-fps",
        HotkeyActionKind.ApplyProfile => $"apply-profile:{ProfileId}",
        _ => string.Create(
            CultureInfo.InvariantCulture, $"switch-input:{Input}:{Monitor!.Model}:{Monitor.Instance}"),
    };

    public static bool TryParse(string? text, [NotNullWhen(true)] out HotkeyAction? action)
    {
        // The monitor instance comes last because it may contain colons.
        string[] parts = text?.Split(':', 4) ?? [""];
        action = parts switch
        {
            ["toggle-panel"] => ToggleQuickPanel,
            ["brightness-up"] => BrightnessUp,
            ["brightness-down"] => BrightnessDown,
            ["next-profile"] => NextProfile,
            ["toggle-crosshair"] => ToggleCrosshair,
            ["timer-start-pause"] => StartPauseTimer,
            ["timer-reset"] => ResetTimer,
            ["toggle-timer"] => ToggleTimer,
            ["toggle-fps"] => ToggleFpsCounter,
            ["apply-profile", _, ..] when text!["apply-profile:".Length..] is { Length: > 0 } id => ApplyProfile(id),
            ["switch-input", var value, { Length: > 0 } model, { Length: > 0 } instance]
                when uint.TryParse(value, CultureInfo.InvariantCulture, out uint input)
                => SwitchInput(new MonitorId(model, instance), input),
            _ => null,
        };
        return action is not null;
    }
}
