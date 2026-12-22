using System.Runtime.InteropServices;

namespace DisplayCenter.Core.Native;

[StructLayout(LayoutKind.Sequential)]
internal struct Rect
{
    public int Left;
    public int Top;
    public int Right;
    public int Bottom;
}

/// <summary>MONITORINFOEXW.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct MonitorInfoEx
{
    public const uint PrimaryFlag = 1;

    public uint Size;
    public Rect Monitor;
    public Rect Work;
    public uint Flags;
    public fixed char Device[32];
}

internal static unsafe partial class User32
{
    private const string Library = "user32.dll";

    [LibraryImport(Library, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool EnumDisplayMonitors(
        nint deviceContext, nint clip, delegate* unmanaged<nint, nint, Rect*, nint, int> callback, nint data);

    [LibraryImport(Library, EntryPoint = "GetMonitorInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetMonitorInfo(nint monitor, MonitorInfoEx* info);

    public const int StyleIndex = -16;
    public const int CaptionStyle = 0x00C00000;
    public const uint DefaultToNearest = 2;
    public const nint PerMonitorAwareV2 = -4;

    [LibraryImport(Library)]
    public static partial nint GetForegroundWindow();

    [LibraryImport(Library)]
    public static partial uint GetWindowThreadProcessId(nint window, out uint processId);

    [LibraryImport(Library, EntryPoint = "GetClassNameW")]
    public static partial int GetClassName(nint window, char* name, int length);

    [LibraryImport(Library, EntryPoint = "FindWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint FindWindowEx(nint parent, nint after, string? windowClass, string? title);

    [LibraryImport(Library, EntryPoint = "GetWindowLongW")]
    public static partial int GetWindowLong(nint window, int index);

    [LibraryImport(Library)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetWindowRect(nint window, out Rect rect);

    [LibraryImport(Library)]
    public static partial nint MonitorFromWindow(nint window, uint flags);

    [LibraryImport(Library)]
    public static partial nint SetThreadDpiAwarenessContext(nint context);
}
