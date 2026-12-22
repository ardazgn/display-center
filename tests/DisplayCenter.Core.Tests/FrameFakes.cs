using System.Buffers.Binary;
using DisplayCenter.Core.Frames;

namespace DisplayCenter.Core.Tests;

/// <summary>A trace session that exists only in memory. Events are delivered by the test.</summary>
internal sealed class FakeEtw : IEtwApi
{
    private readonly object _gate = new();

    public List<string> Calls { get; } = [];

    public int StartError { get; set; }

    /// <summary>A session of the same name is already there, as after a crash.</summary>
    public bool LeftOver { get; set; }

    public int EnableError { get; set; }

    public int OpenError { get; set; }

    public bool Claimed { get; set; }

    public bool SessionExists { get; private set; }

    public List<(Guid Provider, ulong Keywords, ushort[] Ids)> Enabled { get; } = [];

    public FakeConsumer? Consumer { get; private set; }

    public int Flushes;

    public int StartSession(string name, out ulong session)
    {
        Record("start");
        session = 7;
        if (LeftOver || SessionExists)
        {
            return 183;
        }

        SessionExists = StartError == 0;
        return StartError;
    }

    public int EnableProvider(ulong session, Guid provider, ulong keywords, ReadOnlySpan<ushort> eventIds)
    {
        Record("enable");
        Enabled.Add((provider, keywords, eventIds.ToArray()));
        return EnableError;
    }

    public int Flush(ulong session)
    {
        Interlocked.Increment(ref Flushes);
        return 0;
    }

    public int StopSession(string name)
    {
        Record("stop");
        LeftOver = false;
        SessionExists = false;
        Consumer?.End(0);
        return 0;
    }

    public IEtwConsumer? Open(string name, EtwEventHandler handler, out int error)
    {
        Record("open");
        error = OpenError;
        return error == 0 ? Consumer = new FakeConsumer(handler) : null;
    }

    public IDisposable? Claim(string name)
    {
        if (Claimed)
        {
            return null;
        }

        Claimed = true;
        return new Release(() => Claimed = false);
    }

    private void Record(string call)
    {
        lock (_gate)
        {
            Calls.Add(call);
        }
    }

    private sealed class Release(Action release) : IDisposable
    {
        public void Dispose() => release();
    }
}

internal sealed class FakeConsumer(EtwEventHandler handler) : IEtwConsumer
{
    private readonly ManualResetEventSlim _ended = new();
    private int _result;

    public bool Disposed { get; private set; }

    public void Emit(Guid provider, ushort id, int processId, long timestamp, ulong swapChain, uint flags = 0)
    {
        byte[] payload = new byte[24];
        BinaryPrimitives.WriteUInt64LittleEndian(payload, swapChain);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(8), flags);
        handler(new EtwEvent
        {
            Provider = provider,
            Id = id,
            ProcessId = processId,
            Timestamp = timestamp,
            PointerSize = 8,
            Payload = payload,
        });
    }

    public void End(int result)
    {
        if (!_ended.IsSet)
        {
            _result = result;
            _ended.Set();
        }
    }

    public int Process()
    {
        _ended.Wait();
        return _result;
    }

    public void Dispose() => Disposed = true;
}

internal sealed class FakeWindows : IForegroundWindows
{
    public ForegroundWindow? Window { get; set; }

    public ForegroundWindow? GetForeground() => Window;

    public static ForegroundWindow Of(
        int processId, string name = "game", string windowClass = "Game", bool covers = true, bool titleBar = false) =>
        new(processId, name, windowClass, covers, titleBar);
}

internal sealed class FakeGroups(bool admin, bool enabled, bool? listed) : IAccountGroups
{
    public bool IsEnabledInToken(string groupSid) =>
        groupSid == FrameAccess.PerformanceLogUsersSid ? enabled : admin;

    public bool? ListsUser(string groupSid) => listed;
}
