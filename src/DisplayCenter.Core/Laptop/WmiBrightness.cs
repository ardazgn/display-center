using System.Management;
using System.Runtime.InteropServices;
using DisplayCenter.Core.Ddc;

namespace DisplayCenter.Core.Laptop;

/// <summary>
/// WmiMonitorBrightness and WmiMonitorBrightnessMethods in root\wmi.
/// UNTESTED ON HARDWARE: written without access to a laptop.
/// </summary>
internal sealed class WmiBrightness : IWmiBrightness
{
    private const string Scope = @"root\wmi";

    public int? Read(string devicePath) => Guarded(() =>
    {
        using var panel = Find("WmiMonitorBrightness", devicePath);
        return panel is null ? (int?)null : Convert.ToInt32(panel["CurrentBrightness"], null);
    });

    public bool Write(string devicePath, byte percent) => Guarded(() =>
    {
        using var panel = Find("WmiMonitorBrightnessMethods", devicePath);
        if (panel is null)
        {
            return false;
        }

        // Timeout in seconds before the change is applied.
        panel.InvokeMethod("WmiSetBrightness", [0u, percent]);
        return true;
    });

    /// <summary>
    /// "\\?\DISPLAY#MODEL#INSTANCE#{guid}" is listed in WMI as "DISPLAY\MODEL\INSTANCE_0".
    /// </summary>
    internal static bool Matches(string instanceName, string devicePath)
    {
        var parts = devicePath.Split('#');
        return parts.Length >= 3
            && instanceName.StartsWith($@"DISPLAY\{parts[1]}\{parts[2]}_", StringComparison.OrdinalIgnoreCase);
    }

    private static ManagementObject? Find(string className, string devicePath)
    {
        using var searcher = new ManagementObjectSearcher(Scope, $"SELECT * FROM {className}");
        using var results = searcher.Get();
        ManagementObject? match = null;
        foreach (var item in results.Cast<ManagementObject>())
        {
            if (match is null && item["InstanceName"] is string name && Matches(name, devicePath))
            {
                match = item;
            }
            else
            {
                item.Dispose();
            }
        }

        return match;
    }

    private static T Guarded<T>(Func<T> query)
    {
        try
        {
            return query();
        }
        catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException)
        {
            throw new DdcException("The WMI brightness interface failed.", e);
        }
    }
}
