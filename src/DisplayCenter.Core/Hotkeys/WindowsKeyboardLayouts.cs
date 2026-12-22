using System.Runtime.InteropServices;

namespace DisplayCenter.Core.Hotkeys;

/// <summary>
/// Asks every installed keyboard layout, not only the current one, because the user can switch at any time.
/// Read only: no layout is loaded or activated and pending dead keys are left alone.
/// </summary>
public sealed partial class WindowsKeyboardLayouts : IKeyboardLayouts
{
    private const int VirtualKeyShift = 0x10;
    private const int VirtualKeyControl = 0x11;
    private const int VirtualKeyMenu = 0x12;
    private const int VirtualKeyLeftShift = 0xA0;
    private const int VirtualKeyLeftControl = 0xA2;
    private const int VirtualKeyRightMenu = 0xA5;
    private const byte Pressed = 0x80;

    /// <summary>ToUnicodeEx flag (Windows 10 1607 and later): do not change the kernel keyboard state.</summary>
    private const uint DoNotChangeState = 0x4;

    private readonly Func<nint[]> _layouts;

    public WindowsKeyboardLayouts()
        : this(Installed)
    {
    }

    internal WindowsKeyboardLayouts(Func<nint[]> layouts) => _layouts = layouts;

    /// <summary>Changes when the user adds or removes a keyboard layout.</summary>
    public static string Signature() => string.Join(',', Installed().Order());

    /// <summary>Handles of the layouts loaded for this user.</summary>
    internal static nint[] Installed()
    {
        int count = GetKeyboardLayoutList(0, null);
        var layouts = new nint[Math.Max(count, 0)];
        int filled = layouts.Length == 0 ? 0 : GetKeyboardLayoutList(layouts.Length, layouts);
        return layouts[..Math.Clamp(filled, 0, layouts.Length)];
    }

    public bool ProducesAltGrCharacter(int virtualKey, bool shift)
    {
        var state = new byte[256];
        state[VirtualKeyControl] = state[VirtualKeyLeftControl] = Pressed;
        state[VirtualKeyMenu] = state[VirtualKeyRightMenu] = Pressed;
        if (shift)
        {
            state[VirtualKeyShift] = state[VirtualKeyLeftShift] = Pressed;
        }

        var buffer = new char[8];
        foreach (nint layout in _layouts())
        {
            uint scanCode = MapVirtualKeyEx((uint)virtualKey, 0, layout);
            int length = ToUnicodeEx(
                (uint)virtualKey, scanCode, state, buffer, buffer.Length, DoNotChangeState, layout);

            // Negative is a dead key. Control characters are what Ctrl itself produces, not typed text.
            if (length < 0 || buffer.Take(length).Any(c => !char.IsControl(c)))
            {
                return true;
            }
        }

        return false;
    }

    [LibraryImport("user32.dll")]
    private static partial int GetKeyboardLayoutList(int count, [Out] nint[]? layouts);

    [LibraryImport("user32.dll", EntryPoint = "MapVirtualKeyExW")]
    private static partial uint MapVirtualKeyEx(uint code, uint mapType, nint layout);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int ToUnicodeEx(
        uint virtualKey,
        uint scanCode,
        [In] byte[] keyState,
        [Out] char[] buffer,
        int bufferLength,
        uint flags,
        nint layout);
}
