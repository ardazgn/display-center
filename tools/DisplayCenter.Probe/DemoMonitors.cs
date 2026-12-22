using DisplayCenter.Core.Ddc;
using DisplayCenter.Core.Discovery;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Sessions;
using DisplayCenter.Core.Simulation;

namespace DisplayCenter.Probe;

/// <summary>Two synthetic monitors for trying the commands without hardware.</summary>
public static class DemoMonitors
{
    public static Func<IReadOnlyList<DetectedMonitor>> Create()
    {
        var gaming = new SimulatedMonitor(
            "(prot(monitor)type(LCD)model(DEMO27)cmds(01 02 03)vcp(10 12 14(05 06 0B) 60(0F 11) DC(01 04 07) E6)mccs_ver(2.2))",
            new Dictionary<byte, VcpReply>
            {
                [Vcp.Brightness] = new(70, 100),
                [Vcp.Contrast] = new(80, 100),
                [Vcp.ColorPreset] = new(0x0B, 0x0B),
                [Vcp.InputSource] = new(0x0F, 0),
                [Vcp.DisplayMode] = new(4, 10),
                [Vcp.AsusBlueLight] = new(0, 4),
            });
        var office = new SimulatedMonitor(
            "(prot(monitor)type(LCD)model(DEMO24)cmds(01 02 03)vcp(10 12 60(0F 11))mccs_ver(2.1))",
            new Dictionary<byte, VcpReply>
            {
                [Vcp.Brightness] = new(40, 100),
                [Vcp.Contrast] = new(50, 100),
                [Vcp.InputSource] = new(0x11, 0),
            });

        DetectedMonitor[] monitors =
        [
            new(new MonitorId("AUS0000", "demo-1"), gaming.Open)
            {
                FriendlyName = "Demo gaming monitor",
                GdiName = @"\\.\DISPLAY1",
                Connection = ConnectionKind.DisplayPort,
                RefreshRate = 165,
                IsPrimary = true,
            },
            new(new MonitorId("DEM0024", "demo-2"), office.Open)
            {
                FriendlyName = "Demo office monitor",
                GdiName = @"\\.\DISPLAY2",
                Connection = ConnectionKind.Hdmi,
                RefreshRate = 60,
            },
        ];
        return () => monitors;
    }
}
