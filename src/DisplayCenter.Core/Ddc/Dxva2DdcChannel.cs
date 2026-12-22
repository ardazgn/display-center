using System.Runtime.InteropServices;
using System.Text;
using DisplayCenter.Core.Native;

namespace DisplayCenter.Core.Ddc;

/// <summary>
/// DDC/CI over the Windows monitor configuration API. Internal so that no code outside the core can hold an
/// unguarded handle. Takes ownership of the physical monitor handle, which is destroyed exactly once.
/// </summary>
internal sealed class Dxva2DdcChannel : IDdcChannel
{
    /// <summary>ERROR_GRAPHICS_DDCCI_VCP_NOT_SUPPORTED.</summary>
    internal const int VcpNotSupportedError = unchecked((int)0xC0262584);

    private const int MaximumCapabilitiesLength = 64 * 1024;

    private readonly SafePhysicalMonitorHandle _handle;

    public Dxva2DdcChannel(SafePhysicalMonitorHandle handle) => _handle = handle;

    public VcpReply Get(byte code)
    {
        ThrowIfClosed();
        if (!Dxva2.GetVCPFeatureAndVCPFeatureReply(_handle, code, out _, out uint current, out uint maximum))
        {
            throw ReadOrWriteFailure("Reading", code, Marshal.GetLastPInvokeError());
        }

        return new VcpReply(current, maximum);
    }

    public void Set(byte code, uint value)
    {
        ThrowIfClosed();
        if (!Dxva2.SetVCPFeature(_handle, code, value))
        {
            throw ReadOrWriteFailure("Writing", code, Marshal.GetLastPInvokeError());
        }
    }

    public unsafe string GetCapabilities()
    {
        ThrowIfClosed();
        if (!Dxva2.GetCapabilitiesStringLength(_handle, out uint length))
        {
            throw new DdcException("Reading the capabilities length failed.", Marshal.GetLastPInvokeError());
        }

        if (length is 0 or > MaximumCapabilitiesLength)
        {
            throw new DdcException($"Implausible capabilities length {length}.");
        }

        var buffer = new byte[length];
        fixed (byte* pointer = buffer)
        {
            if (!Dxva2.CapabilitiesRequestAndCapabilitiesReply(_handle, pointer, length))
            {
                throw new DdcException("Reading the capabilities failed.", Marshal.GetLastPInvokeError());
            }
        }

        int end = Array.IndexOf(buffer, (byte)0);
        return Encoding.Latin1.GetString(buffer, 0, end < 0 ? buffer.Length : end);
    }

    public void Dispose() => _handle.Dispose();

    internal static DdcException ReadOrWriteFailure(string action, byte code, int error) =>
        error == VcpNotSupportedError
            ? new VcpNotSupportedException(code, error)
            : new DdcException($"{action} VCP 0x{code:X2} failed.", error);

    private void ThrowIfClosed()
    {
        if (_handle.IsClosed)
        {
            throw new DdcException("The monitor handle is closed.");
        }
    }
}
