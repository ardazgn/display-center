using System.Globalization;
using System.Text.Json;
using DisplayCenter.Core.Capabilities;
using DisplayCenter.Core.Ddc;
using DisplayCenter.Core.Discovery;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Safety;
using DisplayCenter.Core.Sessions;
using DisplayCenter.Core.Timing;

namespace DisplayCenter.Probe;

/// <summary>
/// The probe's commands. Every monitor is reached through <see cref="DetectedMonitor.OpenChannel"/>, so the
/// write policy applies to everything here. Exit code 0 means success.
/// </summary>
public sealed class ProbeApp(
    Func<IReadOnlyList<DetectedMonitor>> discover,
    TextReader input,
    TextWriter output,
    IClock clock,
    WriteGuardOptions guard)
{
    private const int Success = 0;
    private const int Failure = 1;
    private const int RestoreAttempts = 3;

    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan Hold = TimeSpan.FromSeconds(3);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public int Run(ProbeOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        var all = discover();
        if (all.Count == 0)
        {
            output.WriteLine("No monitors found.");
            return Failure;
        }

        var numbered = all.Select((monitor, index) => (Number: index + 1, Monitor: monitor)).ToList();
        if (options.Monitor is { } wanted)
        {
            numbered = [.. numbered.Where(n => n.Number == wanted)];
            if (numbered.Count == 0)
            {
                output.WriteLine($"There is no monitor {wanted}; {all.Count} found.");
                return Failure;
            }
        }

        try
        {
            return options.Command switch
            {
                ProbeCommand.List => List(numbered, options.FilePath),
                ProbeCommand.Watch => Watch(numbered),
                ProbeCommand.Backup => Backup(numbered, options.FilePath!),
                ProbeCommand.Restore => Restore(numbered, options.FilePath!),
                ProbeCommand.Set => TestWrite(numbered[0], options.Code, options.Value, cancellationToken),
                _ => Failure,
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            output.WriteLine($"File error: {e.Message}");
            return Failure;
        }
    }

    private ResilientChannel Open(DetectedMonitor monitor) => monitor.OpenChannel(guard, clock: clock);

    private int List(List<(int Number, DetectedMonitor Monitor)> monitors, string? jsonPath)
    {
        int exit = Success;
        var report = new List<object>();
        foreach (var (number, monitor) in monitors)
        {
            using var channel = Open(monitor);
            Describe(number, monitor);

            var capabilities = ReadCapabilities(channel, out string? raw);
            var readings = CodeReading.CodesToRead(capabilities)
                .Select(code => CodeReading.Read(channel, code))
                .ToList();

            output.WriteLine();
            output.WriteLine("code  listed  current         maximum         name / listed values");
            foreach (var reading in readings)
            {
                IReadOnlyList<ushort>? listed = null;
                bool advertised = capabilities?.Codes.TryGetValue(reading.Code, out listed) == true;
                string values = reading.Status switch
                {
                    ReadStatus.Ok => $"{Number(reading.Current),-16}{Number(reading.Maximum),-16}",
                    ReadStatus.Unsupported => $"{"unsupported",-32}",
                    _ => $"{"error",-32}",
                };
                string tail = CodeReading.Name(reading.Code, monitor.Id);
                if (listed is { Count: > 0 })
                {
                    tail += " [" + string.Join(' ', listed.Select(v => v.ToString("X2", CultureInfo.InvariantCulture))) + "]";
                }

                if (reading.Error is not null)
                {
                    tail += " " + reading.Error;
                }

                output.WriteLine($"0x{reading.Code:X2}  {(advertised ? "yes" : "no"),-6}  {values}{tail}".TrimEnd());
            }

            output.WriteLine();
            if (capabilities is null || readings.All(r => r.Status != ReadStatus.Ok))
            {
                output.WriteLine("This monitor did not answer properly. Is DDC/CI switched on in its menu?");
                exit = Failure;
            }

            // No serial number or device path: the report may be shared.
            report.Add(new
            {
                Number = number,
                monitor.Id.Model,
                monitor.FriendlyName,
                Connection = monitor.Connection.ToString(),
                monitor.RefreshRate,
                Capabilities = raw,
                Codes = readings.Select(r => new
                {
                    Code = $"0x{r.Code:X2}",
                    Name = CodeReading.Name(r.Code, monitor.Id),
                    Advertised = capabilities?.Codes.ContainsKey(r.Code) == true,
                    Values = capabilities?.Codes.GetValueOrDefault(r.Code),
                    Status = r.Status.ToString(),
                    Current = r.Status == ReadStatus.Ok ? r.Current : (uint?)null,
                    Maximum = r.Status == ReadStatus.Ok ? r.Maximum : (uint?)null,
                    r.Error,
                }),
            });
        }

        if (jsonPath is not null)
        {
            File.WriteAllText(jsonPath, JsonSerializer.Serialize(new { Monitors = report }, Json));
            output.WriteLine($"Written to {jsonPath}.");
        }

        return exit;
    }

    private int Watch(List<(int Number, DetectedMonitor Monitor)> monitors)
    {
        var watched = monitors.Select(m => (m.Number, m.Monitor, Channel: Open(m.Monitor))).ToList();
        try
        {
            var snapshots = new List<Dictionary<byte, CodeReading>>();
            foreach (var (number, monitor, channel) in watched)
            {
                Describe(number, monitor);
                var codes = CodeReading.CodesToRead(ReadCapabilities(channel, out _));
                snapshots.Add(codes.ToDictionary(c => c, c => CodeReading.Read(channel, c)));
            }

            while (true)
            {
                output.WriteLine("Change a setting with the monitor's buttons, then press Enter (q quits).");
                string? line = input.ReadLine();
                if (line is null || line.Trim().Equals("q", StringComparison.OrdinalIgnoreCase))
                {
                    return snapshots.All(s => s.Values.Any(r => r.Status == ReadStatus.Ok)) ? Success : Failure;
                }

                for (int i = 0; i < watched.Count; i++)
                {
                    Compare(watched[i].Number, watched[i].Monitor, watched[i].Channel, snapshots[i]);
                }
            }
        }
        finally
        {
            watched.ForEach(w => w.Channel.Dispose());
        }
    }

    private void Compare(
        int number, DetectedMonitor monitor, ResilientChannel channel, Dictionary<byte, CodeReading> snapshot)
    {
        int changes = 0;
        int errors = 0;
        foreach (byte code in snapshot.Keys.Order().ToList())
        {
            var before = snapshot[code];
            var now = CodeReading.Read(channel, code);

            // A failed read says nothing about the value: keep what was known.
            if (now.Status == ReadStatus.Error)
            {
                errors++;
                continue;
            }

            snapshot[code] = now;
            if (before.Status != ReadStatus.Error && before != now)
            {
                changes++;
                output.WriteLine(
                    $"monitor {number}  0x{code:X2} {CodeReading.Name(code, monitor.Id)}: {Brief(before)} -> {Brief(now)}");
            }
        }

        string note = errors == 0 ? "" : $", {errors} codes could not be read";
        output.WriteLine($"monitor {number}: {changes} changed{note}.");
    }

    private int Backup(List<(int Number, DetectedMonitor Monitor)> monitors, string path)
    {
        int exit = Success;
        var saved = new List<BackupMonitor>();
        foreach (var (number, monitor) in monitors)
        {
            using var channel = Open(monitor);
            Describe(number, monitor);
            var settings = new List<BackupSetting>();
            foreach (byte code in CodeReading.CodesToRead(ReadCapabilities(channel, out _)))
            {
                var reading = CodeReading.Read(channel, code);
                if (reading.Status == ReadStatus.Ok
                    && WritePolicy.Evaluate(code, reading.Current, monitor.Id.IsAsus) == WriteDecision.Allowed
                    && !IsLocked(monitor.Id, reading))
                {
                    settings.Add(new BackupSetting(code, reading.Current, reading.Maximum));
                }
            }

            output.WriteLine($"{settings.Count} settings read.");
            if (settings.Count == 0)
            {
                exit = Failure;
            }

            saved.Add(new BackupMonitor(monitor.Id.Model, BackupMonitor.KeyOf(monitor.Id), settings));
        }

        new BackupFile(saved).Save(path);
        output.WriteLine($"Backup written to {path}.");
        return exit;
    }

    private int Restore(List<(int Number, DetectedMonitor Monitor)> monitors, string path)
    {
        var backup = BackupFile.Load(path);
        int exit = Success;
        int matched = 0;
        foreach (var (number, monitor) in monitors)
        {
            string key = BackupMonitor.KeyOf(monitor.Id);
            var entry = backup.Monitors.FirstOrDefault(m => m.Model == monitor.Id.Model && m.Key == key);
            Describe(number, monitor);
            if (entry is null)
            {
                output.WriteLine("Not in the backup, left alone.");
                continue;
            }

            matched++;
            using var channel = Open(monitor);
            foreach (byte code in new[] { Vcp.Brightness, Vcp.Contrast })
            {
                if (entry.Settings.FirstOrDefault(s => s.Code == code) is { } setting
                    && !RestoreSetting(channel, setting))
                {
                    exit = Failure;
                }
            }
        }

        if (matched == 0)
        {
            output.WriteLine("No attached monitor is in the backup.");
            return Failure;
        }

        return exit;
    }

    private bool RestoreSetting(ResilientChannel channel, BackupSetting setting)
    {
        string name = Vcp.StandardName(setting.Code)!;
        try
        {
            var now = channel.Get(setting.Code);
            if (now.Maximum == 0 || setting.Value > now.Maximum)
            {
                output.WriteLine($"{name}: FAIL, {setting.Value} is outside the range 0-{now.Maximum} of the monitor.");
                return false;
            }

            if (now.Current == setting.Value)
            {
                output.WriteLine($"{name}: already {setting.Value}.");
                return true;
            }

            if (channel.Set(setting.Code, setting.Value) == WriteOutcome.DryRun)
            {
                return true;
            }

            clock.Delay(Settle);
            uint after = channel.Get(setting.Code).Current;
            bool ok = after == setting.Value;
            output.WriteLine($"{name}: {now.Current} -> {after} {(ok ? "OK" : "FAIL")}");
            return ok;
        }
        catch (DdcException e)
        {
            output.WriteLine($"{name}: FAIL, {e.Message}");
            return false;
        }
    }

    private int TestWrite(
        (int Number, DetectedMonitor Monitor) target, byte code, uint value, CancellationToken cancellationToken)
    {
        // Only these two, whatever the caller passes.
        if (code is not (Vcp.Brightness or Vcp.Contrast))
        {
            output.WriteLine("Only brightness and contrast can be tested.");
            return Failure;
        }

        if (guard.DryRun)
        {
            output.WriteLine($"{WriteGuardOptions.DryRunVariable} is set, so a write test cannot run.");
            return Failure;
        }

        string name = Vcp.StandardName(code)!;
        using var channel = Open(target.Monitor);
        Describe(target.Number, target.Monitor);

        VcpReply original;
        try
        {
            original = channel.Get(code);
        }
        catch (DdcException e)
        {
            output.WriteLine($"FAIL: the current {name} could not be read, nothing was written. {e.Message}");
            return Failure;
        }

        output.WriteLine($"original {name}: {original.Current} (maximum {original.Maximum})");
        if (original.Maximum == 0 || original.Current > original.Maximum || value > original.Maximum)
        {
            output.WriteLine($"FAIL: {value} or the current value is outside 0-{original.Maximum}, nothing was written.");
            return Failure;
        }

        if (value == original.Current)
        {
            output.WriteLine($"FAIL: {name} already is {value}, so a test would prove nothing. Pick another value.");
            return Failure;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            output.WriteLine("Interrupted, nothing was written.");
            return Failure;
        }

        bool applied = false;
        bool restored = false;
        try
        {
            output.WriteLine($"writing {value}");
            channel.Set(code, value);
            clock.Delay(Settle, cancellationToken);
            uint seen = channel.Get(code).Current;
            applied = seen == value;
            output.WriteLine($"read back: {seen}");
            clock.Delay(Hold, cancellationToken);
        }
        catch (DdcException e)
        {
            output.WriteLine($"error: {e.Message}");
        }
        finally
        {
            restored = PutBack(channel, code, original.Current);
        }

        if (!restored)
        {
            output.WriteLine(
                $"FAIL: {name} could NOT be restored. Set it back to {original.Current} with the monitor's buttons.");
            return Failure;
        }

        output.WriteLine($"restored: {original.Current}");
        if (cancellationToken.IsCancellationRequested)
        {
            output.WriteLine("Interrupted; the original value was restored.");
            return Failure;
        }

        output.WriteLine(applied ? "PASS" : "FAIL: the monitor did not report the written value.");
        return applied ? Success : Failure;
    }

    /// <summary>Writes the original value and checks it arrived. Deliberately ignores cancellation.</summary>
    private bool PutBack(ResilientChannel channel, byte code, uint value)
    {
        for (int attempt = 0; attempt < RestoreAttempts; attempt++)
        {
            try
            {
                channel.Set(code, value);
                clock.Delay(Settle);
                if (channel.Get(code).Current == value)
                {
                    return true;
                }
            }
            catch (DdcException e)
            {
                output.WriteLine($"restoring failed: {e.Message}");
                clock.Delay(Settle);
            }
        }

        return false;
    }

    private void Describe(int number, DetectedMonitor monitor)
    {
        string refresh = monitor.RefreshRate > 0
            ? monitor.RefreshRate.ToString("0.##", CultureInfo.InvariantCulture) + " Hz"
            : "unknown rate";
        output.WriteLine(
            $"monitor {number}: {monitor.FriendlyName} ({monitor.Id.Model}), {monitor.Connection}, {refresh}, "
            + $"{monitor.GdiName}{(monitor.IsPrimary ? ", primary" : "")}"
            + (monitor.IsPairingUncertain ? ", clone pairing uncertain" : ""));
    }

    private MonitorCapabilities? ReadCapabilities(ResilientChannel channel, out string? raw)
    {
        raw = null;
        try
        {
            raw = channel.GetCapabilities();
        }
        catch (DdcException e)
        {
            output.WriteLine($"capabilities: could not be read. {(e.InnerException ?? e).Message}");
            return null;
        }

        output.WriteLine($"capabilities: {raw}");
        var parsed = CapabilitiesParser.Parse(raw);
        return parsed.Codes.Count > 0 ? parsed : null;
    }

    private static bool IsLocked(MonitorId monitor, CodeReading reading) =>
        FeatureCatalog.All.FirstOrDefault(f => f.Code == reading.Code && (!f.IsAsus || monitor.IsAsus))
            is { } definition
        && FeatureCatalog.Evaluate(definition, reading.Current, reading.Maximum) == FeatureAvailability.Locked;

    private static string Number(uint value) => string.Create(CultureInfo.InvariantCulture, $"{value} (0x{value:X4})");

    private static string Brief(CodeReading reading) => reading.Status == ReadStatus.Ok
        ? $"{Number(reading.Current)} max {reading.Maximum}"
        : "unsupported";
}
