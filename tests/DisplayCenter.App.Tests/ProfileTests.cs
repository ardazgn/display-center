using DisplayCenter.App.Services;
using DisplayCenter.App.ViewModels;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Hotkeys;
using DisplayCenter.Core.Profiles;
using DisplayCenter.Core.Sessions;
using Ids = DisplayCenter.Core.Features.FeatureCatalog.Ids;

namespace DisplayCenter.App.Tests;

public sealed class ProfileTests
{
    private static async Task<Harness> StartAsync()
    {
        var h = new Harness();
        await h.ScanAsync();
        return h;
    }

    private static Profile Make(Harness h, string id, uint brightness, uint contrast = 80) => new()
    {
        Id = id,
        Name = id,
        Monitors =
        [
            new MonitorProfile(h.Vg24.Managed.Id, "ASUS VG24V", new Dictionary<string, uint>
            {
                [Ids.Brightness] = brightness,
                [Ids.Contrast] = contrast,
            }),
        ],
    };

    [Fact]
    public async Task A_new_profile_holds_the_usual_settings_and_opening_the_editor_writes_nothing()
    {
        using var h = await StartAsync();
        h.Main.ShowProfiles();
        Assert.True(h.Model.Profiles.IsEmpty);

        await h.Model.Profiles.NewAsync();
        var editor = h.Model.Profiles.Editor!;

        Assert.Equal(["ASUS VG27VQM", "ASUS VG24V"], editor.Monitors.Select(m => m.Name));
        // GameVisual is verified on the VG27VQM, so it is offered and ticked there without experimental features.
        // The other ASUS settings are offered but left for the user to tick.
        string[] usual = [Ids.Brightness, Ids.Contrast, Ids.ColorPreset];
        Assert.Equal(
            [.. usual, Ids.GameVisual],
            editor.Monitors[0].Settings.Where(s => s.IsIncluded).Select(s => s.FeatureId));
        Assert.Equal(usual, editor.Monitors[1].Settings.Where(s => s.IsIncluded).Select(s => s.FeatureId));
        Assert.Contains(editor.Monitors[0].Settings, s => s.FeatureId == Ids.Timer && !s.IsIncluded);

        // Saturation can go in a profile; only a monitor that lists it has it.
        Assert.Contains(editor.Monitors[0].Settings, s => s.FeatureId == Ids.Saturation && !s.IsIncluded);
        Assert.DoesNotContain(editor.Monitors[1].Settings, s => s.FeatureId == Ids.Saturation);
        Assert.All(editor.Monitors, m => Assert.DoesNotContain(m.Settings, s => s.FeatureId == Ids.Input));

        editor.Monitors[0].Settings[0].SetValueFromUser(66);
        editor.Name = " Night ";
        editor.SaveCommand.Execute(null);

        var saved = Assert.Single(h.Profiles.Profiles);
        Assert.Equal("Night", saved.Name);
        Assert.Equal(66u, saved.Monitors[0].Settings[Ids.Brightness]);
        Assert.Null(h.Model.Profiles.Editor);
        Assert.Equal(0, h.WriteCount);
    }

    [Fact]
    public async Task The_editor_explains_what_is_missing()
    {
        using var h = await StartAsync();
        h.Profiles.Add(Make(h, "Night", 10));
        await h.Model.Profiles.NewAsync();
        var editor = h.Model.Profiles.Editor!;

        editor.Name = "night";
        editor.SaveCommand.Execute(null);
        Assert.Equal("Another profile already has this name.", editor.Error);

        editor.Name = "Other";
        foreach (var monitor in editor.Monitors)
        {
            monitor.SetIncludedFromUser(false);
        }

        editor.SaveCommand.Execute(null);
        Assert.Equal("Tick at least one setting.", editor.Error);
        Assert.Single(h.Profiles.Profiles);
    }

    [Fact]
    public async Task Including_a_gain_takes_a_user_color_preset_along()
    {
        using var h = await StartAsync();
        await h.Model.Profiles.NewAsync();
        var monitor = h.Model.Profiles.Editor!.Monitors[0];
        var preset = monitor.Settings.First(s => s.FeatureId == Ids.ColorPreset);
        preset.SetIncludedFromUser(false);
        Assert.False(monitor.HasHint);

        monitor.Settings.First(s => s.FeatureId == Ids.RedGain).SetIncludedFromUser(true);

        Assert.True(preset.IsIncluded);
        Assert.Equal(0x0Bu, preset.Value);
        Assert.Contains("user color preset", monitor.Hint, StringComparison.Ordinal);

        preset.SetIncludedFromUser(false);
        Assert.Contains("may be ignored", monitor.Hint, StringComparison.Ordinal);
        Assert.Equal(0, h.WriteCount);
    }

