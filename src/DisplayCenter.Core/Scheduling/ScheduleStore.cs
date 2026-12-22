using System.Globalization;
using System.Text;
using System.Text.Json;
using DisplayCenter.Core.Sessions;

namespace DisplayCenter.Core.Scheduling;

/// <summary>
/// The schedule in its own JSON file. Loading never fails: a damaged entry is dropped and the others are kept,
/// and a file that lost something is copied aside as ".bak" first. A file that cannot be opened is left alone.
/// </summary>
public sealed class ScheduleStore
{
    private const int CurrentVersion = 1;
    private const long MaximumLength = 1024 * 1024;
    private const string LocalFormat = "yyyy-MM-ddTHH:mm";

    private static readonly string[] DayNames = ["sun", "mon", "tue", "wed", "thu", "fri", "sat"];

    private readonly string _path;
    private bool _unreadable;

    public ScheduleStore(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = path;
    }

    /// <summary>Something in the file could not be understood, or it cannot be opened.</summary>
    public bool Damaged { get; private set; }

    public ScheduleData Load()
    {
        Damaged = false;
        _unreadable = false;
        try
        {
            var info = new FileInfo(_path);
            if (!info.Exists)
            {
                return new();
            }

            bool lossy = info.Length > MaximumLength;
            ScheduleData data = new();
            if (!lossy)
            {
                string json = File.ReadAllText(_path, Encoding.UTF8);
                try
                {
                    using var document = JsonDocument.Parse(json);
                    data = Read(document.RootElement, ref lossy);
                }
                catch (JsonException)
                {
                    lossy = true;
                }
            }

            if (lossy)
            {
                Damaged = true;
                File.Copy(_path, _path + ".bak", overwrite: true);
            }

            return data;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _unreadable = true;
            Damaged = true;
            return new();
        }
    }

