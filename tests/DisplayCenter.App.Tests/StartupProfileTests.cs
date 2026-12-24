using DisplayCenter.App.Services;
using DisplayCenter.App.ViewModels;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Profiles;
using DisplayCenter.Core.Scheduling;
using Ids = DisplayCenter.Core.Features.FeatureCatalog.Ids;

namespace DisplayCenter.App.Tests;

public sealed class StartupProfileTests
{
    private static Profile Make(string id, uint brightness, uint contrast = 42) => new()
    {
        Id = id,
        Name = id,
        AllMonitors = new Dictionary<string, uint> { [Ids.Brightness] = brightness, [Ids.Contrast] = contrast },
    };

    /// <summary>A harness with the profile "dim" (brightness 10, contrast 42) chosen for the start.</summary>
    private static Harness Chosen()
    {
        var h = new Harness();
        h.Profiles.Add(Make("dim", 10));
        h.Settings.Update(s => s with { StartupProfile = "dim" });
        return h;
    }

    private static async Task Settle(Harness h)
    {
        await h.Schedule.Running.WaitAsync(TimeSpan.FromSeconds(30));
        await h.StartupProfile.Running.WaitAsync(TimeSpan.FromSeconds(30));
        await h.SettleAsync();
    }

    private static async Task Scan(Harness h, bool reopen = false)
    {
        await h.Service.RescanAsync(reopen).WaitAsync(TimeSpan.FromSeconds(30));
        h.Ui.Pump();
        await Settle(h);
    }

    private static (uint, uint) Values(MonitorViewModel monitor) => (
        monitor.Managed.Session.GetFeature(Ids.Brightness)!.Value!.Value,
        monitor.Managed.Session.GetFeature(Ids.Contrast)!.Value!.Value);

    [Fact]
    public async Task The_chosen_profile_is_applied_once_to_each_monitor()
    {
        using var h = Chosen();
        h.StartupProfile.Start();
        await Scan(h);

        Assert.Equal((10u, 42u), Values(h.Vg27));
        Assert.Equal((10u, 42u), Values(h.Vg24));
        Assert.Empty(h.Model.Profiles.ResultLines);

        h.Vg27.Brightness!.SetFromUser(45);
        await h.SettleAsync();
        int writes = h.WriteCount;
        await Scan(h);
        await Scan(h, reopen: true);
        Assert.Equal(writes, h.WriteCount);
    }

