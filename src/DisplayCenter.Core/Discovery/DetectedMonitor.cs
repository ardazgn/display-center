using DisplayCenter.Core.Ddc;
using DisplayCenter.Core.Safety;
using DisplayCenter.Core.Sessions;
using DisplayCenter.Core.Timing;

namespace DisplayCenter.Core.Discovery;

/// <summary>
/// A monitor that can be opened. The raw hardware channel is never handed out: <see cref="OpenSession"/> and
/// <see cref="OpenChannel"/> both put the write guard in front of it.
/// </summary>
public sealed class DetectedMonitor
{
    private readonly Func<IDdcChannel?> _connect;

    /// <param name="id">Identity of the monitor.</param>
    /// <param name="connect">
    /// Opens a fresh raw handle, or returns null if the monitor is gone. Used by the simulator and by discovery.
    /// </param>
    public DetectedMonitor(MonitorId id, Func<IDdcChannel?> connect)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(connect);
        Id = id;
        _connect = connect;
    }

    public MonitorId Id { get; }

    public string FriendlyName { get; init; } = "";

    /// <summary>The GDI display name, for example "\\.\DISPLAY1".</summary>
    public string GdiName { get; init; } = "";

    public ConnectionKind Connection { get; init; }

    /// <summary>In hertz; 0 if unknown.</summary>
    public double RefreshRate { get; init; }

    public bool IsPrimary { get; init; }

    /// <summary>A built-in panel, driven through WMI instead of DDC/CI.</summary>
    public bool IsInternal => Connection == ConnectionKind.Internal;

    /// <summary>
    /// Cloned screens of different models: which handle belongs to which monitor is a guess, so no
    /// manufacturer-specific features are offered.
    /// </summary>
    public bool IsPairingUncertain { get; init; }

    public MonitorSession OpenSession(MonitorSessionOptions? options = null)
    {
        options ??= new MonitorSessionOptions();
        if (IsPairingUncertain)
        {
            options = options with { StandardFeaturesOnly = true };
        }

        return new MonitorSession(Id, _connect, options);
    }

    /// <summary>
    /// A paced, retrying and guarded channel, for diagnostic tools that read arbitrary codes. Not thread safe.
    /// </summary>
    public ResilientChannel OpenChannel(
        WriteGuardOptions? guard = null, ResilienceOptions? resilience = null, IClock? clock = null) =>
        new(_connect, Id.IsAsus && !IsPairingUncertain, resilience, guard, clock);
}
