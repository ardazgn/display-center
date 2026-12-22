using System.Runtime.InteropServices;
using System.Security;
using DisplayCenter.Core.Ddc;
using DisplayCenter.Core.Native;
using Microsoft.Win32;

namespace DisplayCenter.Core.Discovery;

internal sealed unsafe class WindowsDisplayApi : IDisplayApi
{
    private const int MaximumPhysicalMonitors = 16;
    private const string DisplayEnumKey = @"SYSTEM\CurrentControlSet\Enum\DISPLAY";

    public IReadOnlyList<DisplayScreen> QueryScreens()
    {
        var handles = new List<nint>();
        var data = GCHandle.Alloc(handles);
        try
        {
            // A failed enumeration leaves whatever was collected, possibly nothing.
            User32.EnumDisplayMonitors(0, 0, &CollectMonitor, GCHandle.ToIntPtr(data));
        }
        finally
        {
            data.Free();
        }

        var screens = new List<DisplayScreen>(handles.Count);
        foreach (nint handle in handles)
        {
            var info = new MonitorInfoEx { Size = (uint)sizeof(MonitorInfoEx) };
            if (!User32.GetMonitorInfo(handle, &info))
            {
                continue;
            }

            int count = Dxva2.GetNumberOfPhysicalMonitorsFromHMONITOR(handle, out uint physical)
                && physical <= MaximumPhysicalMonitors
                    ? (int)physical
                    : 0;
            screens.Add(new DisplayScreen(
                handle,
                new string(info.Device),
                (info.Flags & MonitorInfoEx.PrimaryFlag) != 0,
                count));
        }

        return screens;
    }

    public IReadOnlyList<IDdcChannel> OpenPhysicalMonitors(DisplayScreen screen)
    {
        if (!Dxva2.GetNumberOfPhysicalMonitorsFromHMONITOR(screen.Handle, out uint count)
            || count is 0 or > MaximumPhysicalMonitors)
        {
            return [];
        }

        var monitors = new PhysicalMonitor[count];
        fixed (PhysicalMonitor* pointer = monitors)
        {
            if (!Dxva2.GetPhysicalMonitorsFromHMONITOR(screen.Handle, count, pointer))
            {
                return [];
            }
        }

        return [.. monitors.Select(m => new Dxva2DdcChannel(new SafePhysicalMonitorHandle(m.Handle)))];
    }

    public IReadOnlyList<DisplayTarget> QueryTargets()
    {
        var targets = new List<DisplayTarget>();
        foreach (var path in QueryActivePaths())
        {
            var source = new SourceDeviceName
            {
                Header = new DeviceInfoHeader
                {
                    Type = DeviceInfoType.SourceName,
                    Size = (uint)sizeof(SourceDeviceName),
                    AdapterId = path.Source.AdapterId,
                    Id = path.Source.Id,
                },
            };
            var target = new TargetDeviceName
            {
                Header = new DeviceInfoHeader
                {
                    Type = DeviceInfoType.TargetName,
                    Size = (uint)sizeof(TargetDeviceName),
                    AdapterId = path.Target.AdapterId,
                    Id = path.Target.Id,
                },
            };
            if (DisplayConfigApi.DisplayConfigGetDeviceInfo(&source.Header) != DisplayConfigApi.Success
                || DisplayConfigApi.DisplayConfigGetDeviceInfo(&target.Header) != DisplayConfigApi.Success)
            {
                continue;
            }

            string devicePath = new(target.MonitorDevicePath);

            // The EDID bytes are stored big-endian; CCD hands the manufacturer id over byte-swapped.
            string? reportedModel = (target.Flags & TargetDeviceName.EdidIdsValid) != 0
                ? Edid.ModelName(
                    System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(target.EdidManufactureId),
                    target.EdidProductCodeId)
                : null;
            double refresh = path.Target.RefreshRate.Denominator == 0
                ? 0
                : (double)path.Target.RefreshRate.Numerator / path.Target.RefreshRate.Denominator;

            targets.Add(new DisplayTarget(
                new string(source.ViewGdiDeviceName),
                devicePath,
                new string(target.MonitorFriendlyDeviceName),
                target.OutputTechnology,
                refresh,
                reportedModel,
                ReadEdid(devicePath)));
        }

        return targets;
    }

    /// <summary>
    /// "\\?\DISPLAY#AUS27EA#5&amp;1&amp;0&amp;UID1#{guid}" names the registry instance "AUS27EA\5&amp;1&amp;0&amp;UID1".
    /// </summary>
    internal static string? EdidRegistryKey(string devicePath)
    {
        var parts = devicePath.Split('#');
        return parts.Length >= 3
            && parts[0].EndsWith("DISPLAY", StringComparison.OrdinalIgnoreCase)
            && IsKeyName(parts[1])
            && IsKeyName(parts[2])
                ? $@"{DisplayEnumKey}\{parts[1]}\{parts[2]}\Device Parameters"
                : null;

        static bool IsKeyName(string part) => part.Length > 0 && !part.Contains('\\', StringComparison.Ordinal);
    }

    private static Edid? ReadEdid(string devicePath)
    {
        if (EdidRegistryKey(devicePath) is not { } path)
        {
            return null;
        }

        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(path);
            return key?.GetValue("EDID") is byte[] data ? Edid.Parse(data) : null;
        }
        catch (Exception e) when (e is SecurityException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static PathInfo[] QueryActivePaths()
    {
        // The configuration can change between asking for the sizes and reading, so try a few times.
        for (int attempt = 0; attempt < 4; attempt++)
        {
            uint pathCount = 0;
            uint modeCount = 0;
            if (DisplayConfigApi.GetDisplayConfigBufferSizes(DisplayConfigApi.OnlyActivePaths, &pathCount, &modeCount)
                != DisplayConfigApi.Success)
            {
                break;
            }

            var paths = new PathInfo[pathCount];
            var modes = new ModeInfo[modeCount];
            int result;
            fixed (PathInfo* pathPointer = paths)
            fixed (ModeInfo* modePointer = modes)
            {
                result = DisplayConfigApi.QueryDisplayConfig(
                    DisplayConfigApi.OnlyActivePaths, &pathCount, pathPointer, &modeCount, modePointer, 0);
            }

            if (result == DisplayConfigApi.Success)
            {
                return paths[..(int)pathCount];
            }

            if (result != DisplayConfigApi.InsufficientBuffer)
            {
                break;
            }
        }

        return [];
    }

    [UnmanagedCallersOnly]
    private static int CollectMonitor(nint monitor, nint deviceContext, Rect* bounds, nint data)
    {
        ((List<nint>)GCHandle.FromIntPtr(data).Target!).Add(monitor);
        return 1;
    }
}
