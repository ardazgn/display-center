using DisplayCenter.Core.Ddc;
using DisplayCenter.Core.Features;

namespace DisplayCenter.Core.Laptop;

/// <summary>
/// Presents a built-in panel as a DDC/CI monitor that has only brightness (VCP 0x10, 0 to 100).
/// UNTESTED ON HARDWARE: covered by tests against a fake WMI only.
/// </summary>
internal sealed class WmiBrightnessChannel(IWmiBrightness wmi, string devicePath) : IDdcChannel
{
    internal const string Capabilities = "(prot(monitor)type(LCD)model(Internal)cmds(01 03)vcp(10)mccs_ver(2.2))";

    private const uint Maximum = 100;

    public VcpReply Get(byte code)
    {
        RequireBrightness(code);
        int level = wmi.Read(devicePath) ?? throw new DdcException("The panel is not listed by WMI.");
        return new VcpReply((uint)Math.Clamp(level, 0, (int)Maximum), Maximum);
    }

    public void Set(byte code, uint value)
    {
        RequireBrightness(code);
        if (!wmi.Write(devicePath, (byte)Math.Min(value, Maximum)))
        {
            throw new DdcException("The panel is not listed by WMI.");
        }
    }

    public string GetCapabilities() => Capabilities;

    public void Dispose()
    {
    }

    private static void RequireBrightness(byte code)
    {
        if (code != Vcp.Brightness)
        {
            throw new VcpNotSupportedException(code);
        }
    }
}
