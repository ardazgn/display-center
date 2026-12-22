using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using DisplayCenter.Core.Native;

namespace DisplayCenter.Core.Frames;

/// <summary>The real trace session. The structures used are laid out for 64-bit processes only.</summary>
internal sealed unsafe class WindowsEtwApi : IEtwApi
{
    private const int NotSupported = 50;

    // Small buffers: a present event is some 100 bytes.
    private const uint BufferSizeKb = 16;
    private const uint MinimumBuffers = 4;
    private const uint MaximumBuffers = 32;

    public int StartSession(string name, out ulong session)
    {
        session = 0;
        if (IntPtr.Size != 8)
        {
            return NotSupported;
        }

        fixed (byte* buffer = Properties(name))
        fixed (char* sessionName = name)
        fixed (ulong* handle = &session)
        {
            return (int)Advapi32.StartTrace(handle, sessionName, (EventTraceProperties*)buffer);
        }
    }

    public int EnableProvider(ulong session, Guid provider, ulong keywords, ReadOnlySpan<ushort> eventIds)
    {
        // EVENT_FILTER_EVENT_ID: BOOLEAN FilterIn, UCHAR Reserved, USHORT Count, USHORT Events[Count].
        Span<ushort> filter = stackalloc ushort[2 + eventIds.Length];
        filter[0] = 1;
        filter[1] = (ushort)eventIds.Length;
        eventIds.CopyTo(filter[2..]);

        fixed (ushort* data = filter)
        {
            var descriptor = new EventFilterDescriptor
            {
                Pointer = (ulong)data,
                Size = (uint)(filter.Length * sizeof(ushort)),
                Type = EventFilterDescriptor.EventIdType,
            };
            var parameters = new EnableTraceParameters
            {
                Version = EnableTraceParameters.Version2,
                Filters = &descriptor,
                FilterCount = 1,
            };

            // Level 0xFF and "match any": the events themselves are level 0 and chosen by id.
            return (int)Advapi32.EnableTraceEx2(
                session, &provider, Advapi32.EnableProviderCode, 0xFF, keywords, 0, 0, &parameters);
        }
    }

    public int Flush(ulong session)
    {
        fixed (byte* buffer = Properties(""))
        {
            return (int)Advapi32.ControlTrace(session, null, (EventTraceProperties*)buffer, Advapi32.ControlFlush);
        }
    }

    public int StopSession(string name)
    {
        fixed (byte* buffer = Properties(name))
        fixed (char* sessionName = name)
        {
            return (int)Advapi32.ControlTrace(0, sessionName, (EventTraceProperties*)buffer, Advapi32.ControlStop);
        }
    }

    public IEtwConsumer? Open(string name, EtwEventHandler handler, out int error)
    {
        var consumer = new Consumer(handler);
        error = consumer.Open(name);
        if (error == 0)
        {
            return consumer;
        }

        consumer.Dispose();
        return null;
    }

    public IDisposable? Claim(string name)
    {
        try
        {
            // Held, never owned: it exists as long as some process has it open, whichever thread closes it.
            var mutex = new Mutex(false, $@"Global\{name}", out bool created);
            if (created)
            {
                return mutex;
            }

            mutex.Dispose();
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null; // another user's instance
        }
    }

    /// <summary>EVENT_TRACE_PROPERTIES followed by room for the session name, which Windows fills in.</summary>
    internal static byte[] Properties(string name)
    {
        // Room for any name: ControlTrace copies the session's own name back.
        var buffer = new byte[sizeof(EventTraceProperties) + (Math.Max(name.Length, 128) + 1) * sizeof(char)];
        fixed (byte* start = buffer)
        {
            var properties = (EventTraceProperties*)start;
            properties->BufferLength = (uint)buffer.Length;
            properties->Flags = EventTraceProperties.TracedGuidFlag;
            properties->ClientContext = 1; // timestamps from the performance counter
            properties->BufferSize = BufferSizeKb;
            properties->MinimumBuffers = MinimumBuffers;
            properties->MaximumBuffers = MaximumBuffers;
            properties->LogFileMode = Advapi32.RealTimeMode;
            properties->FlushTimer = 1;
            properties->LoggerNameOffset = (uint)sizeof(EventTraceProperties);
        }

        return buffer;
    }

    /// <summary>Reads a session, or in a test a log file.</summary>
    internal sealed class Consumer(EtwEventHandler handler) : IEtwConsumer
    {
        private const ulong Invalid = ulong.MaxValue;

        private GCHandle _self;
        private ulong _trace = Invalid;

        public int Open(string sessionName) => Open(sessionName, null);

        internal int Open(string? sessionName, string? logFile)
        {
            _self = GCHandle.Alloc(this);
            fixed (char* session = sessionName)
            fixed (char* file = logFile)
            {
                var log = new EventTraceLogFile
                {
                    LoggerName = session,
                    LogFileName = file,
                    ProcessTraceMode = Advapi32.EventRecordMode | Advapi32.RawTimestampMode
                        | (logFile is null ? Advapi32.RealTimeMode : 0),
                    EventRecordCallback = &OnEvent,
                    Context = GCHandle.ToIntPtr(_self),
                };
                _trace = Advapi32.OpenTrace(&log);
            }

            return _trace == Invalid ? Marshal.GetLastPInvokeError() : 0;
        }

        public int Process()
        {
            ulong trace = _trace;
            return (int)Advapi32.ProcessTrace(&trace, 1, null, null);
        }

        public void Dispose()
        {
            if (_trace != Invalid)
            {
                _ = Advapi32.CloseTrace(_trace);
                _trace = Invalid;
            }

            if (_self.IsAllocated)
            {
                _self.Free();
            }
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static void OnEvent(EventRecord* record)
        {
            // An exception must not reach the caller, which is native code.
            try
            {
                if (GCHandle.FromIntPtr(record->UserContext).Target is Consumer consumer)
                {
                    consumer.Deliver(record);
                }
            }
            catch (Exception exception)
            {
                System.Diagnostics.Debug.WriteLine(exception);
            }
        }

        private void Deliver(EventRecord* record) => handler(new EtwEvent
        {
            Provider = record->ProviderId,
            Id = record->Id,
            ProcessId = (int)record->ProcessId,
            Timestamp = record->Timestamp,
            PointerSize = (record->HeaderFlags & EventRecord.Header32Bit) != 0 ? 4 : 8,
            Payload = new ReadOnlySpan<byte>(record->UserData, record->UserDataLength),
        });
    }
}
