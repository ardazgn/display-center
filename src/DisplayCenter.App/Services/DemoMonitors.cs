using DisplayCenter.Core.Ddc;
using DisplayCenter.Core.Discovery;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Sessions;
using DisplayCenter.Core.Simulation;

namespace DisplayCenter.App.Services;

/// <summary>
/// Simulated monitors for demo mode, snapshots and tests: the two real ASUS monitors as read by the probe
/// (docs/hardware) and one that does not answer DDC/CI. Nothing here touches hardware.
/// </summary>
internal sealed class DemoMonitors : IMonitorSource
{
    internal const string Vg27Capabilities =
        "(prot(monitor) type(LCD)model(VG27VQM) cmds(01 02 03 07 0C F3) vcp(02 04 05 08 10 12 14(05 06 08 0B) 16 18 1A " +
        "52 60(03 0F 11) 62 86(02 0B) 87(00 0A 14 1E 28 32 3C 46 50 5A 64) 8A 8D(01 02) 90AC AE B5(00 01) B6 C6 C8 " +
        "CC(01 02 03 04 05 06 07 08 09 0A 0C 0D 11 12 14 1A 1E 1F 23 26 27) D6(01 05) DC(01 02 03 04 05 06 07 08) DF " +
        "E0(00 01 02 03 04 05) E1(00 01) E2(00 01) E3(00 01 02 03 04 05 06) E4(00 01 02 03 04 05) E5(00 01 02 03) " +
        "E6(00 01 02 03 04) E7(00 01) E8(01 02 03 04) E9(FE) EA(00 01 02) EB(00 01 02 03 04 05 06 07) EC(01) " +
        "EFF0(00 01) F1(00 01) F2(FE) F3(FE) F4(FE) F5(FE) F6(FE) F8(01 02))mccs_ver(2.2)asset_eep(32)mpu(01)mswhql(1))";

    internal const string Vg24Capabilities =
        "(prot(monitor)type(lcd)model(VG24VQ)cmds(01 02 03 07 0C 4E F3 E3)vcp(02 04 05 08 0B 0C 10 12 14(01 04 05 06 08 0B) " +
        "16 18 1A 52 60(0F 11 12) 6C 6E 70 87 AC AE B6 C0 C6 C8 C9 CA F0(00 01) CC(00 01 02 03 04 0A 05 06 07 08 09 0A 0C " +
        "0D 11 12 14 1A 1E 1F 23 23 EF) 62FF)mswhql(1)mccs_ver(2.1)asset_eep(32)mpu_ver(01))";

    public DemoMonitors()
    {
        Vg27 = new SimulatedMonitor(Vg27Capabilities, new Dictionary<byte, VcpReply>
        {
            [Vcp.Brightness] = new(30, 100),
            [Vcp.Contrast] = new(80, 100),
            [Vcp.ColorPreset] = new(0x05, 0x0B),
            [Vcp.RedGain] = new(98, 100),
            [Vcp.GreenGain] = new(92, 100),
            [Vcp.BlueGain] = new(93, 100),
            [Vcp.Saturation] = new(100, 100),
            [Vcp.InputSource] = new(0x0F, 0x14),
            [Vcp.AudioVolume] = new(50, 100),
            [Vcp.Sharpness] = new(0, 100),
            [Vcp.AudioMute] = new(2, 2),
            [Vcp.DisplayMode] = new(5, 8),
            [Vcp.AsusOverdrive] = new(3, 5),
            [Vcp.AsusCrosshair] = new(0, 5),
            [Vcp.AsusTimer] = new(0, 5),
            [Vcp.AsusShadowBoost] = new(0, 3),
            [Vcp.AsusBlueLight] = new(0, 5),
            [Vcp.AsusFpsCounter] = new(0, 2),
            [Vcp.AsusElmb] = new(0, 1), // Not in the capabilities string, as on the real monitor.
        });
        // As on the real monitor: in Racing (5) a sharpness write is accepted and does nothing.
        Vg27.WritableOnlyWhen(Vcp.Sharpness, Vcp.DisplayMode, 1, 2, 3, 4, 6, 7, 8);
        Vg24 = new SimulatedMonitor(Vg24Capabilities, new Dictionary<byte, VcpReply>
        {
            [Vcp.Brightness] = new(20, 100),
            [Vcp.Contrast] = new(80, 100),
            [Vcp.ColorPreset] = new(0x05, 0x0B),
            [Vcp.RedGain] = new(100, 100),
            [Vcp.GreenGain] = new(100, 100),
            [Vcp.BlueGain] = new(100, 100),
            [Vcp.InputSource] = new(0x11, 3),
            [Vcp.AudioVolume] = new(100, 100),
            [Vcp.Sharpness] = new(125, 100),
        });
        Silent = new SimulatedMonitor("") { CapabilitiesUnreadable = true };
        Silent.FailNextCalls(int.MaxValue);
    }

    public SimulatedMonitor Vg27 { get; }

    public SimulatedMonitor Vg24 { get; }

    public SimulatedMonitor Silent { get; }

    /// <summary>Which monitors are "plugged in"; tests and snapshots change it.</summary>
    public bool IncludeSilent { get; set; } = true;

    public bool Unplugged { get; set; }

    /// <summary>
    /// EDID model of the first monitor. Another value stands for an ASUS model nobody has checked, to show and
    /// test experimental settings.
    /// </summary>
    public string Vg27Model { get; set; } = "AUS27EA";

    public IReadOnlyList<DetectedMonitor> Enumerate()
    {
        if (Unplugged)
        {
            return [];
        }

        var monitors = new List<DetectedMonitor>
        {
            new(new MonitorId(Vg27Model, "demo-1"), Vg27.Open)
            {
                FriendlyName = "VG27VQM",
                Connection = ConnectionKind.DisplayPort,
                RefreshRate = 239.96,
                IsPrimary = true,
            },
            new(new MonitorId("AUS2420", "demo-2"), Vg24.Open)
            {
                FriendlyName = "VG24V",
                Connection = ConnectionKind.Hdmi,
                RefreshRate = 144,
            },
        };
        if (IncludeSilent)
        {
            monitors.Add(new DetectedMonitor(new MonitorId("GEN0001", "demo-3"), Silent.Open)
            {
                FriendlyName = "Generic Monitor",
                Connection = ConnectionKind.Hdmi,
                RefreshRate = 60,
            });
        }

        return monitors;
    }

    public Resolution? GetResolution(DetectedMonitor monitor) => monitor.Id.Model switch
    {
        "AUS27EA" => new Resolution(2560, 1440),
        _ => new Resolution(1920, 1080),
    };
}
