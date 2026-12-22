using DisplayCenter.Core.Ddc;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Sessions;
using DisplayCenter.Core.Simulation;
using DisplayCenter.Core.Timing;

namespace DisplayCenter.Core.Tests;

/// <summary>Virtual time: delays return at once, advance the clock and are recorded.</summary>
internal sealed class FakeClock : IClock
{
    private readonly object _gate = new();
    private readonly List<TimeSpan> _delays = [];
    private long _now;

    public IReadOnlyList<TimeSpan> Delays
    {
        get
        {
            lock (_gate)
            {
                return [.. _delays];
            }
        }
    }

    public long GetTimestamp()
    {
        lock (_gate)
        {
            return _now;
        }
    }

    public TimeSpan GetElapsedTime(long startingTimestamp) => TimeSpan.FromTicks(GetTimestamp() - startingTimestamp);

    public bool Delay(TimeSpan duration, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return false;
        }

        lock (_gate)
        {
            _delays.Add(duration);
            _now += duration.Ticks;
        }

        return true;
    }
}

/// <summary>Holds the DDC thread inside the first call that matches, until released.</summary>
internal sealed class Gate : IDisposable
{
    private readonly ManualResetEventSlim _entered = new();
    private readonly ManualResetEventSlim _release = new();
    private int _used;

    public Gate(SimulatedMonitor monitor, Func<SimulatedCall, bool> match)
    {
        monitor.OnCall = call =>
        {
            if (match(call) && Interlocked.Exchange(ref _used, 1) == 0)
            {
                _entered.Set();
                _release.Wait(TimeSpan.FromSeconds(30));
            }
        };
    }

    public void WaitUntilHeld() => Assert.True(_entered.Wait(TimeSpan.FromSeconds(10)), "The call never happened.");

    public void Release() => _release.Set();

    public void Dispose() => _release.Set();
}

internal static class Samples
{
    /// <summary>Raw string read from a ROG PG32UCWM; the elided lists of the notes are omitted.</summary>
    public const string Pg32Ucwm =
        "(prot(monitor)type(LCD)model(PG32UCWM)cmds(01 02 03 07 0C E3 F3)vcp(02 04 05 08 10 12 14(03 04 05 06 07 08 09 0B) " +
        "16 18 1A 47 52 59 5A 5B 5C 5D 5E 5F(0001) 60(0F 11 12 1A) 61(01 02 03) 62 72(5000 6400 7800 8C00 A000) 87 8A 8D(01 02) " +
        "A8 AC AE B2 B6 C0 C5(00 01) C6 C8 CC D1(00 01 02 03) D6(01 05) DC(0000 0100 0200 01 02 04 05 06 07 08 09 0A) DF " +
        "E1(00 01) E2(0000 0100 0200 01 02 03 04 05 06 07) E3(00 07 08 09 0A 0B 0C 0D 0E 0F) E4(00 01 02 03 04 05) E5(00 01 02 03 04) " +
        "E6 E7(00 01) E8(01 02 03 04 05 06 07 08) E9 EA(00 01 02) EB(00 01 02 03 04 05 06 07 08 0A 0B 0D 0E 0F) EC(01 FF) " +
        "ED(0500 0A00 0F00 00 01 02 03 FF) EE(00 01) EF F2 F3(02 03 04) F4(00 01 02 03 04 05) F5 F6 F7 " +
        "F8(00 02 04 08) F9 FA(01 02 03 04) FB FC(089F) FD(6979) FF)mswhql(1)mccs_ver(2.2)asset_eep(40))";

    /// <summary>A plain office monitor (synthetic).</summary>
    public const string Office =
        "(prot(monitor)type(lcd)model(P2419H)cmds(01 02 03 07 0C E3 F3)vcp(02 04 05 08 10 12 14(05 06 08 0B) 16 18 1A " +
        "52 60(0F 11) AA(01 02 04) AC AE B2 B6 C6 C8 C9 D6(01 04 05) DC(00 03 05) DF E0 E5 FD)mccs_ver(2.1)mswhql(1))";

    public static Dictionary<byte, VcpReply> Values() => new()
    {
        [Vcp.Brightness] = new(70, 100),
        [Vcp.Contrast] = new(80, 100),
        [Vcp.ColorPreset] = new(0x0B, 0x0B),
        [Vcp.RedGain] = new(100, 100),
        [Vcp.GreenGain] = new(100, 100),
        [Vcp.BlueGain] = new(100, 100),
        [Vcp.Saturation] = new(100, 100),
        [Vcp.InputSource] = new(0x0F, 0),
        [Vcp.AudioVolume] = new(30, 100),
        [Vcp.AudioMute] = new(2, 0),
        [Vcp.Sharpness] = new(50, 100),
        [Vcp.Gamma] = new(0x7800, 0xA000),
        [Vcp.DisplayMode] = new(0x0104, 0x0A),
        [Vcp.AsusBlueLight] = new(0, 4),
        [Vcp.AsusShadowBoost] = new(0, 4),
        [Vcp.AsusElmb] = new(0, 1),
        [Vcp.AsusCrosshair] = new(0, 15),
        [Vcp.AsusTimer] = new(0, 5),
        [Vcp.AsusFpsCounter] = new(0, 2),
    };

    public static SimulatedMonitor Asus() => new(Pg32Ucwm, Values());

    /// <summary>Options that let unverified ASUS features be written.</summary>
    public static MonitorSessionOptions Experimental() => new() { Clock = new FakeClock(), AllowUnverified = true };

    public static MonitorSession Session(
        SimulatedMonitor monitor,
        string model = "AUS27EA",
        MonitorSessionOptions? options = null) =>
        new(new MonitorId(model, "1"), monitor.Open, options ?? new MonitorSessionOptions { Clock = new FakeClock() });

    /// <summary>Fails the test instead of hanging the run.</summary>
    public static Task<T> Soon<T>(this Task<T> task) => task.WaitAsync(TimeSpan.FromSeconds(20));

    public static Task Soon(this Task task) => task.WaitAsync(TimeSpan.FromSeconds(20));
}
