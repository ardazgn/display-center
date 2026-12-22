using DisplayCenter.Core.Sessions;

namespace DisplayCenter.Core.Discovery;

public enum ConnectionKind
{
    Other,
    DisplayPort,
    Hdmi,
    Dvi,
    Vga,
    Internal,
}

/// <summary>One desktop monitor (HMONITOR) as Windows lists it.</summary>
/// <param name="Handle">Valid only until the display configuration changes.</param>
/// <param name="PhysicalCount">Physical monitors behind it; more than one in clone mode.</param>
internal sealed record DisplayScreen(nint Handle, string GdiName, bool IsPrimary, int PhysicalCount);

/// <summary>One active target of the display configuration (CCD).</summary>
internal sealed record DisplayTarget(
    string GdiName,
    string DevicePath,
    string? FriendlyName,
    uint OutputTechnology,
    double RefreshRate,
    string? ReportedModel,
    Edid? Edid);

/// <summary>A monitor found by pairing screens with targets.</summary>
/// <param name="PhysicalIndex">Index among the screen's physical monitors; null if none can be used.</param>
/// <param name="IsPairingUncertain">
/// Windows does not say which physical handle belongs to which target of a cloned screen, and the targets are
/// not all the same model.
/// </param>
internal sealed record MatchedMonitor(
    MonitorId Id,
    string FriendlyName,
    string GdiName,
    string DevicePath,
    ConnectionKind Connection,
    double RefreshRate,
    bool IsPrimary,
    int? PhysicalIndex,
    bool IsPairingUncertain,
    string? Serial)
{
    public bool IsInternal => Connection == ConnectionKind.Internal;
}