    [Fact]
    public async Task With_none_chosen_nothing_is_written()
    {
        using var h = new Harness();
        h.Profiles.Add(Make("dim", 10));
        h.StartupProfile.Start();
        await Scan(h);

        Assert.Equal(0, h.WriteCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task What_the_schedule_has_in_force_wins(bool scheduleRuns)
    {
        using var h = Chosen();
        Assert.Equal(ScheduleError.None, h.Schedule.Save(
            new ScheduleEntry { Id = "day", Name = "day", Time = new(8, 0), Brightness = 25 }));
        h.Schedule.SetEnabled(true);

        // Also when the schedule has nothing to apply itself, as after a second start on the same day.
        if (scheduleRuns)
        {
            h.Schedule.Start();
        }

        h.StartupProfile.Start();
        await Scan(h);

        Assert.Equal((25u, 42u), Values(h.Vg27));
        Assert.Equal((25u, 42u), Values(h.Vg24));
        Assert.DoesNotContain(h.Demo.Vg24.Writes, w => w.Value == 10);
    }

    [Fact]
    public async Task The_chosen_profile_is_selected_also_where_the_schedule_overrules_it()
    {
        using var h = Chosen();
        h.Profiles.Add(Make("other", 90));
        h.Settings.Update(s => s with { SelectedProfile = "other" });
        h.Schedule.Save(new ScheduleEntry { Id = "day", Name = "day", Time = new(8, 0), Brightness = 25 });
        h.Schedule.SetEnabled(true);
        h.Schedule.Start();
        h.StartupProfile.Start();
        await Scan(h);

        Assert.Equal("dim", h.Profiles.Selected!.Id);
        Assert.True(h.Profiles.IsSelectedChanged);
        Assert.Equal("Selected profile: dim", h.Model.Profiles.Heading);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_schedule_that_is_off_or_paused_leaves_the_profile_as_it_is(bool paused)
    {
        using var h = Chosen();
        h.Schedule.Save(new ScheduleEntry { Id = "day", Name = "day", Time = new(8, 0), Brightness = 25 });
        if (paused)
        {
            h.Schedule.SetEnabled(true);
            h.Schedule.SetPaused(true);
        }

        h.Schedule.Start();
        h.StartupProfile.Start();
        await Scan(h);

        Assert.Equal((10u, 42u), Values(h.Vg27));
        Assert.Equal((10u, 42u), Values(h.Vg24));
    }

    [Fact]
    public async Task A_late_monitor_gets_it_once()
    {
        using var h = Chosen();
        h.Demo.Vg27.FailNextCalls(int.MaxValue);
        h.StartupProfile.Start();
        await Scan(h);
        Assert.Equal((10u, 42u), Values(h.Vg24));
        Assert.Empty(h.Demo.Vg27.Writes);

        h.Demo.Vg27.FailNextCalls(0);
        await Scan(h);
        Assert.Equal((10u, 42u), Values(h.Vg27));

        h.Vg27.Brightness!.SetFromUser(45);
        await h.SettleAsync();
        await Scan(h, reopen: true);
        Assert.Equal((45u, 42u), Values(h.Vg27));
    }

    [Fact]
    public async Task Choosing_one_in_settings_writes_nothing()
    {
        using var h = new Harness();
        h.Profiles.Add(Make("dim", 10));
        h.StartupProfile.Start();
        await Scan(h);

        h.Model.Settings.SetStartupProfile(h.Model.Settings.StartupProfiles[1]);
        await Scan(h);

        Assert.Equal("dim", h.Settings.Current.StartupProfile);
        Assert.Equal(0, h.WriteCount);
    }

    [Fact]
    public async Task A_profile_the_user_applies_first_ends_it()
    {
        using var h = Chosen();
        h.Profiles.Add(Make("bright", 55, contrast: 60));
        h.Demo.Vg27.FailNextCalls(int.MaxValue);
        h.StartupProfile.Start();
        await Scan(h);

        await h.Model.Profiles.ApplyAsync("bright");
        await Settle(h);
        h.Demo.Vg27.FailNextCalls(0);
        await Scan(h);

        Assert.True(h.Vg27.IsReady);
        Assert.NotEqual(10u, Values(h.Vg27).Item1);
        Assert.NotEqual(42u, Values(h.Vg27).Item2);
        Assert.Equal((55u, 60u), Values(h.Vg24));
    }

    [Fact]
    public void Deleting_the_profile_clears_the_setting()
    {
        using var h = Chosen();
        h.Profiles.Add(Make("other", 90));

        h.Model.Profiles.Delete("other");
        Assert.Equal("dim", h.Settings.Current.StartupProfile);
        h.Model.Profiles.Delete("dim");
        Assert.Null(h.Settings.Current.StartupProfile);
    }

    [Fact]
    public async Task A_failure_stays_on_the_page_when_a_later_monitor_succeeds()
    {
        using var h = Chosen();
        h.Demo.Vg24.IgnoreWrites(Vcp.Contrast);
        h.Demo.Vg27.FailNextCalls(int.MaxValue);
        h.StartupProfile.Start();
        await Scan(h);
        string[] failure = ["Contrast on ASUS VG24V could not be set."];
        Assert.Equal(failure, h.Model.Profiles.ResultLines);

        h.Demo.Vg27.FailNextCalls(0);
        await Scan(h);

        Assert.Equal((10u, 42u), Values(h.Vg27));
        Assert.Equal(failure, h.Model.Profiles.ResultLines);
    }

    [Fact]
    public void The_picker_follows_the_profiles_without_changing_what_is_stored()
    {
        using var h = new Harness(s => s with { StartupProfile = "night" });
        var page = h.Model.Settings;
        string[] Labels() => [.. page.StartupProfiles.Select(c => c.Label)];
        Assert.False(page.HasProfiles);
        Assert.Equal("None", page.StartupProfile.Label);

        h.Profiles.Add(Make("dim", 10));
        h.Profiles.Add(Make("night", 5));
        Assert.True(page.HasProfiles);
        Assert.Equal(["None", "dim", "night"], Labels());
        Assert.Equal("night", page.StartupProfile.Label);

        h.Profiles.Update(Make("night", 5) with { Name = "Late" });
        h.Profiles.Move("night", 0);
        Assert.Equal(["None", "Late", "dim"], Labels());
        Assert.Equal("Late", page.StartupProfile.Label);
        Assert.Equal("night", h.Settings.Current.StartupProfile);

        h.Model.Profiles.Delete("night");
        Assert.Equal(["None", "dim"], Labels());
        Assert.Equal("None", page.StartupProfile.Label);
    }
}
