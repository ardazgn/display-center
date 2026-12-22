using DisplayCenter.Core.Sessions;

namespace DisplayCenter.Core.Scheduling;

/// <summary>The days an entry runs on; bit 0 is Sunday, as in <see cref="DayOfWeek"/>.</summary>
[Flags]
public enum Weekdays
{
    None = 0,
    Sunday = 1,
    Monday = 2,
    Tuesday = 4,
    Wednesday = 8,
    Thursday = 16,
    Friday = 32,
    Saturday = 64,
    All = 127,
}

/// <summary>A monitor an entry was told to change; the name is kept to show one that is not connected.</summary>
public sealed record ScheduledMonitor(MonitorId Id, string Name);

/// <summary>
/// One line of the schedule. It does one of two things: apply a stored profile, or set the brightness and the
/// blue light filter (either may be left alone). Nothing else can be scheduled.
/// </summary>
public sealed record ScheduleEntry
{
    public const int MaximumBrightness = 100;

    /// <summary>The highest level any monitor could list; each monitor clamps to its own.</summary>
    public const int MaximumBlueLight = 10;

    public required string Id { get; init; }

    /// <summary>Optional; an entry without one is known by its time.</summary>
    public string Name { get; init; } = "";

    public bool Enabled { get; init; } = true;

    /// <summary>Local wall clock time, to the minute.</summary>
    public required TimeOnly Time { get; init; }

    public Weekdays Days { get; init; } = Weekdays.All;

    /// <summary>Percent, or null to leave the brightness alone.</summary>
    public int? Brightness { get; init; }

    /// <summary>Filter level, 0 for off, or null to leave it alone.</summary>
    public int? BlueLight { get; init; }

    /// <summary>Apply this profile instead of the two values.</summary>
    public string? ProfileId { get; init; }

    /// <summary>The monitors it changes; empty means all.</summary>
    public IReadOnlyList<ScheduledMonitor> Monitors { get; init; } = [];

    public bool HasAction => ProfileId is not null || Brightness is not null || BlueLight is not null;

    public bool RunsOn(DayOfWeek day) => (Days & (Weekdays)(1 << (int)day)) != 0;

    /// <summary>Whether both would run at the same moment on some day.</summary>
    public bool Collides(ScheduleEntry other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return other.Id != Id && other.Time == Time && (other.Days & Days) != 0;
    }

    /// <summary>Values forced into range, the time cut to whole minutes, and a profile replacing the values.</summary>
    public ScheduleEntry Normalized() => this with
    {
        Name = (Name ?? "").Trim(),
        Time = new TimeOnly(Time.Hour, Time.Minute),
        Days = Days & Weekdays.All,
        ProfileId = string.IsNullOrWhiteSpace(ProfileId) ? null : ProfileId,
        Brightness = string.IsNullOrWhiteSpace(ProfileId) && Brightness is { } b
            ? Math.Clamp(b, 0, MaximumBrightness) : null,
        BlueLight = string.IsNullOrWhiteSpace(ProfileId) && BlueLight is { } f
            ? Math.Clamp(f, 0, MaximumBlueLight) : null,
        Monitors = [.. (Monitors ?? []).Where(m => m is not null)],
    };
}

/// <summary>
/// The occurrence dealt with last, kept on disk so that a restart does not undo what the user changed by hand
/// since.
/// </summary>
/// <param name="EntryId">The entry it belongs to.</param>
/// <param name="Local">The wall clock date and time it was scheduled for.</param>
/// <param name="At">The instant that was.</param>
/// <param name="Closed">Nobody gets it any more: it was skipped, or edited since.</param>
/// <param name="Served">Monitors that have had it.</param>
public sealed record ScheduleMark(
    string EntryId, DateTime Local, DateTimeOffset At, bool Closed, IReadOnlyList<MonitorId> Served);

/// <summary>Everything the schedule remembers.</summary>
public sealed record ScheduleData
{
    /// <summary>The master switch.</summary>
    public bool Enabled { get; init; }

    public IReadOnlyList<ScheduleEntry> Entries { get; init; } = [];

    /// <summary>Nothing scheduled before this instant runs.</summary>
    public DateTimeOffset? PausedUntil { get; init; }

    public ScheduleMark? Last { get; init; }
}
