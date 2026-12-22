namespace DisplayCenter.Core.Hotkeys;

/// <summary>Answers what the keyboard layouts in use would type. An interface so that rules can be tested.</summary>
public interface IKeyboardLayouts
{
    /// <summary>
    /// Whether AltGr (with Shift if <paramref name="shift"/>) plus this key types a character or a dead key.
    /// </summary>
    bool ProducesAltGrCharacter(int virtualKey, bool shift);
}

public enum HotkeyProblem
{
    None,

    /// <summary>No key, or a modifier in the place of the key.</summary>
    InvalidKey,

    NoModifier,

    /// <summary>Shift alone would take a key that types or edits text.</summary>
    ShiftOnly,

    /// <summary>Windows keeps the combination for itself.</summary>
    Reserved,

    /// <summary>Ctrl+Alt is AltGr on Windows, and a keyboard layout types a character with it.</summary>
    TypesCharacter,

    /// <summary>Another action has the same combination.</summary>
    Conflict,
}

/// <summary>Which combinations may become global hotkeys.</summary>
public static class HotkeyRules
{
    private const int Tab = 0x09;
    private const int Escape = 0x1B;
    private const int Space = 0x20;
    private const int PrintScreen = 0x2C;
    private const int Delete = 0x2E;
    private const int F1 = 0x70;
    private const int F4 = 0x73;
    private const int F10 = 0x79;
    private const int F12 = 0x7B;
    private const int F24 = 0x87;

    public static HotkeyProblem Validate(HotkeyGesture gesture, IKeyboardLayouts layouts)
    {
        ArgumentNullException.ThrowIfNull(layouts);
        var (modifiers, key) = (gesture.Modifiers, gesture.VirtualKey);

        // 0x10-0x12 and 0xA0-0xA5 are Shift, Ctrl and Alt; 0x5B and 0x5C the Windows keys.
        if (key is <= 0x07 or >= 0xFF or (>= 0x10 and <= 0x12) or 0x5B or 0x5C or (>= 0xA0 and <= 0xA5))
        {
            return HotkeyProblem.InvalidKey;
        }

        if (modifiers == HotkeyModifiers.None)
        {
            return HotkeyProblem.NoModifier;
        }

        if (IsReserved(modifiers, key))
        {
            return HotkeyProblem.Reserved;
        }

        if (modifiers == HotkeyModifiers.Shift && (key is < F1 or > F24 || key == F10))
        {
            return HotkeyProblem.ShiftOnly;
        }

        bool altGr = modifiers.HasFlag(HotkeyModifiers.Control) && modifiers.HasFlag(HotkeyModifiers.Alt);
        return altGr && layouts.ProducesAltGrCharacter(key, modifiers.HasFlag(HotkeyModifiers.Shift))
            ? HotkeyProblem.TypesCharacter
            : HotkeyProblem.None;
    }

    private static bool IsReserved(HotkeyModifiers modifiers, int key)
    {
        // Windows reserves combinations with its own key for the shell; F12 is reserved for debuggers.
        if (modifiers.HasFlag(HotkeyModifiers.Windows) || key == F12)
        {
            return true;
        }

        bool control = modifiers.HasFlag(HotkeyModifiers.Control);
        bool alt = modifiers.HasFlag(HotkeyModifiers.Alt);
        return key switch
        {
            Delete => control && alt,                   // secure attention sequence
            Tab => alt,                                 // window switching
            Escape => control || alt,                   // Start menu, task manager, window cycling
            F4 => alt && !control,                      // close window
            Space => alt && !control,                   // window menu
            PrintScreen => alt,                         // screenshot of a window
            _ => false,
        };
    }
}
