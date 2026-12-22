namespace DisplayCenter.Core.Features;

/// <summary>
/// VCP codes used by the application. This is the only place raw code numbers appear.
/// Codes from 0xE0 up are manufacturer specific; the meanings below are ASUS gaming-line meanings.
/// </summary>
public static class Vcp
{
    // Destructive or disruptive standard codes. Named so the write policy and tests can refer to them.
    public const byte FactoryReset = 0x04;
    public const byte LuminanceContrastReset = 0x05;
    public const byte GeometryReset = 0x06;
    public const byte ColorReset = 0x08;
    public const byte TvReset = 0x0A;
    public const byte OsdLanguage = 0xCC;
    public const byte PowerMode = 0xD6;

    // Standard MCCS settings.
    public const byte Brightness = 0x10;
    public const byte Contrast = 0x12;
    public const byte ColorPreset = 0x14;
    public const byte RedGain = 0x16;
    public const byte GreenGain = 0x18;
    public const byte BlueGain = 0x1A;
    public const byte InputSource = 0x60;
    public const byte AudioVolume = 0x62;
    public const byte Gamma = 0x72;
    public const byte Sharpness = 0x87;
    public const byte AudioMute = 0x8D;
    public const byte FirmwareLevel = 0xC9;

    /// <summary>Display application (standard). ASUS GameVisual: low byte is the mode, high byte another setting.</summary>
    public const byte DisplayMode = 0xDC;

    public const byte MccsVersion = 0xDF;

    // ASUS specific.
    public const byte AsusOverdrive = 0xE0;
    public const byte AsusCrosshair = 0xE3;
    public const byte AsusTimer = 0xE4;
    public const byte AsusShadowBoost = 0xE5;
    public const byte AsusBlueLight = 0xE6;
    public const byte AsusOverlayPosition = 0xE8;
    public const byte AsusFpsCounter = 0xEA;
    public const byte AsusOsdKey = 0xEB;
    public const byte AsusModeReset = 0xEC;
    public const byte AsusElmb = 0xEE;
    public const byte AsusToggles1 = 0xFC;
    public const byte AsusToggles2 = 0xFD;

    /// <summary>Current value an ASUS register reports when the setting is locked in the current mode.</summary>
    public const byte AsusLockedValue = 0xFE;
}