    /// <summary>Replaces the file as a whole. Returns false if it could not be written.</summary>
    public bool Save(ScheduleData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (_unreadable)
        {
            return false;
        }

        string temporary = $"{_path}.{Guid.NewGuid():N}.tmp";
        try
        {
            if (Path.GetDirectoryName(Path.GetFullPath(_path)) is { } directory)
            {
                Directory.CreateDirectory(directory);
            }

            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true });
                Write(writer, data);
                writer.Flush();
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporary, _path, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        finally
        {
            try
            {
                File.Delete(temporary);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // A leftover temporary file is harmless.
            }
        }
    }

    private static ScheduleData Read(JsonElement root, ref bool lossy)
    {
        if (root.ValueKind != JsonValueKind.Object || Number(root, "version") != CurrentVersion)
        {
            lossy = true;
            return new();
        }

        var entries = new List<ScheduleEntry>();
        foreach (var element in Items(root, "entries"))
        {
            if (Entry(element) is { } entry)
            {
                if (entries.Any(e => e.Id == entry.Id))
                {
                    entry = entry with { Id = Guid.NewGuid().ToString("N") };
                }

                entries.Add(entry);
            }
            else
            {
                lossy = true;
            }
        }

        return new ScheduleData
        {
            Enabled = Flag(root, "enabled") ?? false,
            Entries = entries,
            PausedUntil = Instant(root, "pausedUntil"),
            Last = root.TryGetProperty("last", out var last) ? Mark(last) : null,
        };
    }

    /// <summary>Null if the entry does not say clearly when it runs and what it does.</summary>
    private static ScheduleEntry? Entry(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object
            || !TimeOnly.TryParseExact(Text(element, "time"), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            return null;
        }

        var days = Weekdays.None;
        foreach (var day in Items(element, "days"))
        {
            int index = day.ValueKind == JsonValueKind.String ? Array.IndexOf(DayNames, day.GetString()) : -1;
            if (index >= 0)
            {
                days |= (Weekdays)(1 << index);
            }
        }

        var monitors = new List<ScheduledMonitor>();
        bool hadMonitors = false;
        foreach (var monitor in Items(element, "monitors"))
        {
            hadMonitors = true;
            if (Id(monitor) is { } id)
            {
                monitors.Add(new ScheduledMonitor(id, Text(monitor, "name") ?? id.Model));
            }
        }

        var entry = new ScheduleEntry
        {
            Id = Text(element, "id") is { Length: > 0 } own ? own : Guid.NewGuid().ToString("N"),
            Name = Text(element, "name") ?? "",
            Enabled = Flag(element, "enabled") ?? true,
            Time = time,
            Days = days,
            Brightness = Number(element, "brightness"),
            BlueLight = Number(element, "blueLight"),
            ProfileId = Text(element, "profile"),
            Monitors = monitors,
        }.Normalized();

        // Monitors that were all unreadable must not turn into "all monitors".
        return entry.HasAction && entry.Days != Weekdays.None && !(hadMonitors && monitors.Count == 0) ? entry : null;
    }

    private static ScheduleMark? Mark(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object
            || Text(element, "entry") is not { Length: > 0 } entry
            || !DateTime.TryParseExact(Text(element, "local"), LocalFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local)
            || Instant(element, "at") is not { } at)
        {
            return null;
        }

        var served = Items(element, "served").Select(Id).OfType<MonitorId>().ToList();
        return new ScheduleMark(entry, local, at, Flag(element, "closed") ?? false, served);
    }

    private static void Write(Utf8JsonWriter writer, ScheduleData data)
    {
        writer.WriteStartObject();
        writer.WriteNumber("version", CurrentVersion);
        writer.WriteBoolean("enabled", data.Enabled);
        if (data.PausedUntil is { } until)
        {
            writer.WriteString("pausedUntil", until);
        }

        writer.WriteStartArray("entries");
        foreach (var entry in data.Entries)
        {
            writer.WriteStartObject();
            writer.WriteString("id", entry.Id);
            writer.WriteString("name", entry.Name);
            writer.WriteBoolean("enabled", entry.Enabled);
            writer.WriteString("time", entry.Time.ToString("HH:mm", CultureInfo.InvariantCulture));
            writer.WriteStartArray("days");
            for (int day = 0; day < DayNames.Length; day++)
            {
                if (entry.RunsOn((DayOfWeek)day))
                {
                    writer.WriteStringValue(DayNames[day]);
                }
            }

            writer.WriteEndArray();
            if (entry.Brightness is { } brightness)
            {
                writer.WriteNumber("brightness", brightness);
            }

            if (entry.BlueLight is { } level)
            {
                writer.WriteNumber("blueLight", level);
            }

            if (entry.ProfileId is { } profile)
            {
                writer.WriteString("profile", profile);
            }

            writer.WriteStartArray("monitors");
            foreach (var monitor in entry.Monitors)
            {
                writer.WriteStartObject();
                writer.WriteString("model", monitor.Id.Model);
                writer.WriteString("instance", monitor.Id.Instance);
                writer.WriteString("name", monitor.Name);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        if (data.Last is { } last)
        {
            writer.WriteStartObject("last");
            writer.WriteString("entry", last.EntryId);
            writer.WriteString("local", last.Local.ToString(LocalFormat, CultureInfo.InvariantCulture));
            writer.WriteString("at", last.At);
            writer.WriteBoolean("closed", last.Closed);
            writer.WriteStartArray("served");
            foreach (var id in last.Served)
            {
                writer.WriteStartObject();
                writer.WriteString("model", id.Model);
                writer.WriteString("instance", id.Instance);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        writer.WriteEndObject();
    }

    private static JsonElement.ArrayEnumerator Items(JsonElement element, string name) =>
        element.TryGetProperty(name, out var array) && array.ValueKind == JsonValueKind.Array
            ? array.EnumerateArray()
            : default;

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static int? Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
            && value.TryGetInt32(out int number) ? number : null;

    private static bool? Flag(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : null;

    private static DateTimeOffset? Instant(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            && value.TryGetDateTimeOffset(out var instant) ? instant : null;

    private static MonitorId? Id(JsonElement element) =>
        element.ValueKind == JsonValueKind.Object
            && Text(element, "model") is { Length: > 0 } model && Text(element, "instance") is { Length: > 0 } instance
            ? new MonitorId(model, instance)
            : null;
}
