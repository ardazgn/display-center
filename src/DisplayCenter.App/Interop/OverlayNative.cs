using System.Runtime.InteropServices;
using DisplayCenter.Core.Overlay;

namespace DisplayCenter.App.Interop;

/// <summary>A monitor as GDI lists it; rectangles are physical pixels in a per monitor DPI aware process.</summary>
internal sealed record GdiScreen(string GdiName, PixelBox Bounds, double Scale, bool IsPrimary);

internal static unsafe partial class NativeMethods
{
    private const uint UpdateAlpha = 2;
    private const byte SourceOver = 0;
    private const byte SourceAlpha = 1;
    private const int ShowNoActivate = 4;

    public static bool IsShown(nint window) => IsWindowVisible(window);

    public static IReadOnlyList<GdiScreen> Screens()
    {
        var handles = new List<nint>();
        var data = GCHandle.Alloc(handles);
        try
        {
            EnumDisplayMonitors(0, 0, &CollectScreen, GCHandle.ToIntPtr(data));
        }
        finally
        {
            data.Free();
        }

        var screens = new List<GdiScreen>(handles.Count);
        foreach (nint monitor in handles)
        {
            var info = new MonitorInfoWithName { Size = sizeof(MonitorInfoWithName) };
            if (!GetMonitorInfoWithName(monitor, &info))
            {
                continue;
            }

            double scale = GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1.0;
            var r = info.Monitor;
            screens.Add(new GdiScreen(
                new string(info.Device),
                new PixelBox(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top),
                scale,
                (info.Flags & 1) != 0));
        }

        return screens;
    }

    /// <summary>
    /// Gives a layered window its picture, size and place in one step, all in physical pixels, and shows it
    /// without activating it. Returns false if Windows refuses.
    /// </summary>
    public static bool ShowLayered(nint window, PixelImage image, int x, int y)
    {
        nint screen = GetDC(0);
        nint memory = CreateCompatibleDC(screen);
        nint bitmap = 0;
        try
        {
            var header = new BitmapInfoHeader
            {
                Size = sizeof(BitmapInfoHeader),
                Width = image.Width,
                Height = -image.Height, // rows from the top
                Planes = 1,
                BitCount = 32,
            };
            bitmap = CreateDIBSection(screen, &header, 0, out nint bits, 0, 0);
            if (bitmap == 0 || memory == 0)
            {
                return false;
            }

            Marshal.Copy(image.Pixels, 0, bits, image.Pixels.Length);
            nint previous = SelectObject(memory, bitmap);
            var position = new Point { X = x, Y = y };
            var size = new Point { X = image.Width, Y = image.Height };
            var origin = default(Point);
            var blend = new BlendFunction { Operation = SourceOver, Alpha = 255, Format = SourceAlpha };
            bool shown = UpdateLayeredWindow(window, screen, &position, &size, memory, &origin, 0, &blend, UpdateAlpha);
            SelectObject(memory, previous);
            if (shown)
            {
                _ = ShowWindow(window, ShowNoActivate);
            }

            return shown;
        }
        finally
        {
            if (bitmap != 0)
            {
                _ = DeleteObject(bitmap);
            }

            _ = DeleteDC(memory);
            _ = ReleaseDC(0, screen);
        }
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint window);

    [UnmanagedCallersOnly]
    private static int CollectScreen(nint monitor, nint deviceContext, void* bounds, nint data)
    {
        ((List<nint>)GCHandle.FromIntPtr(data).Target!).Add(monitor);
        return 1;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumDisplayMonitors(
        nint deviceContext, nint clip, delegate* unmanaged<nint, nint, void*, nint, int> callback, nint data);

    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfoWithName(nint monitor, MonitorInfoWithName* info);

    [LibraryImport("user32.dll")]
    private static partial nint GetDC(nint window);

    [LibraryImport("user32.dll")]
    private static partial int ReleaseDC(nint window, nint deviceContext);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UpdateLayeredWindow(
        nint window, nint screen, Point* position, Point* size, nint source, Point* sourcePosition, uint colorKey,
        BlendFunction* blend, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(nint window, int command);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateCompatibleDC(nint deviceContext);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateDIBSection(
        nint deviceContext, BitmapInfoHeader* info, uint usage, out nint bits, nint section, uint offset);

    [LibraryImport("gdi32.dll")]
    private static partial nint SelectObject(nint deviceContext, nint value);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(nint value);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteDC(nint deviceContext);

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfoWithName
    {
        public int Size;
        public Rect Monitor;
        public Rect Work;
        public uint Flags;
        public fixed char Device[32];
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public int Size;
        public int Width;
        public int Height;
        public short Planes;
        public short BitCount;
        public int Compression;
        public int SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public int ColorsUsed;
        public int ColorsImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BlendFunction
    {
        public byte Operation;
        public byte Flags;
        public byte Alpha;
        public byte Format;
    }
}
