using DisplayCenter.Core.Frames;
using DisplayCenter.Probe;

namespace DisplayCenter.Core.Tests;

/// <summary>The probe's --fps command, on a fake session.</summary>
public sealed class FrameProbeTests : IDisposable
{
    private readonly FakeEtw _etw = new();
    private readonly EtwFrameSource _source;

    public FrameProbeTests() => _source = new EtwFrameSource(_etw);

    public void Dispose() => _source.Dispose();

    [Theory]
    [InlineData(true, "sign out of Windows and sign in again")]
    [InlineData(false, "not listed in the group")]
    public void The_probe_explains_missing_permission(bool listed, string expected)
    {
        _etw.StartError = 5;
        using var output = new StringWriter();

        Assert.Equal(1, Fps(output, listed).Run(5));

        Assert.Contains("No permission", output.ToString(), StringComparison.Ordinal);
        Assert.Contains(expected, output.ToString(), StringComparison.Ordinal);
        Assert.Contains("S-1-5-32-559", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void The_probe_prints_a_line_a_second_and_stops_the_session()
    {
        using var output = new StringWriter();

        Assert.Equal(0, Fps(output, listed: true).Run(3));

        Assert.Equal(3, output.ToString().Split("game (1), full screen: no data").Length - 1);
        Assert.False(_etw.SessionExists);
    }

    [Theory]
    [InlineData(true, 0u, "--fps")]
    [InlineData(true, 5u, "--fps", "5")]
    [InlineData(false, 0u, "--fps", "0")]
    [InlineData(false, 0u, "--fps", "x")]
    public void The_fps_command_line_is_parsed(bool valid, uint seconds, params string[] args)
    {
        Assert.Equal(valid, ProbeOptions.TryParse(args, out var options, out _));
        if (valid)
        {
            Assert.Equal(new ProbeOptions(ProbeCommand.Fps, Value: seconds), options);
        }
    }

    private FpsCommand Fps(TextWriter output, bool listed)
    {
        var clock = new FakeClock();
        var windows = new FakeWindows { Window = FakeWindows.Of(1) };
        var monitor = new FrameRateMonitor(_source, windows, 99, clock, Time.PerSecond);
        return new FpsCommand(monitor, () => FrameAccess.Check(new FakeGroups(false, false, listed)), output, clock);
    }
}
