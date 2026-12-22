using System.Globalization;
using DisplayCenter.Core.Frames;
using DisplayCenter.Core.Timing;

namespace DisplayCenter.Probe;

/// <summary>
/// --fps: once a second, the frame rate of the foreground program. Read only. Exit code 0 means the
/// session ran; it does not mean that anything was measured.
/// </summary>
public sealed class FpsCommand(
    FrameRateMonitor monitor,
    Func<FrameAccessStatus> access,
    TextWriter output,
    IClock clock)
{
    private const int PollsPerSecond = 4;

    public int Run(uint seconds, CancellationToken cancellationToken = default)
    {
        var status = monitor.Start();
        if (status.State != FrameSourceState.Running)
        {
            Explain(status);
            return 1;
        }

        try
        {
            output.WriteLine("Measuring the foreground program (DXGI and Direct3D 9 only). Press Ctrl+C to stop.");
            var interval = TimeSpan.FromSeconds(1.0 / PollsPerSecond);
            for (long poll = 1; seconds == 0 || poll <= (long)seconds * PollsPerSecond; poll++)
            {
                // Polled more often than printed, so that a change of program is noticed in time.
                if (!clock.Delay(interval, cancellationToken))
                {
                    break;
                }

                var reading = monitor.Poll();
                if (reading.Source.State != FrameSourceState.Running)
                {
                    Explain(reading.Source);
                    return 1;
                }

                if (poll % PollsPerSecond == 0)
                {
                    output.WriteLine(Line(reading));
                }
            }

            return 0;
        }
        finally
        {
            monitor.Stop();
        }
    }

    private static string Line(FrameRateReading reading)
    {
        if (reading.Target is not { } target)
        {
            return "Waiting for a program in the foreground.";
        }

        string name = string.Create(
            CultureInfo.InvariantCulture,
            $"{target.ProcessName ?? "unknown"} ({target.ProcessId}){(target.LooksFullScreen ? ", full screen" : "")}{(target.IsForeground ? "" : ", behind")}");
        var frames = reading.Frames;
        if (!frames.HasData)
        {
            return $"{name}: no data";
        }

        string low = frames.OnePercentLowFps is { } value
            ? value.ToString("F1", CultureInfo.InvariantCulture)
            : "-";
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{name}: {frames.Fps:F1} FPS, {frames.FrameTimeMs:F2} ms, 1% low {low}");
    }

    private void Explain(FrameSourceStatus status)
    {
        if (status.State == FrameSourceState.NoPermission)
        {
            output.WriteLine($"No permission to read frame events (Windows error {status.ErrorCode}).");
            var account = access();
            if (account.ExpectedToWork)
            {
                output.WriteLine("This process has the group that should allow it, but Windows refused anyway.");
                return;
            }

            output.WriteLine(
                "Windows allows this only to administrators and to members of the \"Performance Log Users\" group "
                + $"({FrameAccess.PerformanceLogUsersSid}).");
            output.WriteLine(account.AccountMembership switch
            {
                GroupMembership.Member => "This account is in the group: sign out of Windows and sign in again.",
                GroupMembership.NotMember =>
                    "This account is not listed in the group. Either an administrator adds it (then sign out and "
                    + "in again), or run this from an administrator prompt.",
                _ => "Whether this account is in the group could not be read.",
            });
            return;
        }

        output.WriteLine(status.ErrorCode == 183
            ? "Another copy on this PC is already measuring frames."
            : $"Reading frame events failed (Windows error {status.ErrorCode}).");
    }
}
