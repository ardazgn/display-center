using DisplayCenter.Core.Scheduling;
using DisplayCenter.Core.Sessions;

namespace DisplayCenter.Core.Tests;

public sealed class ScheduleCalculatorTests
{
    private static readonly TimeZoneInfo Utc = TimeZoneInfo.Utc;

    /// <summary>Has daylight saving: 2026-03-29 02:00 jumps to 03:00, 2026-10-25 03:00 goes back to 02:00.</summary>
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    /// <summary>2026-03-10 is a Tuesday.</summary>
    private static DateTimeOffset At(int day, int hour, int minute = 0) =>
        new(2026, 3, day, hour, minute, 0, TimeSpan.Zero);

    private static ScheduleEntry Entry(string id, int hour, int minute = 0, Weekdays days = Weekdays.All) =>
        new() { Id = id, Time = new TimeOnly(hour, minute), Days = days, Brightness = 50 };

    private static ScheduleData DayAndNight() =>
        new() { Enabled = true, Entries = [Entry("day", 8), Entry("night", 21)] };

    private static ScheduleData Step(ScheduleData data, DateTimeOffset now, string? due, TimeZoneInfo? zone = null)
    {
        var decision = ScheduleCalculator.Evaluate(data, now, zone ?? Utc);
        Assert.Equal(due, decision.Due?.Entry.Id);
        return decision.Data;
    }

    [Theory]
    [InlineData(7, 59, "night", "day")]
    [InlineData(8, 0, "day", "night")]
    [InlineData(20, 59, "day", "night")]
    [InlineData(21, 0, "night", "day")]
    [InlineData(0, 0, "night", "day")]
    public void Each_entry_holds_until_the_next(int hour, int minute, string inForce, string next)
    {
        var entries = DayAndNight().Entries;

        Assert.Equal(inForce, ScheduleCalculator.InForce(entries, At(10, hour, minute), Utc)!.Entry.Id);
        Assert.Equal(next, ScheduleCalculator.Next(entries, At(10, hour, minute), Utc)!.Entry.Id);
    }

    [Fact]
    public void Weekdays_are_honoured_across_midnight_and_the_week()
    {
        ScheduleEntry[] entries =
        [
            Entry("friday", 23, 59, Weekdays.Friday),
            Entry("monday", 0, 0, Weekdays.Monday),
        ];

        // Sunday the 15th: Friday's entry still holds; Monday's comes at midnight.
        Assert.Equal("friday", ScheduleCalculator.InForce(entries, At(15, 23, 59), Utc)!.Entry.Id);
        Assert.Equal(At(16, 0), ScheduleCalculator.Next(entries, At(15, 23, 59), Utc)!.At);
        Assert.Equal("monday", ScheduleCalculator.InForce(entries, At(16, 0), Utc)!.Entry.Id);

        // An entry that runs once a week is found a week back.
        ScheduleEntry[] weekly = [Entry("tuesday", 12, 0, Weekdays.Tuesday)];
        Assert.Equal(At(10, 12), ScheduleCalculator.InForce(weekly, At(17, 11, 59), Utc)!.At);
    }

    [Fact]
    public void Nothing_is_due_when_off_empty_or_all_entries_are_off()
    {
        Step(DayAndNight() with { Enabled = false }, At(10, 12), null);
        Step(new ScheduleData { Enabled = true }, At(10, 12), null);
        Step(DayAndNight() with { Entries = [Entry("day", 8) with { Enabled = false }] }, At(10, 12), null);
        Assert.Null(ScheduleCalculator.NextToRun(DayAndNight() with { Enabled = false }, At(10, 12), Utc));
    }

    [Fact]
    public void Only_the_newest_missed_entry_is_due()
    {
        var data = Step(DayAndNight(), At(10, 9), "day");

        // Off for three days: one entry, the one in force.
        data = Step(data, At(13, 22), "night");
        Assert.Equal(new DateTime(2026, 3, 13, 21, 0, 0), data.Last!.Local);
    }

    [Fact]
    public void An_occurrence_is_dealt_with_once()
    {
        var data = Step(DayAndNight(), At(10, 9), "day");
        data = data with { Last = data.Last! with { Served = [new MonitorId("A", "1")] } };

        // Still in force, so that a monitor that was away can get it; the memory of who had it stays.
        var again = Step(data, At(10, 12), "day");

        Assert.Same(data, again);
    }

    [Fact]
    public void Setting_the_clock_back_repeats_nothing_and_setting_it_forward_runs_the_newest()
    {
        var data = Step(DayAndNight(), At(10, 21, 30), "night");

        data = Step(data, At(10, 20, 30), null);
        data = Step(data, At(10, 21, 0), "night");
        Assert.Equal(At(10, 21), data.Last!.At);

        data = Step(data, At(12, 9), "day");
        Assert.Equal(At(12, 8), data.Last!.At);
    }

