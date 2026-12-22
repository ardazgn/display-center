using System.Runtime.InteropServices;

namespace DisplayCenter.Core.Native;

// The structures of the Connecting and Configuring Displays (CCD) API, as declared in wingdi.h. Only the
// members this application reads are meaningful; the sizes must match exactly and are covered by tests.

[StructLayout(LayoutKind.Sequential)]
internal struct Luid
{
    public uint LowPart;
    public int HighPart;
}

[StructLayout(LayoutKind.Sequential)]
internal struct Rational
{
    public uint Numerator;
    public uint Denominator;
}

[StructLayout(LayoutKind.Sequential)]
internal struct PathSourceInfo
{
    public Luid AdapterId;
    public uint Id;
    public uint ModeInfoIndex;
    public uint StatusFlags;
}

[StructLayout(LayoutKind.Sequential)]
internal struct PathTargetInfo
{
    public Luid AdapterId;
    public uint Id;
    public uint ModeInfoIndex;
    public uint OutputTechnology;
    public uint Rotation;
    public uint Scaling;
    public Rational RefreshRate;
    public uint ScanLineOrdering;
    public int TargetAvailable;
    public uint StatusFlags;
}

[StructLayout(LayoutKind.Sequential)]
internal struct PathInfo
{
    public PathSourceInfo Source;
    public PathTargetInfo Target;
    public uint Flags;
}

/// <summary>DISPLAYCONFIG_MODE_INFO. Never inspected, only allocated.</summary>
[StructLayout(LayoutKind.Sequential, Size = 64)]
internal struct ModeInfo
{
    public uint InfoType;
    public uint Id;
    public Luid AdapterId;
}

internal enum DeviceInfoType : uint
{
    SourceName = 1,
    TargetName = 2,
}

[StructLayout(LayoutKind.Sequential)]
internal struct DeviceInfoHeader
{
    public DeviceInfoType Type;
    public uint Size;
    public Luid AdapterId;
    public uint Id;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct SourceDeviceName
{
    public DeviceInfoHeader Header;
    public fixed char ViewGdiDeviceName[32];
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct TargetDeviceName
{
    /// <summary>Bit of <see cref="Flags"/>: the EDID ids are valid.</summary>
    public const uint EdidIdsValid = 1 << 2;

    public DeviceInfoHeader Header;
    public uint Flags;
    public uint OutputTechnology;
    public ushort EdidManufactureId;
    public ushort EdidProductCodeId;
    public uint ConnectorInstance;
    public fixed char MonitorFriendlyDeviceName[64];
    public fixed char MonitorDevicePath[128];
}

internal static unsafe partial class DisplayConfigApi
{
    public const uint OnlyActivePaths = 2;
    public const int Success = 0;
    public const int InsufficientBuffer = 122;

    private const string Library = "user32.dll";

    [LibraryImport(Library)]
    public static partial int GetDisplayConfigBufferSizes(uint flags, uint* pathCount, uint* modeCount);

    [LibraryImport(Library)]
    public static partial int QueryDisplayConfig(
        uint flags, uint* pathCount, PathInfo* paths, uint* modeCount, ModeInfo* modes, nint currentTopology);

    [LibraryImport(Library)]
    public static partial int DisplayConfigGetDeviceInfo(DeviceInfoHeader* request);
}
