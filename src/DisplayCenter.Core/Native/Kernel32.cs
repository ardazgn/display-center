using System.Runtime.InteropServices;

namespace DisplayCenter.Core.Native;

internal static unsafe partial class Kernel32
{
    private const string Library = "kernel32.dll";
    private const uint QueryLimitedInformation = 0x1000;

    [LibraryImport(Library, SetLastError = true)]
    private static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int processId);

    [LibraryImport(Library, EntryPoint = "QueryFullProcessImageNameW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryFullProcessImageName(nint process, uint flags, char* name, ref uint size);

    [LibraryImport(Library)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);

    [LibraryImport("api-ms-win-core-realtime-l1-1-1.dll")]
    public static partial void QueryInterruptTime(out ulong interruptTime);

    /// <summary>The executable of a process, asked for with the least access there is; null if refused.</summary>
    public static string? GetProcessImagePath(int processId)
    {
        nint process = OpenProcess(QueryLimitedInformation, false, processId);
        if (process == 0)
        {
            return null;
        }

        try
        {
            const int Length = 1024;
            char* name = stackalloc char[Length];
            uint size = Length;
            return QueryFullProcessImageName(process, 0, name, ref size) ? new string(name, 0, (int)size) : null;
        }
        finally
        {
            CloseHandle(process);
        }
    }
}
