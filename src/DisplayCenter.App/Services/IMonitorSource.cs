using DisplayCenter.Core.Discovery;

namespace DisplayCenter.App.Services;

/// <summary>A screen resolution in physical pixels.</summary>
internal sealed record Resolution(int Width, int Height);

/// <summary>Where monitors come from: Windows, or the simulator in demo mode.</summary>
internal interface IMonitorSource
{
    IReadOnlyList<DetectedMonitor> Enumerate();

    /// <summary>The current desktop resolution of the monitor, or null if unknown.</summary>
    Resolution? GetResolution(DetectedMonitor monitor);
}

internal sealed class HardwareMonitorSource : IMonitorSource
{
    private readonly MonitorEnumerator _enumerator = new();

    public IReadOnlyList<DetectedMonitor> Enumerate() => _enumerator.Enumerate();

    public Resolution? GetResolution(DetectedMonitor monitor) => DisplayModes.Current(monitor.GdiName);
}
