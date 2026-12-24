using DisplayCenter.App.Localization;
using DisplayCenter.App.Services;
using DisplayCenter.App.ViewModels;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Profiles;
using DisplayCenter.Core.Scheduling;
using DisplayCenter.Core.Settings;
using Ids = DisplayCenter.Core.Features.FeatureCatalog.Ids;

namespace DisplayCenter.App.Tests;

public sealed class ScheduleTests
{
    /// <summary>The simulated VG27VQM starts at 30 and the VG24V at 20; the clock starts at Tuesday noon.</summary>
    private static async Task<Harness> Started(Func<AppSettings, AppSettings>? settings = null)
    {
        var h = new Harness(settings);
        h.Schedule.Start();
        await h.ScanAsync();
        return h;
    }

    private static DateTimeOffset At(int day, int hour, int minute = 0) =>
        new(2026, 3, day, hour, minute, 0, TimeSpan.Zero);

    private static ScheduleEntry Entry(string id, int hour, int brightness, int? filter = null) =>
        new() { Id = id, Name = id, Time = new(hour, 0), Brightness = brightness, BlueLight = filter };

    private static void Add(Harness h, params ScheduleEntry[] entries)
    {
        foreach (var entry in entries)
        {
            Assert.Equal(ScheduleError.None, h.Schedule.Save(entry));
        }
    }

    private static async Task Settle(Harness h)
    {
        await h.Schedule.Running.WaitAsync(TimeSpan.FromSeconds(30));
        await h.SettleAsync();
    }

    private static async Task Advance(Harness h, DateTimeOffset to)
    {
        h.Wall.Utc = to;
        h.Ticker.Tick();
        await Settle(h);
    }

    private static uint Brightness(Harness h, MonitorViewModel monitor) => monitor.Brightness!.Value!.Value;

    [Fact]
    public async Task Adding_editing_deleting_and_the_example_never_write()
    {
        using var h = await Started();
        var page = h.Model.Schedule;
        Assert.True(page.IsEmpty);

        page.ExampleCommand.Execute(null);

        Assert.False(page.IsOn);
        Assert.Equal(["Day", "Night"], page.Items.Select(i => i.Name));
        var day = h.Schedule.Data.Entries[0];
        var night = h.Schedule.Data.Entries[1];
        Assert.Equal((new TimeOnly(8, 0), 30, 0), (day.Time, day.Brightness, day.BlueLight));
        Assert.Equal((new TimeOnly(21, 0), 12, 2), (night.Time, night.Brightness, night.BlueLight));

        page.Edit(night.Id);
        page.Editor!.SetBrightness(5);
        page.Editor.SaveCommand.Execute(null);
        page.NewCommand.Execute(null);
        page.Editor!.Time = "14:30";
        page.Editor.SaveCommand.Execute(null);
        Assert.Null(page.Editor);
        h.Schedule.Delete(night.Id);
        await Advance(h, At(10, 13));

        Assert.Equal(2, page.Items.Count);
        Assert.Equal(0, h.WriteCount);
    }

    [Fact]
    public async Task Turning_it_on_applies_the_entry_in_force_then_each_at_its_time_once()
    {
        using var h = await Started();
        Add(h, Entry("Day", 8, 70, 0), Entry("Night", 21, 15, 2));
        var said = new List<HudViewModel>();
        h.Model.Schedule.Announced += (_, hud) => said.Add(hud);

        h.Model.Schedule.SetEnabledFromUser(true);
        await Settle(h);
        Assert.Equal((70u, 70u), (Brightness(h, h.Vg27), Brightness(h, h.Vg24)));
        Assert.Equal("Day", said[^1].Title);

        // What the user changes by hand stays.
        h.Vg27.Brightness!.SetFromUser(45);
        await h.SettleAsync();
        await Advance(h, At(10, 15));
        Assert.Equal(45u, Brightness(h, h.Vg27));

        await Advance(h, At(10, 21));
        Assert.Equal((15u, 15u), (Brightness(h, h.Vg27), Brightness(h, h.Vg24)));
        Assert.Equal(2u, h.Vg27.Managed.Session.GetFeature(Ids.BlueLight)!.Value);
        Assert.Equal("Brightness 15, blue light 2", said[^1].Detail);

        int writes = h.WriteCount;
        await Advance(h, At(10, 21, 1));
        Assert.Equal(writes, h.WriteCount);
        Assert.False(h.Model.Schedule.HasResult);
    }

