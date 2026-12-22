using System.Runtime.InteropServices;
using DisplayCenter.Core.Frames;
using DisplayCenter.Core.Discovery;
using DisplayCenter.Core.Safety;
using DisplayCenter.Core.Timing;
using DisplayCenter.Probe;

if (!ProbeOptions.TryParse(args, out var options, out string? error))
{
    Console.Error.WriteLine(error);
    Console.Error.WriteLine(ProbeOptions.Usage);
    return 2;
}

if (options.Command == ProbeCommand.Help)
{
    Console.WriteLine(ProbeOptions.Usage);
    return 0;
}

using var interrupted = new CancellationTokenSource();
using var finished = new ManualResetEventSlim();
var registrations = new List<PosixSignalRegistration>();

// A test write must be undone, and a trace session stopped, before the process goes away, however it is
// asked to leave.
if (options.Command is ProbeCommand.Set or ProbeCommand.Fps)
{
    Console.CancelKeyPress += (_, e) =>
    {
        e.Cancel = true;
        interrupted.Cancel();
    };

    // Closing the console window or logging off: Windows ends the process when the handler returns.
    foreach (var signal in new[] { PosixSignal.SIGHUP, PosixSignal.SIGTERM })
    {
        registrations.Add(PosixSignalRegistration.Create(signal, context =>
        {
            context.Cancel = true;
            interrupted.Cancel();
            finished.Wait(TimeSpan.FromSeconds(4));
        }));
    }
}

Func<IReadOnlyList<DetectedMonitor>> discover = options.Demo
    ? DemoMonitors.Create()
    : new MonitorEnumerator().Enumerate;

try
{
    if (options.Command == ProbeCommand.Fps)
    {
        using var monitor = FrameRateMonitor.CreateForCurrentProcess();
        var command = new FpsCommand(monitor, FrameAccess.Check, Console.Out, SystemClock.Instance);
        return command.Run(options.Value, interrupted.Token);
    }

    var app = new ProbeApp(
        discover,
        Console.In,
        Console.Out,
        SystemClock.Instance,
        WriteGuardOptions.FromEnvironment(w => Console.WriteLine($"dry run: VCP 0x{w.Code:X2} = {w.Value} not sent")));
    return app.Run(options, interrupted.Token);
}
finally
{
    finished.Set();
    registrations.ForEach(r => r.Dispose());
}
