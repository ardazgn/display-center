using DisplayCenter.Core.Ddc;
using DisplayCenter.Core.Laptop;
using DisplayCenter.Core.Sessions;

namespace DisplayCenter.Core.Discovery;

/// <summary>Finds the attached monitors. Listing them sends nothing over DDC/CI.</summary>
public sealed class MonitorEnumerator
{
    private readonly IDisplayApi _api;
    private readonly IWmiBrightness _wmi;

    public MonitorEnumerator()
        : this(new WindowsDisplayApi(), new WmiBrightness())
    {
    }

    internal MonitorEnumerator(IDisplayApi api, IWmiBrightness wmi)
    {
        _api = api;
        _wmi = wmi;
    }

    public IReadOnlyList<DetectedMonitor> Enumerate() =>
    [
        .. MonitorMatcher.Match(_api.QueryScreens(), _api.QueryTargets()).Select(m =>
            new DetectedMonitor(m.Id, () => Connect(m.Id))
            {
                FriendlyName = m.FriendlyName,
                GdiName = m.GdiName,
                Connection = m.Connection,
                RefreshRate = m.RefreshRate,
                IsPrimary = m.IsPrimary,
                IsPairingUncertain = m.IsPairingUncertain,
            }),
    ];

    /// <summary>
    /// Looks the monitor up again, so that the handle is fresh after a mode change or a reconnection.
    /// </summary>
    private IDdcChannel? Connect(MonitorId id)
    {
        var screens = _api.QueryScreens();
        if (MonitorMatcher.Find(MonitorMatcher.Match(screens, _api.QueryTargets()), id) is not { } monitor)
        {
            return null;
        }

        if (monitor.IsInternal)
        {
            return new WmiBrightnessChannel(_wmi, monitor.DevicePath);
        }

        if (monitor.PhysicalIndex is not { } index
            || screens.FirstOrDefault(s => s.GdiName == monitor.GdiName) is not { } screen)
        {
            return null;
        }

        var channels = _api.OpenPhysicalMonitors(screen);
        var chosen = index < channels.Count ? channels[index] : null;
        foreach (var other in channels)
        {
            if (other != chosen)
            {
                other.Dispose();
            }
        }

        return chosen;
    }
}