    [Fact]
    public async Task The_timer_waits_no_longer_than_a_minute_and_less_just_before_an_entry()
    {
        using var h = await Started();
        Add(h, Entry("Night", 21, 15));
        h.Model.Schedule.SetEnabledFromUser(true);
        await Settle(h);

        Assert.Equal(ScheduleService.LongestWait, h.Ticker.Waiting);
        await Advance(h, At(10, 20, 59).AddSeconds(30));
        Assert.Equal(TimeSpan.FromSeconds(30), h.Ticker.Waiting);
    }

    [Fact]
    public async Task A_restart_does_not_apply_again_and_a_missed_entry_is_applied_once()
    {
        var wall = At(10, 12);
        using var h = await Started();
        Add(h, Entry("Day", 8, 70), Entry("Night", 21, 15));
        h.Model.Schedule.SetEnabledFromUser(true);
        await Settle(h);
        h.Vg27.Brightness!.SetFromUser(45);
        await h.SettleAsync();
        int writes = h.WriteCount;

        ScheduleService Restart() => new(
            h.ScheduleStore(), h.Service, h.Profiles, h.Ui, new FakeTicker(), h.Wall, Log.None);

        h.Wall.Utc = wall.AddHours(1);
        using (var again = Restart())
        {
            again.Start();
            await again.Running;
            await h.SettleAsync();
        }

        Assert.Equal(writes, h.WriteCount);

        // Closed over night and the next morning: only the newest one.
        h.Wall.Utc = At(12, 9);
        h.Vg24.Brightness!.SetFromUser(99);
        await h.SettleAsync();
        using var later = Restart();
        later.Start();
        await later.Running;
        await h.SettleAsync();

        // The morning's entry, not the night's that was missed before it.
        Assert.Equal((70u, 70u), (Brightness(h, h.Vg27), Brightness(h, h.Vg24)));
        Assert.DoesNotContain(h.Demo.Vg24.Writes, w => w.Value == 15);
    }

    [Fact]
    public async Task A_monitor_that_was_away_gets_the_entry_in_force_once_when_it_comes_back()
    {
        using var h = await Started();
        h.Demo.Vg27.FailNextCalls(int.MaxValue);
        await h.Service.RescanAsync(reopen: true);
        h.Ui.Pump();
        Assert.False(h.Vg27.IsReady);
        Add(h, Entry("Night", 21, 15));

        h.Model.Schedule.SetEnabledFromUser(true);
        await Settle(h);
        Assert.Equal(15u, Brightness(h, h.Vg24));
        Assert.Empty(h.Demo.Vg27.Writes);

        h.Demo.Vg27.FailNextCalls(0);
        await h.Service.RescanAsync();
        h.Ui.Pump();
        await Settle(h);
        Assert.Equal(15u, Brightness(h, h.Vg27));

        h.Vg27.Brightness!.SetFromUser(45);
        await h.SettleAsync();
        await h.Service.RescanAsync(reopen: true);
        h.Ui.Pump();
        await Settle(h);
        Assert.Equal(45u, Brightness(h, h.Vg27));
    }

