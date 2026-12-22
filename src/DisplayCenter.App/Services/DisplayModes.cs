using System.Runtime.InteropServices;

namespace DisplayCenter.App.Services;

/// <summary>Reads the current display mode of a screen. Changes nothing.</summary>
internal static partial class DisplayModes
{
    private const int CurrentSettings = -1;

    public static unsafe Resolution? Current(string gdiName)
    {
        if (string.IsNullOrEmpty(gdiName))
        {
            return null;
        }

        var mode = default(DevMode);
        mode.Size = (ushort)sizeof(DevMode);
        return EnumDisplaySettings(gdiName, CurrentSettings, &mode)
            ? new Resolution((int)mode.PelsWidth, (int)mode.PelsHeight)
            : null;
    }

    [LibraryImport("user32.dll", EntryPoint = "EnumDisplaySettingsW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool EnumDisplaySettings(string deviceName, int modeNumber, DevMode* mode);

    /// <summary>DEVMODEW; only the size and the resolution are used.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 220)]
    private struct DevMode
    {
        [FieldOffset(68)]
        public ushort Size;

        [FieldOffset(172)]
        public uint PelsWidth;

        [FieldOffset(176)]
        public uint PelsHeight;
    }
}
