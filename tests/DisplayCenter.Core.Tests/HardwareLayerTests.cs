using System.Runtime.CompilerServices;
using DisplayCenter.Core.Ddc;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Laptop;
using DisplayCenter.Core.Native;
using DisplayCenter.Core.Sessions;

namespace DisplayCenter.Core.Tests;

/// <summary>Everything about the hardware layer that can be checked without touching hardware.</summary>
public class HardwareLayerTests
{
    [Fact]
    public void Native_structures_have_the_sizes_windows_expects()
    {
        Assert.Equal(IntPtr.Size + 256, Unsafe.SizeOf<PhysicalMonitor>());
        Assert.Equal(104, Unsafe.SizeOf<MonitorInfoEx>());
        Assert.Equal(16, Unsafe.SizeOf<Rect>());
        Assert.Equal(20, Unsafe.SizeOf<PathSourceInfo>());
        Assert.Equal(48, Unsafe.SizeOf<PathTargetInfo>());
        Assert.Equal(72, Unsafe.SizeOf<PathInfo>());
        Assert.Equal(64, Unsafe.SizeOf<ModeInfo>());
        Assert.Equal(20, Unsafe.SizeOf<DeviceInfoHeader>());
        Assert.Equal(84, Unsafe.SizeOf<SourceDeviceName>());
        Assert.Equal(420, Unsafe.SizeOf<TargetDeviceName>());
    }

    [Fact]
    public void Only_the_vcp_not_supported_error_is_definitive()
    {
        Assert.IsType<VcpNotSupportedException>(
            Dxva2DdcChannel.ReadOrWriteFailure("Reading", 0xE0, unchecked((int)0xC0262584)));

        var other = Dxva2DdcChannel.ReadOrWriteFailure("Reading", 0xE0, unchecked((int)0xC0262589));
        Assert.IsType<DdcException>(other);
        Assert.Equal(unchecked((int)0xC0262589), other.NativeErrorCode);
        Assert.Contains("C0262589", other.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_closed_handle_fails_cleanly_and_is_released_once()
    {
        // -1 is the invalid handle, so nothing is passed to Windows.
        var handle = new SafePhysicalMonitorHandle(-1);
        var channel = new Dxva2DdcChannel(handle);
        channel.Dispose();
        channel.Dispose();

        Assert.Throws<DdcException>(() => channel.Get(Vcp.Brightness));
        Assert.Throws<DdcException>(() => channel.Set(Vcp.Brightness, 1));
        Assert.Throws<DdcException>(() => channel.GetCapabilities());
    }

    [Fact]
    public void An_unsupported_code_is_neither_retried_nor_reconnected()
    {
        var monitor = Samples.Asus();
        int opened = 0;
        using var channel = new ResilientChannel(
            () =>
            {
                opened++;
                return monitor.Open();
            },
            clock: new FakeClock());

        Assert.Throws<VcpNotSupportedException>(() => channel.Get(0x99));

        Assert.Equal(1, monitor.CallCount);
        Assert.Equal(1, opened);
    }

    [Fact]
    public void The_laptop_channel_emulates_brightness_only()
    {
        var wmi = new FakeWmi { Level = 40 };
        using var channel = new WmiBrightnessChannel(wmi, "path");

        Assert.Equal(new VcpReply(40, 100), channel.Get(Vcp.Brightness));
        channel.Set(Vcp.Brightness, 250);
        Assert.Equal([(byte)100], wmi.Written);
        Assert.Throws<VcpNotSupportedException>(() => channel.Get(Vcp.Contrast));
        Assert.Throws<VcpNotSupportedException>(() => channel.Set(Vcp.Contrast, 1));

        wmi.Level = null;
        Assert.Throws<DdcException>(() => channel.Get(Vcp.Brightness));
        Assert.Throws<DdcException>(() => channel.Set(Vcp.Brightness, 1));
    }

    [Fact]
    public async Task A_laptop_panel_session_offers_brightness()
    {
        var wmi = new FakeWmi { Level = 40 };
        using var session = new MonitorSession(
            new("BOE0001", "p"), () => new WmiBrightnessChannel(wmi, "path"), new() { Clock = new FakeClock() });

        Assert.True(await session.RefreshAsync().Soon());

        Assert.Equal(FeatureCatalog.Ids.Brightness, Assert.Single(session.Features).Id);
        Assert.Equal(SetOutcome.Applied, await session.SetAsync(FeatureCatalog.Ids.Brightness, 70).Soon());
    }

    [Theory]
    [InlineData(@"DISPLAY\BOE0001\4&1&0&UID1_0", true)]
    [InlineData(@"display\boe0001\4&1&0&uid1_0", true)]
    [InlineData(@"DISPLAY\BOE0001\4&1&0&UID11_0", false)]
    [InlineData(@"DISPLAY\AUS27EA\4&1&0&UID1_0", false)]
    public void Wmi_instances_are_matched_to_device_paths(string instanceName, bool expected) =>
        Assert.Equal(expected, WmiBrightness.Matches(instanceName, @"\\?\DISPLAY#BOE0001#4&1&0&UID1#{guid}"));
}
