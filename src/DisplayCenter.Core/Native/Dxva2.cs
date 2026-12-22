using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace DisplayCenter.Core.Native;

/// <summary>PHYSICAL_MONITOR. The SDK header declares it with a packing of one byte.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal unsafe struct PhysicalMonitor
{
    public nint Handle;
    public fixed char Description[128];
}

/// <summary>
/// Owns a physical monitor handle. Zero is a valid handle value here, so only -1 counts as invalid.
/// </summary>
internal sealed class SafePhysicalMonitorHandle : SafeHandleMinusOneIsInvalid
{
    public SafePhysicalMonitorHandle(nint handle)
        : base(ownsHandle: true) => SetHandle(handle);

    protected override bool ReleaseHandle() => Dxva2.DestroyPhysicalMonitor(handle);
}

internal static unsafe partial class Dxva2
{
    private const string Library = "dxva2.dll";

    [LibraryImport(Library, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetNumberOfPhysicalMonitorsFromHMONITOR(nint monitor, out uint count);

    [LibraryImport(Library, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetPhysicalMonitorsFromHMONITOR(nint monitor, uint count, PhysicalMonitor* monitors);

    [LibraryImport(Library, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DestroyPhysicalMonitor(nint handle);

    [LibraryImport(Library, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetCapabilitiesStringLength(SafePhysicalMonitorHandle monitor, out uint length);

    [LibraryImport(Library, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CapabilitiesRequestAndCapabilitiesReply(
        SafePhysicalMonitorHandle monitor, byte* buffer, uint length);

    [LibraryImport(Library, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetVCPFeatureAndVCPFeatureReply(
        SafePhysicalMonitorHandle monitor, byte code, out int codeType, out uint current, out uint maximum);

    [LibraryImport(Library, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetVCPFeature(SafePhysicalMonitorHandle monitor, byte code, uint value);
}
