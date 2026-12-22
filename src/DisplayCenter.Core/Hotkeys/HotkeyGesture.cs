using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace DisplayCenter.Core.Hotkeys;

/// <summary>Modifier keys, with the values RegisterHotKey uses (MOD_ALT and so on).</summary>
[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 1,
    Control = 2,
    Shift = 4,
    Windows = 8,
}

/// <summary>A key with modifiers, written like "Ctrl+Alt+PageUp".</summary>
public readonly record struct HotkeyGesture(HotkeyModifiers Modifiers, int VirtualKey)
{
    private static readonly (HotkeyModifiers Modifier, string Name)[] ModifierNames =
    [
        (HotkeyModifiers.Control, "Ctrl"), (HotkeyModifiers.Alt, "Alt"),
        (HotkeyModifiers.Shift, "Shift"), (HotkeyModifiers.Windows, "Win"),
    ];

    private static readonly Dictionary<int, string> KeyNames = BuildKeyNames();

    private static readonly Dictionary<string, int> KeyCodes =
        KeyNames.ToDictionary(k => k.Value, k => k.Key, StringComparer.OrdinalIgnoreCase);

    public override string ToString()
    {
        var modifiers = Modifiers;
        var parts = ModifierNames.Where(m => modifiers.HasFlag(m.Modifier)).Select(m => m.Name);
        string key = KeyNames.TryGetValue(VirtualKey, out var name) ? name : $"0x{VirtualKey:X2}";
        return string.Join('+', parts.Append(key));
    }

    /// <summary>
    /// Reads any order and case of modifiers followed by exactly one key. Says nothing about whether the
    /// combination is a good hotkey; see <see cref="HotkeyRules"/>.
    /// </summary>
    public static bool TryParse([NotNullWhen(true)] string? text, out HotkeyGesture gesture)
    {
        gesture = default;
        string[] parts = text?.Split('+', StringSplitOptions.TrimEntries) ?? [];
        if (parts.Length == 0)
        {
            return false;
        }

        var modifiers = HotkeyModifiers.None;
        foreach (string part in parts.AsSpan(0, parts.Length - 1))
        {
            var modifier = part.ToUpperInvariant() switch
            {
                "CTRL" or "CONTROL" => HotkeyModifiers.Control,
                "ALT" => HotkeyModifiers.Alt,
                "SHIFT" => HotkeyModifiers.Shift,
                "WIN" or "WINDOWS" => HotkeyModifiers.Windows,
                _ => HotkeyModifiers.None,
            };
            if (modifier == HotkeyModifiers.None || modifiers.HasFlag(modifier))
            {
                return false;
            }

            modifiers |= modifier;
        }

        string last = parts[^1];
        if (!KeyCodes.TryGetValue(last, out int key)
            && !(last.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(last.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out key)
                && key is > 0 and < 0xFF))
        {
            return false;
        }

        gesture = new HotkeyGesture(modifiers, key);
        return true;
    }

    private static Dictionary<int, string> BuildKeyNames()
    {
        var names = new Dictionary<int, string>
        {
            [0x08] = "Backspace", [0x09] = "Tab", [0x0D] = "Enter", [0x13] = "Pause", [0x1B] = "Escape",
            [0x20] = "Space", [0x21] = "PageUp", [0x22] = "PageDown", [0x23] = "End", [0x24] = "Home",
            [0x25] = "Left", [0x26] = "Up", [0x27] = "Right", [0x28] = "Down", [0x2C] = "PrintScreen",
            [0x2D] = "Insert", [0x2E] = "Delete",
            [0x6A] = "Multiply", [0x6B] = "Add", [0x6D] = "Subtract", [0x6E] = "Decimal", [0x6F] = "Divide",

            // What these keys print depends on the layout, so they are named by their virtual key.
            [0xBA] = "Oem1", [0xBB] = "OemPlus", [0xBC] = "OemComma", [0xBD] = "OemMinus", [0xBE] = "OemPeriod",
            [0xBF] = "Oem2", [0xC0] = "Oem3", [0xDB] = "Oem4", [0xDC] = "Oem5", [0xDD] = "Oem6", [0xDE] = "Oem7",
            [0xDF] = "Oem8", [0xE2] = "Oem102",
        };
        for (char c = '0'; c <= '9'; c++)
        {
            names[c] = c.ToString();
            names[0x60 + (c - '0')] = $"NumPad{c}";
        }

        for (char c = 'A'; c <= 'Z'; c++)
        {
            names[c] = c.ToString();
        }

        for (int f = 1; f <= 24; f++)
        {
            names[0x70 + f - 1] = $"F{f}";
        }

        return names;
    }
}