    [Fact]
    public async Task Nothing_runs_while_held_and_the_missed_entry_runs_on_release()
    {
        using var h = await Started();
        Add(h, Entry("Night", 21, 15));
        h.Model.Schedule.SetEnabledFromUser(true);
        await Settle(h);
        h.Vg27.Brightness!.SetFromUser(45);
        await h.SettleAsync();
        int writes = h.WriteCount;

        h.Schedule.Hold();
        h.Wall.Utc = At(11, 21);
        h.Schedule.Release();
        await Settle(h);
        Assert.True(h.WriteCount > writes);

        h.Vg27.Brightness!.SetFromUser(45);
        await h.SettleAsync();
        writes = h.WriteCount;
        h.Wall.Utc = At(12, 20, 59);
        h.Schedule.Hold();
        await Advance(h, At(12, 21));
        Assert.Equal(writes, h.WriteCount);

        // A hold that is never released ends by itself.
        await Advance(h, At(12, 21, 5));
        Assert.True(h.WriteCount > writes);
    }

    [Fact]
    public async Task Pausing_skips_until_tomorrow()
    {
        using var h = await Started();
        Add(h, Entry("Day", 8, 70), Entry("Night", 21, 15));
        h.Model.Schedule.SetEnabledFromUser(true);
        await Settle(h);
        int writes = h.WriteCount;

        h.Schedule.SetPaused(true);
        Assert.True(h.Model.Schedule.IsPaused);
        Assert.Equal("Next: Wed " + ScheduleViewModel.TimeText(new(8, 0)) + " Day", h.Model.Schedule.NextText());
        await Advance(h, At(10, 21));
        await Advance(h, At(11, 0, 5));
        Assert.Equal(writes, h.WriteCount);
        Assert.False(h.Model.Schedule.IsPaused);

        await Advance(h, At(11, 21));
        Assert.Equal(15u, Brightness(h, h.Vg27));
    }

    [Fact]
    public async Task Try_now_applies_an_entry_and_leaves_the_schedule_alone()
    {
        using var h = await Started();
        Add(h, Entry("Night", 21, 15));
        var before = h.Schedule.Data;

        h.Model.Schedule.Items[0].TryCommand.Execute(null);
        await Settle(h);

        Assert.Equal(15u, Brightness(h, h.Vg27));
        Assert.Equal(before, h.Schedule.Data);
    }

    [Fact]
    public async Task What_did_not_take_is_said_on_the_page()
    {
        using var h = await Started();
        h.Demo.Vg24.IgnoreWrites(Vcp.Brightness);
        Add(h, Entry("Night", 21, 15));
        var said = new List<HudViewModel>();
        h.Model.Schedule.Announced += (_, hud) => said.Add(hud);

        h.Model.Schedule.Items[0].TryCommand.Execute(null);
        await Settle(h);

        Assert.Contains("VG24V", Assert.Single(h.Model.Schedule.ResultLines));
        Assert.Equal(Localizer.Instance["Hud.ProfileIncomplete"], said[^1].Detail);
    }

    [Fact]
    public async Task Saving_is_refused_with_a_reason()
    {
        using var h = await Started();
        var page = h.Model.Schedule;
        Add(h, Entry("Night", 21, 15));

        page.NewCommand.Execute(null);
        var editor = page.Editor!;
        editor.Time = "soon";
        editor.SaveCommand.Execute(null);
        Assert.Equal("Write the time like 21:00.", editor.Error);

        editor.Time = "21:00";
        editor.SaveCommand.Execute(null);
        Assert.Equal("Another entry already runs at this time on some of these days.", editor.Error);

        editor.Time = "22:00";
        editor.SetUseBrightness(false);
        editor.SaveCommand.Execute(null);
        Assert.Equal("Choose at least one thing to do.", editor.Error);

        editor.SetUseBlueLight(true);
        editor.SetAllMonitors(false);
        foreach (var monitor in editor.Monitors)
        {
            monitor.IsOn = false;
        }

        editor.SaveCommand.Execute(null);
        Assert.Equal("Choose at least one monitor.", editor.Error);

        foreach (var day in editor.Days)
        {
            day.IsOn = false;
        }

        editor.Monitors[0].IsOn = true;
        editor.SaveCommand.Execute(null);
        Assert.Equal("Choose at least one day.", editor.Error);
        Assert.Single(h.Schedule.Data.Entries);
    }

