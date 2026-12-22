using DisplayCenter.Core.Scheduling;
using DisplayCenter.Core.Sessions;

namespace DisplayCenter.Core.Tests;

public sealed class ScheduleStoreTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "dc-schedule-tests-" + Guid.NewGuid().ToString("N"));

    private string File_ => Path.Combine(_directory, "schedule.json");

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void What_is_saved_is_loaded()
    {
        var monitor = new MonitorId("AUS27EA", "serial");
        var data = new ScheduleData
        {
            Enabled = true,
            PausedUntil = new(2026, 3, 11, 0, 0, 0, TimeSpan.Zero),
            Entries =
            [
                new()
                {
                    Id = "a",
                    Name = "Night",
                    Time = new(21, 5),
                    Days = Weekdays.Monday | Weekdays.Saturday,
                    Brightness = 20,
                    BlueLight = 2,
                    Monitors = [new(monitor, "ASUS VG27VQM")],
                },
                new() { Id = "b", Time = new(8, 0), Enabled = false, ProfileId = "p" },
            ],
            Last = new("a", new DateTime(2026, 3, 9, 21, 5, 0), new(2026, 3, 9, 21, 5, 0, TimeSpan.Zero), false, [monitor]),
        };

        Assert.True(new ScheduleStore(File_).Save(data));
        var store = new ScheduleStore(File_);
        var loaded = store.Load();

        Assert.False(store.Damaged);
        Assert.Equal((data.Enabled, data.PausedUntil), (loaded.Enabled, loaded.PausedUntil));
        Assert.Equal(data.Entries.Count, loaded.Entries.Count);
        Assert.Equal(data.Entries[0] with { Monitors = [] }, loaded.Entries[0] with { Monitors = [] });
        Assert.Equal(data.Entries[0].Monitors, loaded.Entries[0].Monitors);
        Assert.Equal(data.Entries[1] with { Monitors = [] }, loaded.Entries[1] with { Monitors = [] });
        Assert.Equal(data.Last with { Served = [] }, loaded.Last! with { Served = [] });
        Assert.Equal(data.Last.Served, loaded.Last.Served);
    }

    [Fact]
    public void No_file_is_an_empty_schedule_that_is_off()
    {
        var store = new ScheduleStore(File_);
        var data = store.Load();

        Assert.False(data.Enabled);
        Assert.Empty(data.Entries);
        Assert.False(store.Damaged);
    }

    [Fact]
    public void A_damaged_entry_is_dropped_and_the_others_are_kept()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(File_, """
            { "version": 1, "enabled": true, "entries": [
              { "id": "ok", "time": "08:00", "days": ["mon", "nonsense"], "brightness": 500, "blueLight": -3 },
              { "id": "no-time", "time": "quarter past", "days": ["mon"], "brightness": 1 },
              { "id": "no-action", "time": "09:00", "days": ["mon"] },
              { "id": "no-days", "time": "09:00", "days": [], "brightness": 1 },
              { "id": "lost-monitors", "time": "10:00", "days": ["mon"], "brightness": 1, "monitors": [ {} ] },
              { "id": "wrong-type", "time": "11:00", "days": ["mon"], "brightness": "low" },
              7,
              { "id": "ok", "time": "22:00", "days": ["tue"], "profile": "p", "brightness": 10 }
            ], "last": { "entry": 3 } }
            """);

        var store = new ScheduleStore(File_);
        var data = store.Load();

        Assert.True(store.Damaged);
        Assert.True(data.Enabled);
        Assert.Null(data.Last);
        Assert.Equal(2, data.Entries.Count);
        Assert.Equal((100, 0, Weekdays.Monday), (data.Entries[0].Brightness, data.Entries[0].BlueLight, data.Entries[0].Days));
        Assert.NotEqual("ok", data.Entries[1].Id);
        Assert.Null(data.Entries[1].Brightness);
        Assert.True(File.Exists(File_ + ".bak"));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{ "version": 9 }""")]
    public void A_file_that_cannot_be_understood_is_kept_aside(string content)
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(File_, content);

        var store = new ScheduleStore(File_);

        Assert.Empty(store.Load().Entries);
        Assert.True(store.Damaged);
        Assert.Equal(content, File.ReadAllText(File_ + ".bak"));
    }

    [Fact]
    public void A_file_that_cannot_be_opened_is_never_written_over()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(File_, "keep");
        var store = new ScheduleStore(File_);
        using (new FileStream(File_, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            store.Load();
        }

        Assert.False(store.Save(new ScheduleData()));
        Assert.Equal("keep", File.ReadAllText(File_));
    }
}
