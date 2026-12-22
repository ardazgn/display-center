using System.Runtime.InteropServices;

namespace DisplayCenter.App.Interop;

internal static partial class NativeMethods
{
    public const int DwmUseImmersiveDarkMode = 20;
    public const int DwmWindowCornerPreference = 33;
    public const int DwmBorderColor = 34;
    public const int DwmCaptionColor = 35;
    public const int DwmCloak = 13;
    public const int DwmCornerRound = 2;

    private const uint NearestMonitor = 2;
    private const uint NoSize = 0x0001;
    private const uint NoZOrder = 0x0004;
    private const uint NoActivate = 0x0010;

    public static void SetAttribute(nint window, int attribute, int value) =>
        _ = DwmSetWindowAttribute(window, attribute, ref value, sizeof(int));

    public static PixelPoint CursorPosition() => GetCursorPos(out var p) ? new(p.X, p.Y) : new(0, 0);

    /// <summary>Bounds, work area and scale of the screen nearest to a point, all in physical pixels.</summary>
    public static ScreenArea ScreenAt(PixelPoint point)
    {
        nint monitor = MonitorFromPoint(new Point { X = point.X, Y = point.Y }, NearestMonitor);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        _ = GetMonitorInfo(monitor, ref info);
        double scale = GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1.0;
        return new ScreenArea(info.Monitor.ToPixelRect(), info.Work.ToPixelRect(), scale);
    }

    public static PixelRect WindowRect(nint window) =>
        GetWindowRect(window, out var rect) ? rect.ToPixelRect() : default;

    public static void Move(nint window, int x, int y) =>
        _ = SetWindowPos(window, 0, x, y, 0, 0, NoSize | NoZOrder | NoActivate);

    public static void BringToFront(nint window) => _ = SetForegroundWindow(window);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetCursorPos(out Point point);

    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromPoint(Point point, uint flags);

    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfo(nint monitor, ref MonitorInfo info);

    [LibraryImport("shcore.dll")]
    private static partial int GetDpiForMonitor(nint monitor, int type, out uint dpiX, out uint dpiY);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(nint window, out Rect rect);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint window);

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;

        public readonly PixelRect ToPixelRect() => new(Left, Top, Right, Bottom);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Rect Monitor;
        public Rect Work;
        public uint Flags;
    }
}
