using DisplayCenter.Core.Ddc;
using DisplayCenter.Core.Timing;

namespace DisplayCenter.Core.Simulation;

public enum SimulatedOperation
{
    Read,
    Write,
    Capabilities,
}

public sealed record SimulatedCall(SimulatedOperation Operation, byte Code, uint Value);

/// <summary>
/// An in-memory monitor with fault injection, for tests and demo mode. It applies no write policy of its own,
/// so that tests see exactly what reached the "hardware". Thread safe.
/// </summary>
public sealed class SimulatedMonitor
{
    private readonly object _gate = new();
    private readonly Dictionary<byte, VcpReply> _values = [];
    private readonly HashSet<byte> _locked = [];
    private readonly HashSet<byte> _ignored = [];
    private readonly Dictionary<byte, int> _slow = [];
    private readonly Dictionary<byte, (uint Value, int ReadsLeft)> _delayed = [];
    private readonly List<SimulatedCall> _writes = [];
    private readonly List<ModeBank> _banks = [];
    private readonly Dictionary<byte, (byte Code, uint[] Values)> _conditions = [];
    private (byte Code, uint[] Values, IClock Clock, TimeSpan After)? _fallBack;
    private (uint Previous, long Since)? _away;
    private int _generation;
    private int _failuresLeft;
    private int _calls;

    /// <param name="capabilities">The capabilities string to report.</param>
    /// <param name="values">Initial registers. Reading a code without a value reports it as unsupported.</param>
    public SimulatedMonitor(string capabilities, IReadOnlyDictionary<byte, VcpReply>? values = null)
    {
        CapabilitiesString = capabilities;
        foreach (var (code, value) in values ?? new Dictionary<byte, VcpReply>())
        {
            _values[code] = value;
        }
    }

    public string CapabilitiesString { get; }

    public TimeSpan Latency { get; set; }

    public bool CapabilitiesUnreadable { get; set; }

    /// <summary>Runs before each call takes effect, on the calling thread. Tests use it to hold a call.</summary>
    public Action<SimulatedCall>? OnCall { get; set; }

    /// <summary>Every write that reached the monitor, including ignored ones.</summary>
    public IReadOnlyList<SimulatedCall> Writes
    {
        get
        {
            lock (_gate)
            {
                return [.. _writes];
            }
        }
    }

    /// <summary>Number of calls attempted, including failed ones.</summary>
    public int CallCount => Volatile.Read(ref _calls);

    /// <summary>Opens a new handle. Disposing it does not affect the monitor.</summary>
    public IDdcChannel Open()
    {
        lock (_gate)
        {
            return new Handle(this, _generation);
        }
    }

    public void SetValue(byte code, uint current, uint maximum)
    {
        lock (_gate)
        {
            _values[code] = new VcpReply(current, maximum);
        }
    }

    public uint CurrentValue(byte code)
    {
        lock (_gate)
        {
            return _values[code].Current;
        }
    }

    /// <summary>The next <paramref name="count"/> calls fail.</summary>
    public void FailNextCalls(int count)
    {
        lock (_gate)
        {
            _failuresLeft = count;
        }
    }

    /// <summary>All handles opened so far stop working, as after a display re-enumeration.</summary>
    public void InvalidateHandles()
    {
        lock (_gate)
        {
            _generation++;
        }
    }

    /// <summary>The register reports the ASUS "locked" reply (0xFE, maximum 0) until unlocked.</summary>
    public void Lock(byte code)
    {
        lock (_gate)
        {
            _locked.Add(code);
        }
    }

    public void Unlock(byte code)
    {
        lock (_gate)
        {
            _locked.Remove(code);
        }
    }

    /// <summary>Writes to the code are accepted and have no effect.</summary>
    public void IgnoreWrites(byte code)
    {
        lock (_gate)
        {
            _ignored.Add(code);
        }
    }

    /// <summary>
    /// Writing one of <paramref name="values"/> takes effect, and once <paramref name="after"/> has passed the
    /// register is back at what it was before, like a monitor that finds no signal on the input it was sent to.
    /// </summary>
    public void FallsBack(byte code, IClock clock, TimeSpan after, params uint[] values)
    {
        lock (_gate)
        {
            _fallBack = (code, values, clock, after);
        }
    }

    /// <summary>A written value shows up only after this many reads, like a slow mode switch.</summary>
    public void ApplyWritesAfterReads(byte code, int reads)
    {
        lock (_gate)
        {
            _slow[code] = reads;
        }
    }

    /// <summary>
    /// The monitor keeps separate values of <paramref name="codes"/> for every value of the low byte of
    /// <paramref name="modeCode"/>, as real monitors do for picture modes. A mode not seen before starts with
    /// the values in effect when it is entered.
    /// </summary>
    public void RememberPerMode(byte modeCode, params byte[] codes)
    {
        lock (_gate)
        {
            _banks.Add(new ModeBank(modeCode, codes));
        }
    }

