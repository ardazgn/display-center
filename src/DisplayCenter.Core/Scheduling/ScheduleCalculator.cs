namespace DisplayCenter.Core.Scheduling;

/// <summary>One time an entry comes due.</summary>
/// <param name="Entry">The entry.</param>
/// <param name="Local">Wall clock date and time it is written for; this names the occurrence.</param>
/// <param name="At">The instant it happens in the given time zone.</param>
public sealed record Occurrence(ScheduleEntry Entry, DateTime Local, DateTimeOffset At)
{
    public bool Is(ScheduleMark? mark) => mark is not null && mark.EntryId == Entry.Id && mark.Local == Local;
}

/// <summary>What should happen now.</summary>
/// <param name="Data">The schedule with its memory brought up to date.</param>
/// <param name="Due">
/// The occurrence in force that connected monitors which have not had it should get, or null if there is
/// nothing to do.
/// </param>
public sealed record ScheduleDecision(ScheduleData Data, Occurrence? Due);

/// <summary>
/// When entries happen. Pure: the clock and the time zone are passed in, and nothing here reads or writes
/// anything. Each entry holds until the next one; only the newest one is ever acted on.
/// </summary>
public static class ScheduleCalculator
{
    /// <summary>
    /// A remembered occurrence further in the future than this means the clock was wrong when it was noted,
    /// and it is forgotten rather than blocking the schedule.
    /// </summary>
    private static readonly TimeSpan ClockTolerance = TimeSpan.FromHours(26);

    private static readonly TimeSpan LongestPause = TimeSpan.FromHours(50);

    /// <summary>
    /// The instant of a wall clock time. A time the clocks skip happens at the first moment that exists
    /// afterwards; a time they show twice happens the first time only.
    /// </summary>
    public static DateTimeOffset Instant(DateTime local, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        while (zone.IsInvalidTime(local))
        {
            local = local.AddMinutes(1);
        }

        var offset = zone.IsAmbiguousTime(local)
            ? zone.GetAmbiguousTimeOffsets(local).Max()
            : zone.GetUtcOffset(local);
        return new DateTimeOffset(local, offset).ToUniversalTime();
    }

    /// <summary>The newest occurrence that is not in the future: the one in force.</summary>
    public static Occurrence? InForce(IEnumerable<ScheduleEntry> entries, DateTimeOffset now, TimeZoneInfo zone) =>
        Around(entries, now, zone)
            .Where(o => o.At <= now)
            .OrderByDescending(o => o.At)
            .ThenByDescending(o => o.Local)
            .ThenBy(o => o.Entry.Id, StringComparer.Ordinal)
            .FirstOrDefault();

    /// <summary>The first occurrence after <paramref name="now"/>.</summary>
    public static Occurrence? Next(IEnumerable<ScheduleEntry> entries, DateTimeOffset now, TimeZoneInfo zone) =>
        Around(entries, now, zone)
            .Where(o => o.At > now)
            .OrderBy(o => o.At)
            .ThenBy(o => o.Local)
            .ThenBy(o => o.Entry.Id, StringComparer.Ordinal)
            .FirstOrDefault();

    /// <summary>The next one that will run, skipping those a pause covers.</summary>
    public static Occurrence? NextToRun(ScheduleData data, DateTimeOffset now, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (!data.Enabled)
        {
            return null;
        }

        // One tick earlier, so that an entry at the very end of the pause counts.
        var from = data.PausedUntil is { } until && until > now ? until.AddTicks(-1) : now;
        return Next(data.Entries, from, zone);
    }

    /// <summary>Midnight at the end of today, local time.</summary>
    public static DateTimeOffset Tomorrow(DateTimeOffset now, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        return Instant(TimeZoneInfo.ConvertTime(now, zone).Date.AddDays(1), zone);
    }

    public static ScheduleDecision Evaluate(ScheduleData data, DateTimeOffset now, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.PausedUntil is { } far && far - now > LongestPause)
        {
            data = data with { PausedUntil = null };
        }

        if (!data.Enabled || InForce(data.Entries, now, zone) is not { } current)
        {
            return new(data, null);
        }

        var last = data.Last;

        // What happened during a pause stays skipped, also after it ended or the application was closed.
        if (data.PausedUntil is { } until && current.At < until)
        {
            return new(current.Is(last) && last!.Closed ? data : data with { Last = Closed(current) }, null);
        }

        if (current.Is(last))
        {
            return new(data, last!.Closed ? null : current);
        }

        // An older occurrence than the one dealt with: the clock or time zone was moved back. It ran already.
        if (last is not null && current.At <= last.At && last.At - now <= ClockTolerance)
        {
            return new(data, null);
        }

        return new(data with { Last = new(current.Entry.Id, current.Local, current.At, false, []) }, current);
    }

    /// <summary>
    /// Takes what is in force now as dealt with, without acting on it: after the user edited the schedule.
    /// </summary>
    public static ScheduleData Settle(ScheduleData data, DateTimeOffset now, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(data);
        return data with { Last = InForce(data.Entries, now, zone) is { } current ? Closed(current) : null };
    }

    private static ScheduleMark Closed(Occurrence occurrence) =>
        new(occurrence.Entry.Id, occurrence.Local, occurrence.At, true, []);

    /// <summary>Every occurrence of the enabled entries from over a week ago to over a week ahead.</summary>
    private static IEnumerable<Occurrence> Around(
        IEnumerable<ScheduleEntry> entries, DateTimeOffset now, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(zone);
        var today = TimeZoneInfo.ConvertTime(now, zone).Date;
        foreach (var entry in entries.Where(e => e.Enabled))
        {
            for (int days = -8; days <= 8; days++)
            {
                var date = today.AddDays(days);
                if (entry.RunsOn(date.DayOfWeek))
                {
                    var local = date + entry.Time.ToTimeSpan();
                    yield return new Occurrence(entry, local, Instant(local, zone));
                }
            }
        }
    }
}
