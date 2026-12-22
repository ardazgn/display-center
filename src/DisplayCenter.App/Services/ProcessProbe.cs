using System.Diagnostics;

namespace DisplayCenter.App.Services;

/// <summary>Looks for other programs that talk DDC/CI and would collide with this one.</summary>
internal interface IProcessProbe
{
    bool IsConflictingToolRunning();
}

internal sealed class ProcessProbe : IProcessProbe
{
    public bool IsConflictingToolRunning()
    {
        bool found = false;
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                found |= process.ProcessName.StartsWith("DisplayWidget", StringComparison.OrdinalIgnoreCase);
            }
        }

        return found;
    }
}
