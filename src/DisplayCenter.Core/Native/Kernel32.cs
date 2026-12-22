using System.Runtime.InteropServices;

namespace DisplayCenter.Core.Native;

internal static partial class Kernel32
{
    [LibraryImport("api-ms-win-core-realtime-l1-1-1.dll")]
    public static partial void QueryInterruptTime(out ulong interruptTime);
}
