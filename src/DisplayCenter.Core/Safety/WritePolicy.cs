using DisplayCenter.Core.Features;

namespace DisplayCenter.Core.Safety;

public enum WriteDecision
{
    Forbidden,
    NeedsConfirmation,
    Allowed,
}

/// <summary>
/// Decides whether a VCP write may be sent. Default deny: a code is writable only if it is listed here.
/// Factory and color resets, power mode, OSD language, OSD key presses, mode reset, overlay movement and the
/// ASUS toggle registers are deliberately absent. There is no way to extend the list at run time.
/// </summary>
public static class WritePolicy
{
    private readonly record struct Rule(
        ushort Minimum, ushort Maximum, bool VendorSpecific = false, bool NeedsConfirmation = false);

    private static readonly Dictionary<byte, Rule> Rules = new()
    {
        [Vcp.Brightness] = new(0, 0xFFFF),
        [Vcp.Contrast] = new(0, 0xFFFF),
        [Vcp.ColorPreset] = new(1, 0xFF),
        [Vcp.RedGain] = new(0, 0xFFFF),
        [Vcp.GreenGain] = new(0, 0xFFFF),
        [Vcp.BlueGain] = new(0, 0xFFFF),
        [Vcp.InputSource] = new(1, 0xFF, NeedsConfirmation: true),
        [Vcp.AudioVolume] = new(0, 0xFFFF),
        [Vcp.Gamma] = new(0, 0xFFFF),
        [Vcp.Sharpness] = new(0, 0xFFFF),
        [Vcp.Saturation] = new(0, 0xFFFF),
        [Vcp.AudioMute] = new(1, 2),
        [Vcp.DisplayMode] = new(0, 0xFFFF),
        [Vcp.AsusOverdrive] = new(0, 0xFF, VendorSpecific: true),
        [Vcp.AsusCrosshair] = new(0, 0xFF, VendorSpecific: true),
        [Vcp.AsusTimer] = new(0, 0xFF, VendorSpecific: true),
        [Vcp.AsusShadowBoost] = new(0, 0xFF, VendorSpecific: true),
        [Vcp.AsusBlueLight] = new(0, 0xFF, VendorSpecific: true),
        [Vcp.AsusFpsCounter] = new(0, 0xFF, VendorSpecific: true),
        [Vcp.AsusElmb] = new(0, 1, VendorSpecific: true),
    };

    /// <param name="code">VCP code to write.</param>
    /// <param name="value">Value to write.</param>
    /// <param name="asusMonitor">
    /// Manufacturer-specific codes mean different things on different brands, so they are forbidden unless
    /// the target is an ASUS monitor.
    /// </param>
    public static WriteDecision Evaluate(byte code, uint value, bool asusMonitor = false)
    {
        if (!Rules.TryGetValue(code, out var rule)
            || value < rule.Minimum
            || value > rule.Maximum
            || (rule.VendorSpecific && !asusMonitor))
        {
            return WriteDecision.Forbidden;
        }

        return rule.NeedsConfirmation ? WriteDecision.NeedsConfirmation : WriteDecision.Allowed;
    }
}