    [Fact]
    public async Task A_deleted_profile_leaves_the_entry_in_need_of_attention()
    {
        using var h = await Started();
        var profile = h.Profiles.Add(new Profile
        {
            Id = "p",
            Name = "Cinema",
            Monitors = [new(h.Vg24.Managed.Id, "VG24V", new Dictionary<string, uint> { [Ids.Brightness] = 5 })],
        })!;
        Add(h, new ScheduleEntry { Id = "a", Time = new(8, 0), ProfileId = profile.Id });
        Assert.Equal("Apply profile Cinema", h.Model.Schedule.Items[0].Summary);
        h.Model.Schedule.Items[0].TryCommand.Execute(null);
        await Settle(h);
        Assert.Equal(5u, Brightness(h, h.Vg24));
        int writes = h.WriteCount;

        h.Profiles.Delete(profile.Id);
        h.Model.Schedule.SetEnabledFromUser(true);
        await Settle(h);

        Assert.True(h.Model.Schedule.Items[0].NeedsAttention);
        Assert.Equal(writes, h.WriteCount);
    }

    private static Profile Cinema(Harness h, uint brightness) => new()
    {
        Id = "p" + brightness,
        Name = "Cinema " + brightness,
        Monitors = [new(h.Vg24.Managed.Id, "VG24V", new Dictionary<string, uint> { [Ids.Brightness] = brightness })],
    };

    [Fact]
    public async Task A_brightness_entry_leaves_the_applied_profile_selected()
    {
        using var h = await Started();
        h.Profiles.Add(Cinema(h, 10));
        await h.Model.Profiles.ApplyAsync("p10");
        await h.SettleAsync();
        string heading = h.Model.Profiles.Heading;
        Add(h, Entry("Day", 8, 20));

        h.Model.Schedule.SetEnabledFromUser(true);
        await Settle(h);

        Assert.Equal(20u, Brightness(h, h.Vg24));
        Assert.Equal("p10", h.Profiles.Selected!.Id);
        Assert.True(h.Profiles.IsSelectedChanged);
        Assert.Equal(heading, h.Model.Profiles.Heading);
    }

    [Fact]
    public async Task An_entry_with_a_profile_selects_it()
    {
        using var h = await Started();
        h.Profiles.Add(Cinema(h, 10));
        h.Profiles.Add(Cinema(h, 5));
        await h.Model.Profiles.ApplyAsync("p10");
        await h.SettleAsync();
        Add(h, new ScheduleEntry { Id = "a", Time = new(8, 0), ProfileId = "p5" });

        h.Model.Schedule.SetEnabledFromUser(true);
        await Settle(h);

        Assert.Equal("Selected profile: Cinema 5", h.Model.Profiles.Heading);
        Assert.False(h.Profiles.IsSelectedChanged);
    }

    [Fact]
    public async Task A_profile_the_user_applies_during_a_schedule_run_stays_selected()
    {
        using var h = await Started();
        h.Profiles.Add(Cinema(h, 10));
        h.Profiles.Add(Cinema(h, 5));
        Add(h, new ScheduleEntry { Id = "a", Time = new(8, 0), ProfileId = "p5" });
        h.Demo.Vg24.Latency = TimeSpan.FromMilliseconds(100);

        h.Model.Schedule.SetEnabledFromUser(true);
        var applied = h.Model.Profiles.ApplyAsync("p10");
        await applied;
        h.Demo.Vg24.Latency = TimeSpan.Zero;
        await Settle(h);

        Assert.Equal("p10", h.Settings.Current.SelectedProfile);
    }

    [Fact]
    public async Task Linked_brightness_takes_the_new_level()
    {
        using var h = await Started();
        h.Monitors.SetLinkedFromUser(true);
        Add(h, Entry("Night", 21, 15));

        h.Model.Schedule.SetEnabledFromUser(true);
        await Settle(h);

        Assert.Equal(15, h.Monitors.LinkedLevel);
        Assert.Equal(0, h.Monitors.Offset(h.Vg27.Managed.Key));
        Assert.Equal(0, h.Monitors.Offset(h.Vg24.Managed.Key));
    }
}
