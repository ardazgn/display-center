using DisplayCenter.Core.Native;

namespace DisplayCenter.Core.Frames;

/// <summary>
/// Reads the foreground window from Windows. The only access to other processes is
/// PROCESS_QUERY_LIMITED_INFORMATION, for the executable name. Not thread safe.
/// </summary>
public sealed unsafe class WindowsForegroundWindows : IForegroundWindows
{
    private const string StoreFrameClass = "ApplicationFrameWindow";
    private const string StoreContentClass = "Windows.UI.Core.CoreWindow";

    private int _namedProcess;
    private string? _name;

    public ForegroundWindow? GetForeground()
    {
        nint window = User32.GetForegroundWindow();
        if (window == 0 || User32.GetWindowThreadProcessId(window, out uint processId) == 0)
        {
            return null;
        }

        char* buffer = stackalloc char[256];
        int length = User32.GetClassName(window, buffer, 256);
        string windowClass = new(buffer, 0, Math.Max(length, 0));

        // A Store app's frame window belongs to ApplicationFrameHost; the app presents from its own process.
        if (windowClass == StoreFrameClass
            && User32.FindWindowEx(window, 0, StoreContentClass, null) is var content and not 0
            && User32.GetWindowThreadProcessId(content, out uint appId) != 0)
        {
            processId = appId;
        }

        return new ForegroundWindow(
            (int)processId,
            Name((int)processId),
            windowClass,
            CoversMonitor(window),
            (User32.GetWindowLong(window, User32.StyleIndex) & User32.CaptionStyle) == User32.CaptionStyle);
    }

    private static bool CoversMonitor(nint window)
    {
        // Without this a program that is not DPI aware gets scaled, rounded coordinates.
        nint previous = User32.SetThreadDpiAwarenessContext(User32.PerMonitorAwareV2);
        try
        {
            var info = new MonitorInfoEx { Size = (uint)sizeof(MonitorInfoEx) };
            nint monitor = User32.MonitorFromWindow(window, User32.DefaultToNearest);
            return User32.GetWindowRect(window, out Rect rect)
                && User32.GetMonitorInfo(monitor, &info)
                && rect.Left <= info.Monitor.Left && rect.Top <= info.Monitor.Top
                && rect.Right >= info.Monitor.Right && rect.Bottom >= info.Monitor.Bottom;
        }
        finally
        {
            if (previous != 0)
            {
                User32.SetThreadDpiAwarenessContext(previous);
            }
        }
    }

    private string? Name(int processId)
    {
        if (processId == _namedProcess && _name is not null)
        {
            return _name;
        }

        _namedProcess = processId;
        return _name = Kernel32.GetProcessImagePath(processId) is { } path ? Path.GetFileNameWithoutExtension(path) : null;
    }
}