    /// <summary>Presets what a mode will bring with it. Needs <see cref="RememberPerMode"/> first.</summary>
    public void SetStoredValue(byte modeCode, uint mode, byte code, uint current, uint maximum)
    {
        lock (_gate)
        {
            _banks.Single(b => b.ModeCode == modeCode && b.Codes.Contains(code))
                .Stored[(mode, code)] = new VcpReply(current, maximum);
        }
    }

    /// <summary>
    /// Writes to <paramref name="code"/> have no effect unless <paramref name="conditionCode"/> currently holds
    /// one of <paramref name="values"/>, like RGB gains outside a user color preset.
    /// </summary>
    public void WritableOnlyWhen(byte code, byte conditionCode, params uint[] values)
    {
        lock (_gate)
        {
            _conditions[code] = (conditionCode, values);
        }
    }

    private T Call<T>(int generation, SimulatedCall call, Func<T> body)
    {
        Interlocked.Increment(ref _calls);
        OnCall?.Invoke(call);
        if (Latency > TimeSpan.Zero)
        {
            Thread.Sleep(Latency);
        }

        lock (_gate)
        {
            if (generation != _generation)
            {
                throw new DdcException("Stale monitor handle.");
            }

            if (_failuresLeft > 0)
            {
                _failuresLeft--;
                throw new DdcException("Transient failure.");
            }

            return body();
        }
    }

    private VcpReply Read(byte code)
    {
        if (_fallBack is { } fallBack && fallBack.Code == code && _away is { } away
            && fallBack.Clock.GetElapsedTime(away.Since) >= fallBack.After)
        {
            Apply(code, away.Previous);
            _away = null;
        }

        if (_delayed.TryGetValue(code, out var delayed))
        {
            if (delayed.ReadsLeft == 0)
            {
                Apply(code, delayed.Value);
                _delayed.Remove(code);
            }
            else
            {
                _delayed[code] = (delayed.Value, delayed.ReadsLeft - 1);
            }
        }

        if (_locked.Contains(code))
        {
            return new VcpReply(Features.Vcp.AsusLockedValue, 0);
        }

        return _values.TryGetValue(code, out var reply)
            ? reply
            : throw new VcpNotSupportedException(code);
    }

    private void Write(byte code, uint value)
    {
        _writes.Add(new SimulatedCall(SimulatedOperation.Write, code, value));
        if (_ignored.Contains(code) || _locked.Contains(code) || !ConditionMet(code))
        {
            return;
        }

        if (_fallBack is { } fallBack && fallBack.Code == code)
        {
            // Sent on to another input without a signal, it still returns to the one that had one.
            _away = fallBack.Values.Contains(value)
                ? (_away?.Previous ?? _values[code].Current, fallBack.Clock.GetTimestamp())
                : null;
        }

        if (_slow.TryGetValue(code, out int reads))
        {
            _delayed[code] = (value, reads);
        }
        else
        {
            Apply(code, value);
        }
    }

    private bool ConditionMet(byte code) =>
        !_conditions.TryGetValue(code, out var condition)
        || (_values.TryGetValue(condition.Code, out var reply) && condition.Values.Contains(reply.Current & 0xFF));

    private void Apply(byte code, uint value)
    {
        bool known = _values.TryGetValue(code, out var old);
        _values[code] = new VcpReply(value, known ? old.Maximum : 0);

        uint from = old.Current & 0xFF;
        uint to = value & 0xFF;
        if (!known || from == to)
        {
            return;
        }

        foreach (var bank in _banks.Where(b => b.ModeCode == code))
        {
            foreach (byte stored in bank.Codes)
            {
                if (_values.TryGetValue(stored, out var current))
                {
                    bank.Stored[(from, stored)] = current;
                }

                if (bank.Stored.TryGetValue((to, stored), out var next))
                {
                    _values[stored] = next;
                }
            }
        }
    }

    private sealed class ModeBank(byte modeCode, byte[] codes)
    {
        public byte ModeCode { get; } = modeCode;

        public byte[] Codes { get; } = codes;

        public Dictionary<(uint Mode, byte Code), VcpReply> Stored { get; } = [];
    }

    private sealed class Handle(SimulatedMonitor monitor, int generation) : IDdcChannel
    {
        private bool _disposed;

        public VcpReply Get(byte code)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return monitor.Call(generation, new(SimulatedOperation.Read, code, 0), () => monitor.Read(code));
        }

        public void Set(byte code, uint value)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            monitor.Call(generation, new(SimulatedOperation.Write, code, value), () =>
            {
                monitor.Write(code, value);
                return true;
            });
        }

        public string GetCapabilities()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return monitor.Call(generation, new(SimulatedOperation.Capabilities, 0, 0), () =>
                monitor.CapabilitiesUnreadable
                    ? throw new DdcException("Capabilities request failed.")
                    : monitor.CapabilitiesString);
        }

        public void Dispose() => _disposed = true;
    }
}
