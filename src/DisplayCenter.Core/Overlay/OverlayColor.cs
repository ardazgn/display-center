using System.Globalization;

namespace DisplayCenter.Core.Overlay;

/// <summary>An opaque colour, stored in settings as "#RRGGBB". Opacity is a setting of its own.</summary>
public readonly record struct OverlayColor(byte R, byte G, byte B)
{
    public static OverlayColor Green { get; } = new(0x00, 0xFF, 0x00);

    public static OverlayColor Red { get; } = new(0xFF, 0x30, 0x30);

    public static OverlayColor Cyan { get; } = new(0x00, 0xFF, 0xFF);

    public static OverlayColor Yellow { get; } = new(0xFF, 0xFF, 0x00);

    public static OverlayColor White { get; } = new(0xFF, 0xFF, 0xFF);

    public static OverlayColor Magenta { get; } = new(0xFF, 0x00, 0xFF);

    /// <summary>The yellowish green that frame counters in games often use.</summary>
    public static OverlayColor CounterGreen { get; } = new(0xA4, 0xD0, 0x07);

    /// <summary>The colours offered as buttons, with the key of their name.</summary>
    public static IReadOnlyList<(string Key, OverlayColor Color)> Presets { get; } =
    [
        ("green", Green), ("red", Red), ("cyan", Cyan), ("yellow", Yellow), ("white", White), ("magenta", Magenta),
    ];

    /// <summary>The presets of the frame counter: its own green first.</summary>
    public static IReadOnlyList<(string Key, OverlayColor Color)> CounterPresets { get; } =
        [("counterGreen", CounterGreen), .. Presets];

    /// <summary>Accepts "#RRGGBB" or "#RGB", with or without the "#".</summary>
    public static bool TryParse(string? text, out OverlayColor color)
    {
        color = default;
        string hex = text?.Trim() ?? "";
        if (hex.StartsWith('#'))
        {
            hex = hex[1..];
        }

        if (hex.Length == 3)
        {
            hex = string.Concat(hex[0], hex[0], hex[1], hex[1], hex[2], hex[2]);
        }

        if (hex.Length != 6 || !hex.All(char.IsAsciiHexDigit))
        {
            return false;
        }

        uint value = uint.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        color = new((byte)(value >> 16), (byte)(value >> 8), (byte)value);
        return true;
    }

    /// <summary>The stored form of <paramref name="text"/>, or of <paramref name="fallback"/> if it is not a colour.</summary>
    public static string Normalize(string? text, OverlayColor fallback) =>
        (TryParse(text, out var color) ? color : fallback).ToString();

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"#{R:X2}{G:X2}{B:X2}");
}