    [Fact]
    public void A_clock_that_was_far_ahead_does_not_block_the_schedule()
    {
        var data = Step(DayAndNight(), At(20, 22), "night");

        Step(data, At(10, 9), "day");
    }

    [Fact]
    public void A_skipped_time_runs_at_the_next_valid_moment()
    {
        var at = ScheduleCalculator.Instant(new DateTime(2026, 3, 29, 2, 30, 0), Berlin);

        // 03:00 summer time.
        Assert.Equal(new DateTimeOffset(2026, 3, 29, 1, 0, 0, TimeSpan.Zero), at);

        var data = new ScheduleData { Enabled = true, Entries = [Entry("night", 2, 30)] };
        data = Step(data, new(2026, 3, 29, 0, 59, 0, TimeSpan.Zero), "night", Berlin);
        Assert.Equal(new DateTime(2026, 3, 28, 2, 30, 0), data.Last!.Local);
        data = Step(data, at, "night", Berlin);
        Assert.Equal(new DateTime(2026, 3, 29, 2, 30, 0), data.Last!.Local);
    }

    [Fact]
    public void A_repeated_time_runs_once()
    {
        var data = new ScheduleData { Enabled = true, Entries = [Entry("night", 2, 30)] };
        var first = new DateTimeOffset(2026, 10, 25, 0, 30, 0, TimeSpan.Zero);

        data = Step(data, first, "night", Berlin);
        Assert.Equal(first, data.Last!.At);
        data = data with { Last = data.Last with { Closed = true } };

        // 02:30 again, an hour later.
        data = Step(data, first.AddHours(1), null, Berlin);
        Assert.Equal(new DateTimeOffset(2026, 10, 26, 1, 30, 0, TimeSpan.Zero),
            ScheduleCalculator.Next(data.Entries, first, Berlin)!.At);
    }

    [Fact]
    public void Another_time_zone_does_not_run_an_occurrence_again()
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("west", TimeSpan.FromHours(-2), "west", "west");
        var data = Step(DayAndNight(), At(10, 21, 30), "night");
        data = data with { Last = data.Last! with { Closed = true } };

        // Two hours west it is 19:30 again, then 21:00 of the same date.
        data = Step(data, At(10, 21, 30), null, zone);
        Step(data, At(10, 23, 0), null, zone);
    }

    [Fact]
    public void A_pause_skips_what_falls_in_it_and_the_next_entry_after_it_runs()
    {
        var data = Step(DayAndNight(), At(10, 9), "day");
        data = data with { PausedUntil = ScheduleCalculator.Tomorrow(At(10, 20), Utc) };
        Assert.Equal(At(11, 0), data.PausedUntil);
        Assert.Equal(At(11, 8), ScheduleCalculator.NextToRun(data, At(10, 20), Utc)!.At);

        data = Step(data, At(10, 21), null);
        data = Step(data, At(11, 0), null);
        Step(data, At(11, 8), "day");

        // The same if the application was not running during the pause.
        var closed = DayAndNight() with { PausedUntil = At(11, 0) };
        Step(closed, At(11, 7), null);
    }

    [Fact]
    public void An_entry_at_the_end_of_a_pause_runs()
    {
        var data = DayAndNight() with { Entries = [Entry("midnight", 0)], PausedUntil = At(11, 0) };

        Assert.Equal(At(11, 0), ScheduleCalculator.NextToRun(data, At(10, 20), Utc)!.At);
        Step(data, At(11, 0), "midnight");
    }

    [Fact]
    public void Settling_takes_what_is_in_force_as_done()
    {
        var data = ScheduleCalculator.Settle(DayAndNight(), At(10, 12), Utc);

        data = Step(data, At(10, 12), null);
        Step(data, At(10, 21), "night");
    }

    [Theory]
    [InlineData(Weekdays.All, Weekdays.Monday, true)]
    [InlineData(Weekdays.Saturday | Weekdays.Sunday, Weekdays.Monday, false)]
    public void Entries_collide_only_on_a_shared_day_and_time(Weekdays first, Weekdays second, bool collide)
    {
        Assert.Equal(collide, Entry("a", 9, 0, first).Collides(Entry("b", 9, 0, second)));
        Assert.False(Entry("a", 9, 0, first).Collides(Entry("b", 9, 1, second)));
        Assert.False(Entry("a", 9, 0, first).Collides(Entry("a", 9, 0, second)));
    }
}
