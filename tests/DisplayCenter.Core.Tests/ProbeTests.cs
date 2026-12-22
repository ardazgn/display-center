using DisplayCenter.Core.Discovery;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Safety;
using DisplayCenter.Core.Sessions;
using DisplayCenter.Core.Simulation;
using DisplayCenter.Probe;

namespace DisplayCenter.Core.Tests;

/// <summary>The probe's commands, run against simulated monitors only.</summary>
public sealed class ProbeTests : IDisposable
{
    private const string Serial = "SECRET-SERIAL";

    private readonly SimulatedMonitor _monitor = Samples.Asus();
    private readonly StringWriter _output = new();
    private readonly FakeClock _clock = new();
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"dc-probe-{Guid.NewGuid():N}.json");
    private string _input = "";
    private WriteGuardOptions _guard = new();

    public void Dispose()
    {
        File.Delete(_file);
        _output.Dispose();
    }

    [Theory]
    [InlineData("--set", "brightness", "5")]
    [InlineData("--set", "input", "5", "--monitor", "1")]
    [InlineData("--set", "brightness", "-5", "--monitor", "1")]
    [InlineData("--set", "brightness", "--monitor", "1")]
    [InlineData("--monitor", "0")]
    [InlineData("--watch", "--backup", "x")]
    [InlineData("--backup")]
    [InlineData("--frobnicate")]
    public void Bad_command_lines_are_rejected(params string[] args) =>
        Assert.False(ProbeOptions.TryParse(args, out _, out _));

    [Fact]
    public void A_command_line_is_parsed()
    {
        Assert.True(ProbeOptions.TryParse(["--demo", "--set", "contrast", "55", "--monitor", "2"], out var options, out _));

        Assert.Equal(new ProbeOptions(ProbeCommand.Set, 2, true, null, Vcp.Contrast, 55), options);
    }

    [Fact]
    public void The_list_shows_every_code_and_writes_json_without_identity()
    {
        Assert.Equal(0, Run(new(ProbeCommand.List, FilePath: _file)));

        string text = _output.ToString();
        Assert.Contains("0x10  yes     70 (0x0046)     100 (0x0064)    brightness", text, StringComparison.Ordinal);
        Assert.Contains("asus.overdrive", text, StringComparison.Ordinal); // a catalog code, not advertised here
        Assert.Contains("unsupported", text, StringComparison.Ordinal);
        Assert.Empty(_monitor.Writes);
        string json = File.ReadAllText(_file);
        Assert.Contains("\"0x10\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain(Serial, json + text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_silent_monitor_is_a_failure()
    {
        _monitor.FailNextCalls(int.MaxValue);

        Assert.Equal(1, Run(new(ProbeCommand.List)));
    }

    [Fact]
    public void A_monitor_number_out_of_range_is_a_failure() =>
        Assert.Equal(1, Run(new(ProbeCommand.List, Monitor: 3)));

    [Fact]
    public void Watch_reports_what_changed_between_presses()
    {
        _input = "\nq\n";
        int reads = 0;
        _monitor.OnCall = call =>
        {
            // The second read of the brightness belongs to the comparison.
            if (call.Code == Vcp.Brightness && ++reads == 2)
            {
                _monitor.SetValue(Vcp.Brightness, 33, 100);
            }
        };

        Assert.Equal(0, Run(new(ProbeCommand.Watch)));

        Assert.Contains("0x10 brightness: 70 (0x0046) max 100 -> 33 (0x0021) max 100", _output.ToString(), StringComparison.Ordinal);
        Assert.Contains("1 changed", _output.ToString(), StringComparison.Ordinal);
        Assert.Empty(_monitor.Writes);
    }

    [Fact]
    public void Backup_holds_safe_settings_and_restore_writes_only_brightness_and_contrast()
    {
        Assert.Equal(0, Run(new(ProbeCommand.Backup, FilePath: _file)));
        var settings = BackupFile.Load(_file).Monitors.Single().Settings;
        Assert.Contains(settings, s => s.Code == Vcp.Brightness && s.Value == 70);
        Assert.Contains(settings, s => s.Code == Vcp.ColorPreset);
        Assert.DoesNotContain(settings, s => s.Code == Vcp.InputSource);
        Assert.DoesNotContain(Serial, File.ReadAllText(_file), StringComparison.Ordinal);
        Assert.Empty(_monitor.Writes);

        _monitor.SetValue(Vcp.Brightness, 10, 100);
        _monitor.SetValue(Vcp.Sharpness, 10, 100);

        Assert.Equal(0, Run(new(ProbeCommand.Restore, FilePath: _file)));

        var write = Assert.Single(_monitor.Writes);
        Assert.Equal((Vcp.Brightness, 70u), (write.Code, write.Value));
    }

    [Fact]
    public void Restore_leaves_a_monitor_alone_that_is_not_in_the_backup()
    {
        Run(new(ProbeCommand.Backup, FilePath: _file));
        _monitor.SetValue(Vcp.Brightness, 10, 100);

        Assert.Equal(1, Run(new(ProbeCommand.Restore, FilePath: _file), "another unit"));

        Assert.Empty(_monitor.Writes);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    public void Restore_rejects_a_file_that_is_no_backup(string content)
    {
        File.WriteAllText(_file, content);

        Assert.Equal(1, Run(new(ProbeCommand.Restore, FilePath: _file)));
    }

    [Fact]
    public void A_write_test_restores_the_original_and_passes()
    {
        Assert.Equal(0, Run(Set(40)));

        Assert.Equal([40u, 70u], _monitor.Writes.Select(w => w.Value));
        Assert.Equal(70u, _monitor.CurrentValue(Vcp.Brightness));
        Assert.Contains("original brightness: 70", _output.ToString(), StringComparison.Ordinal);
        Assert.Contains("PASS", _output.ToString(), StringComparison.Ordinal);
        Assert.Contains(TimeSpan.FromSeconds(3), _clock.Delays);
    }

    [Theory]
    [InlineData(101)]
    [InlineData(70)]
    public void A_pointless_or_out_of_range_test_writes_nothing(uint value)
    {
        Assert.Equal(1, Run(Set(value)));

        Assert.Empty(_monitor.Writes);
    }

    [Fact]
    public void A_dry_run_does_not_test()
    {
        _guard = new() { DryRun = true };

        Assert.Equal(1, Run(Set(40)));

        Assert.Empty(_monitor.Writes);
    }

    [Fact]
    public void A_write_without_effect_fails_and_still_restores()
    {
        _monitor.IgnoreWrites(Vcp.Brightness);

        Assert.Equal(1, Run(Set(40)));

        Assert.Equal([40u, 70u], _monitor.Writes.Select(w => w.Value));
        Assert.DoesNotContain("PASS", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Interrupting_restores_the_original()
    {
        using var cancellation = new CancellationTokenSource();
        _monitor.OnCall = call =>
        {
            if (call.Operation == SimulatedOperation.Write)
            {
                cancellation.Cancel();
            }
        };

        Assert.Equal(1, Run(Set(40), token: cancellation.Token));

        Assert.Equal(70u, _monitor.CurrentValue(Vcp.Brightness));
        Assert.DoesNotContain(TimeSpan.FromSeconds(3), _clock.Delays);
    }

    [Fact]
    public void Even_an_unexpected_failure_restores_the_original()
    {
        bool thrown = false;
        _monitor.OnCall = call =>
        {
            if (!thrown && call.Operation == SimulatedOperation.Read && _monitor.Writes.Count == 1)
            {
                thrown = true;
                throw new NotImplementedException();
            }
        };

        Assert.Throws<NotImplementedException>(() => Run(Set(40)));

        Assert.Equal([40u, 70u], _monitor.Writes.Select(w => w.Value));
    }

    [Fact]
    public void A_failed_restore_says_what_to_set_by_hand()
    {
        _monitor.OnCall = call =>
        {
            if (call.Operation == SimulatedOperation.Write && _monitor.Writes.Count == 1)
            {
                _monitor.FailNextCalls(int.MaxValue);
            }
        };

        Assert.Equal(1, Run(Set(40)));

        Assert.Contains("Set it back to 70", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Demo_monitors_work()
    {
        var app = new ProbeApp(DemoMonitors.Create(), TextReader.Null, _output, _clock, _guard);

        Assert.Equal(0, app.Run(new(ProbeCommand.List)));
        Assert.Equal(0, app.Run(new(ProbeCommand.Set, Monitor: 2, Code: Vcp.Contrast, Value: 20)));
    }

    private static ProbeOptions Set(uint value) => new(ProbeCommand.Set, Monitor: 1, Code: Vcp.Brightness, Value: value);

    private int Run(ProbeOptions options, string instance = Serial, CancellationToken token = default)
    {
        DetectedMonitor[] monitors = [new(new MonitorId("AUS27EA", instance), _monitor.Open)];
        var app = new ProbeApp(() => monitors, new StringReader(_input), _output, _clock, _guard);
        return app.Run(options, token);
    }
}
