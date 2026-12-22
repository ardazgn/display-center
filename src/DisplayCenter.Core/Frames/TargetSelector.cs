using DisplayCenter.Core.Overlay;
using DisplayCenter.Core.Timing;

namespace DisplayCenter.Core.Frames;

/// <summary>The window in front and the process it belongs to.</summary>
/// <param name="ProcessId">The process expected to present: for Store apps the one inside the frame window.</param>
/// <param name="ProcessName">Executable name without ".exe", or null if Windows did not give it.</param>
/// <param name="WindowClass">Window class name.</param>
/// <param name="CoversMonitor">The window rectangle covers the whole monitor it is on.</param>
/// <param name="HasTitleBar">The window has a normal title bar.</param>
/// <param name="Monitor">The monitor the window is on, in physical pixels, or null if Windows did not say.</param>
public sealed record ForegroundWindow(
    int ProcessId,
    string? ProcessName,
    string WindowClass,
    bool CoversMonitor,
    bool HasTitleBar,
    PixelBox? Monitor = null);

public interface IForegroundWindows
{
    /// <summary>The foreground window, or null if there is none.</summary>
    ForegroundWindow? GetForeground();
}

/// <summary>The program being measured.</summary>
/// <param name="ProcessId">Its process.</param>
/// <param name="ProcessName">Executable name without ".exe", or null if unknown.</param>
/// <param name="IsForeground">False while something ignored, such as the desktop, is in front of it.</param>
/// <param name="CoversMonitor">Its window covers its whole monitor.</param>
/// <param name="LooksFullScreen">
/// A hint for showing the counter only for games: the window covers its monitor and has no title bar,
/// which is true of exclusive and borderless full screen. It is only a guess. Full screen video, slide
/// shows, browsers in F11 mode and remote desktops pass it too; games played in a window do not.
/// </param>
/// <param name="Monitor">The monitor its window was on when it was last in front.</param>
public sealed record FrameTarget(
    int ProcessId,
    string? ProcessName,
    bool IsForeground,
    bool CoversMonitor,
    bool LooksFullScreen,
    PixelBox? Monitor = null);

/// <summary>
/// Chooses whose frames to show: the foreground program, once it has stayed in front for
/// <see cref="Debounce"/>. Our own process, the shell and the desktop never become the target and do not
/// replace the one before them. Not thread safe.
/// </summary>
public sealed class TargetSelector(int ownProcessId, IClock clock)
{
    public static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(500);

    private static readonly HashSet<string> ShellProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "dwm", "ShellExperienceHost", "ShellHost", "StartMenuExperienceHost",
        "SearchHost", "SearchApp", "TextInputHost", "LockApp",
    };

    private static readonly HashSet<string> ShellClasses = new(StringComparer.Ordinal)
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd",
    };

    private FrameTarget? _target;
    private int _candidate;
    private long _candidateSince;

    public FrameTarget? Update(ForegroundWindow? window)
    {
        if (window is null || IsIgnored(window))
        {
            _candidate = 0;
            return _target = _target is null ? null : _target with { IsForeground = false };
        }

        var current = new FrameTarget(
            window.ProcessId,
            window.ProcessName,
            true,
            window.CoversMonitor,
            window.CoversMonitor && !window.HasTitleBar,
            window.Monitor);
        if (_target?.ProcessId == window.ProcessId)
        {
            _candidate = 0;
            return _target = current;
        }

        if (_candidate != window.ProcessId)
        {
            _candidate = window.ProcessId;
            _candidateSince = clock.GetTimestamp();
        }

        if (clock.GetElapsedTime(_candidateSince) >= Debounce)
        {
            _candidate = 0;
            return _target = current;
        }

        return _target = _target is null ? null : _target with { IsForeground = false };
    }

    private bool IsIgnored(ForegroundWindow window) =>
        window.ProcessId <= 0
        || window.ProcessId == ownProcessId
        || ShellClasses.Contains(window.WindowClass)
        || (window.ProcessName is { } name && ShellProcesses.Contains(name));
}
