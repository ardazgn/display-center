using System.Runtime.InteropServices;
using System.Security.Principal;

namespace DisplayCenter.Core.Native;

/// <summary>EVENT_TRACE_PROPERTIES, including its WNODE_HEADER. 64-bit layout.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct EventTraceProperties
{
    public const uint TracedGuidFlag = 0x00020000;

    public uint BufferLength;
    public uint ProviderId;
    public ulong HistoricalContext;
    public long WnodeTimestamp;
    public Guid Guid;
    public uint ClientContext;
    public uint Flags;
    public uint BufferSize;
    public uint MinimumBuffers;
    public uint MaximumBuffers;
    public uint MaximumFileSize;
    public uint LogFileMode;
    public uint FlushTimer;
    public uint EnableFlags;
    public int AgeLimit;
    public uint NumberOfBuffers;
    public uint FreeBuffers;
    public uint EventsLost;
    public uint BuffersWritten;
    public uint LogBuffersLost;
    public uint RealTimeBuffersLost;
    public nint LoggerThreadId;
    public uint LogFileNameOffset;
    public uint LoggerNameOffset;
}

[StructLayout(LayoutKind.Sequential)]
internal struct EventFilterDescriptor
{
    public const uint EventIdType = 0x80000200;

    public ulong Pointer;
    public uint Size;
    public uint Type;
}

/// <summary>ENABLE_TRACE_PARAMETERS, version 2.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct EnableTraceParameters
{
    public const uint Version2 = 2;

    public uint Version;
    public uint EnableProperty;
    public uint ControlFlags;
    public Guid SourceId;
    public EventFilterDescriptor* Filters;
    public uint FilterCount;
}

/// <summary>The fields of EVENT_TRACE_LOGFILEW that are set here, at their 64-bit offsets.</summary>
[StructLayout(LayoutKind.Explicit, Size = 448)]
internal unsafe struct EventTraceLogFile
{
    [FieldOffset(0)]
    public char* LogFileName;

    [FieldOffset(8)]
    public char* LoggerName;

    [FieldOffset(28)]
    public uint ProcessTraceMode;

    [FieldOffset(424)]
    public delegate* unmanaged[Stdcall]<EventRecord*, void> EventRecordCallback;

    [FieldOffset(440)]
    public nint Context;
}

/// <summary>The fields of EVENT_RECORD that are read here, at their 64-bit offsets.</summary>
[StructLayout(LayoutKind.Explicit, Size = 112)]
internal unsafe struct EventRecord
{
    public const ushort Header32Bit = 0x20;

    [FieldOffset(4)]
    public ushort HeaderFlags;

    [FieldOffset(12)]
    public uint ProcessId;

    [FieldOffset(16)]
    public long Timestamp;

    [FieldOffset(24)]
    public Guid ProviderId;

    [FieldOffset(40)]
    public ushort Id;

    [FieldOffset(86)]
    public ushort UserDataLength;

    [FieldOffset(96)]
    public void* UserData;

    [FieldOffset(104)]
    public nint UserContext;
}

internal static unsafe partial class Advapi32
{
    private const string Library = "advapi32.dll";

    public const uint RealTimeMode = 0x00000100;
    public const uint RawTimestampMode = 0x00001000;
    public const uint EventRecordMode = 0x10000000;
    public const uint ControlStop = 1;
    public const uint ControlFlush = 3;
    public const uint EnableProviderCode = 1;

    [LibraryImport(Library, EntryPoint = "StartTraceW")]
    public static partial uint StartTrace(ulong* session, char* name, EventTraceProperties* properties);

    [LibraryImport(Library, EntryPoint = "ControlTraceW")]
    public static partial uint ControlTrace(ulong session, char* name, EventTraceProperties* properties, uint code);

    [LibraryImport(Library)]
    public static partial uint EnableTraceEx2(
        ulong session, Guid* provider, uint controlCode, byte level,
        ulong matchAnyKeyword, ulong matchAllKeyword, uint timeout, EnableTraceParameters* parameters);

    [LibraryImport(Library, EntryPoint = "OpenTraceW", SetLastError = true)]
    public static partial ulong OpenTrace(EventTraceLogFile* logFile);

    [LibraryImport(Library)]
    public static partial uint ProcessTrace(ulong* traces, uint count, long* start, long* end);

    [LibraryImport(Library)]
    public static partial uint CloseTrace(ulong trace);

    private const int SidTypeUser = 1;

    [LibraryImport(Library, EntryPoint = "LookupAccountSidW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool LookupAccountSid(
        char* system, byte* sid, char* name, uint* nameLength, char* domain, uint* domainLength, int* use);

    /// <summary>Whether the SID names a user, or null if Windows cannot look it up.</summary>
    public static bool? IsUserAccount(SecurityIdentifier account)
    {
        var sid = new byte[account.BinaryLength];
        account.GetBinaryForm(sid, 0);
        const int Length = 512;
        char* name = stackalloc char[Length];
        char* domain = stackalloc char[Length];
        uint nameLength = Length;
        uint domainLength = Length;
        int use;
        fixed (byte* pointer = sid)
        {
            return LookupAccountSid(null, pointer, name, &nameLength, domain, &domainLength, &use)
                ? use == SidTypeUser
                : null;
        }
    }
}