    [Fact]
    public async Task The_quick_panel_heading_says_which_profile_the_monitors_are_on()
    {
        using var h = await StartAsync();
        var model = h.Model.Profiles;
        h.Profiles.Add(Make(h, "dim", 5));
        Assert.Equal("Choose a profile", model.Heading);
        Assert.Equal("Apply the profile dim", model.Items[0].ApplyHint);

        var seen = new List<string>();
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ProfilesViewModel.Heading))
            {
                seen.Add(model.Heading);
            }
        };
        await model.ApplyAsync("dim");
        await h.SettleAsync();

        Assert.Contains("Applying: dim\u2026", seen);
        Assert.Equal("Selected profile: dim", model.Heading);
        Assert.Equal("Selected profile: dim", seen[^1]);
    }

    private static string[] Marked(Harness h) =>
        [.. h.Model.Profiles.Items.Where(i => i.IsActive).Select(i => i.Id)];

    [Fact]
    public async Task Only_the_applied_one_of_identical_profiles_is_selected()
    {
        using var h = await StartAsync();
        h.Profiles.Add(Make(h, "dim", 5));
        h.Profiles.Add(Make(h, "night", 5));

        await h.Model.Profiles.ApplyAsync("night");
        await h.SettleAsync();

        Assert.Equal("Selected profile: night", h.Model.Profiles.Heading);
        Assert.Equal(["night"], Marked(h));
        Assert.Equal(["night"], h.Profiles.TrayProfiles().Where(p => p.IsActive).Select(p => p.Id));
    }

    [Fact]
    public async Task A_change_by_hand_leaves_the_profile_selected()
    {
        using var h = await StartAsync();
        var model = h.Model.Profiles;
        h.Profiles.Add(Make(h, "dim", 5));
        h.Profiles.Add(Make(h, "bright", 90));
        await model.ApplyAsync("dim");
        await h.SettleAsync();
        Assert.False(h.Profiles.IsSelectedChanged);
        Assert.Equal("Selected", model.Items[0].StateText);
        Assert.Equal(model.Heading, model.HeadingTip);

        // Also when the monitors then match another profile.
        h.Vg24.Brightness!.SetFromUser(90);
        await h.SettleAsync();

        Assert.True(h.Profiles.IsSelectedChanged);
        Assert.Equal(["dim"], Marked(h));
        Assert.Equal("Selected profile: dim", model.Heading);
        Assert.Equal(
            "Selected profile: dim\nSome settings differ from the profile. Click it to set them again.",
            model.HeadingTip);
        Assert.Equal("Selected, settings changed since", model.Items[0].StateText);
        Assert.Equal("dim, Selected, settings changed since", model.Items[0].AccessibleName);
        Assert.Equal("", model.Items[1].StateText);
        Assert.Equal("bright", h.Profiles.Next()!.Id);
    }

    [Fact]
    public async Task The_selection_is_stored_and_moves_with_the_next_apply()
    {
        using var h = await StartAsync();
        h.Profiles.Add(Make(h, "dim", 5));
        h.Profiles.Add(Make(h, "bright", 90));
        await h.Model.Profiles.ApplyAsync("dim");
        await h.SettleAsync();
        h.Vg24.Brightness!.SetFromUser(40);
        await h.SettleAsync();

        h.Settings.Flush();
        using var settings = new SettingsService(h.SettingsStore(), Log.None);
        var reloaded = new ProfileService(h.ProfileStore(), settings, h.Service, h.Ui, Log.None);
        Assert.Equal("dim", reloaded.Selected!.Id);
        Assert.True(reloaded.IsSelectedChanged);
        Assert.Equal("bright", reloaded.Next()!.Id);

        await h.Model.Profiles.ApplyAsync("bright");
        await h.SettleAsync();
        Assert.Equal("bright", h.Settings.Current.SelectedProfile);
        Assert.Equal(["bright"], Marked(h));
    }

    [Fact]
    public async Task An_apply_where_nothing_took_keeps_the_selection()
    {
        using var h = await StartAsync();
        h.Profiles.Add(Make(h, "dim", 5));
        h.Profiles.Add(Make(h, "stuck", 90, contrast: 40));
        h.Profiles.Add(Make(h, "third", 60));
        await h.Model.Profiles.ApplyAsync("dim");
        await h.SettleAsync();
        h.Demo.Vg24.IgnoreWrites(Vcp.Brightness);
        h.Demo.Vg24.IgnoreWrites(Vcp.Contrast);

        await h.Model.Profiles.ApplyAsync("stuck");
        await h.SettleAsync();

        Assert.Equal("dim", h.Settings.Current.SelectedProfile);
        Assert.Equal(["dim"], Marked(h));

        // The hotkey still moves on.
        Assert.Equal("third", h.Profiles.Next()!.Id);
    }

    [Fact]
    public async Task Without_a_stored_selection_the_matching_profile_is_shown()
    {
        using var h = await StartAsync();
        h.Profiles.Add(Make(h, "other", 90));
        h.Profiles.Add(Make(h, "now", 20, contrast: h.Demo.Vg24.CurrentValue(Vcp.Contrast)));

        h.Settings.Update(s => s with { SelectedProfile = null });
        h.Vg24.Brightness!.SetFromUser(20);
        await h.SettleAsync();
        Assert.Equal(["now"], Marked(h));

        h.Vg24.Brightness!.SetFromUser(25);
        await h.SettleAsync();
        Assert.Empty(Marked(h));
        Assert.False(h.Profiles.IsSelectedChanged);
        Assert.Equal("Choose a profile", h.Model.Profiles.Heading);
    }

    [Fact]
    public async Task A_new_profile_is_selected_only_when_none_is()
    {
        using var h = await StartAsync();
        uint contrast = h.Demo.Vg24.CurrentValue(Vcp.Contrast);
        h.Profiles.Add(Make(h, "elsewhere", 90, contrast));
        Assert.Null(h.Settings.Current.SelectedProfile);

        h.Profiles.Add(Make(h, "first", 20, contrast));
        Assert.Equal("first", h.Settings.Current.SelectedProfile);
        Assert.Equal(["first"], Marked(h));

        h.Profiles.Add(Make(h, "second", 20, contrast));
        Assert.Equal("first", h.Settings.Current.SelectedProfile);
        Assert.Equal(["first"], Marked(h));
    }

    [Fact]
    public async Task Deleting_the_selected_profile_falls_back_to_the_matching_one()
    {
        using var h = await StartAsync();
        h.Profiles.Add(Make(h, "dim", 5));
        h.Profiles.Add(Make(h, "night", 5));
        await h.Model.Profiles.ApplyAsync("night");
        await h.SettleAsync();

        h.Model.Profiles.Delete("night");

        Assert.Null(h.Settings.Current.SelectedProfile);
        Assert.Equal(["dim"], Marked(h));
    }

    [Fact]
    public async Task Applying_is_quiet_on_success_and_marks_the_active_profile()
    {
        using var h = await StartAsync();
        h.Profiles.Add(Make(h, "dim", 5));
        var item = Assert.Single(h.Model.Profiles.Items);
        Assert.False(item.IsActive);

        var report = await h.Model.Profiles.ApplyAsync("dim");
        await h.SettleAsync();

        Assert.True(report!.Succeeded);
        Assert.Equal(5u, h.Demo.Vg24.CurrentValue(Vcp.Brightness));
        Assert.Empty(h.Model.Profiles.ResultLines);
        Assert.True(item.IsActive);
        Assert.False(item.IsApplying);
    }

    [Fact]
    public async Task What_did_not_stick_is_named()
    {
        using var h = await StartAsync();
        h.Demo.Vg24.IgnoreWrites(Vcp.Contrast);
        h.Profiles.Add(Make(h, "p", 50, contrast: 40));

        await h.Model.Profiles.ApplyAsync("p");
        await h.SettleAsync();

        Assert.Equal(["Contrast on ASUS VG24V could not be set."], h.Model.Profiles.ResultLines);
    }

    [Fact]
    public async Task Starting_another_profile_cancels_the_first()
    {
        using var h = await StartAsync();
        h.Demo.Vg24.Latency = TimeSpan.FromMilliseconds(100);
        h.Profiles.Add(Make(h, "a", 90, contrast: 10));
        h.Profiles.Add(Make(h, "b", 35, contrast: 60));

        var first = h.Model.Profiles.ApplyAsync("a");
        var second = h.Model.Profiles.ApplyAsync("b");

        Assert.Null(await first);
        Assert.NotNull(await second);
        h.Demo.Vg24.Latency = TimeSpan.Zero;
        await h.SettleAsync();
        Assert.Equal(35u, h.Demo.Vg24.CurrentValue(Vcp.Brightness));
        Assert.Equal(60u, h.Demo.Vg24.CurrentValue(Vcp.Contrast));
    }

    [Fact]
    public async Task Profiles_are_reordered_and_deleted_only_after_a_yes()
    {
        using var h = await StartAsync();
        h.Profiles.Add(Make(h, "a", 1));
        h.Profiles.Add(Make(h, "b", 2));
        h.Model.Shortcuts.RowFor(HotkeyAction.ApplyProfile("b"))
            .Record(new HotkeyGesture(HotkeyModifiers.Control | HotkeyModifiers.Alt, 0x79));

        h.Model.Profiles.Items[1].MoveUpCommand.Execute(null);
        Assert.Equal(["b", "a"], h.Profiles.Profiles.Select(p => p.Id));

        h.Model.Profiles.Items[0].DeleteCommand.Execute(null);
        Assert.True(h.Main.IsConfirming);
        h.Main.CancelConfirmation();
        Assert.Equal(2, h.Profiles.Profiles.Count);

        h.Model.Profiles.Items[0].DeleteCommand.Execute(null);
        h.Main.Confirmation!.ConfirmCommand.Execute(null);

        Assert.Equal("a", Assert.Single(h.Profiles.Profiles).Id);
        Assert.Null(h.Hotkeys.Get(HotkeyAction.ApplyProfile("b")));
        Assert.DoesNotContain(h.Settings.Current.Hotkeys, e => e.Action == "apply-profile:b");
        Assert.Equal(0, h.WriteCount);
    }

    [Fact]
    public async Task An_absent_monitor_is_named_and_survives_editing()
    {
        using var h = await StartAsync();
        var gone = new MonitorProfile(
            new MonitorId("DEL1234", "x"), "DELL U2723QE",
            new Dictionary<string, uint> { [Ids.Brightness] = 40 });
        h.Profiles.Add(Make(h, "p", 20) with { Monitors = [.. Make(h, "p", 20).Monitors, gone] });

        Assert.Contains("DELL U2723QE (not connected): Brightness", h.Model.Profiles.Items[0].Summary,
            StringComparison.Ordinal);
        await h.Model.Profiles.EditAsync("p");
        var editor = h.Model.Profiles.Editor!;
        Assert.False(editor.Monitors.Single(m => m.Name == "DELL U2723QE").IsConnected);
        Assert.False(editor.Monitors.Single(m => m.Name == "ASUS VG27VQM").IsIncluded);
        editor.SaveCommand.Execute(null);

        var saved = h.Profiles.Profiles[0];
        Assert.Equal(2, saved.Monitors.Count);
        Assert.Equal(40u, saved.Monitors.Single(m => m.Id == gone.Id).Settings[Ids.Brightness]);
    }

    [Fact]
    public async Task A_profile_applied_while_linked_becomes_the_new_distance()
    {
        using var h = await StartAsync();
        h.Monitors.SetLinkedFromUser(true);
        var profile = Make(h, "p", 70) with
        {
            Monitors =
            [
                new MonitorProfile(h.Vg27.Managed.Id, "27", new Dictionary<string, uint> { [Ids.Brightness] = 40 }),
                new MonitorProfile(h.Vg24.Managed.Id, "24", new Dictionary<string, uint> { [Ids.Brightness] = 70 }),
            ],
        };
        h.Profiles.Add(profile);

        await h.Model.Profiles.ApplyAsync("p");
        await h.SettleAsync();

        Assert.Equal(70, h.Monitors.LinkedLevel);
        Assert.Equal(-30, h.Monitors.Offset(h.Vg27.Managed.Key));
        Assert.Equal(0, h.Monitors.Offset(h.Vg24.Managed.Key));
    }

    [Fact]
    public async Task Sharpness_moves_in_the_steps_the_monitor_lists()
    {
        using var h = await StartAsync();
        // The demo monitor starts in Racing, which fixes the sharpness.
        var sharpness = Harness.Range(h.Vg27, Ids.Sharpness);
        Assert.False(sharpness.IsEnabled);
        h.Demo.Vg27.SetValue(Vcp.DisplayMode, 2, 8);
        await h.Vg27.Managed.Session.RefreshAsync();
        h.Ui.Pump();
        Assert.True(sharpness.IsEnabled);
        Assert.Equal([0, 10, 20, 30, 40, 50, 60, 70, 80, 90, 100], sharpness.Ticks);

        sharpness.SetFromUser(34);
        await h.SettleAsync();

        Assert.Equal(30, sharpness.SliderValue);
        Assert.Equal(30u, h.Demo.Vg27.CurrentValue(Vcp.Sharpness));
    }
}
