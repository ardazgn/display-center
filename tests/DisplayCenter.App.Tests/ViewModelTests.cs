using DisplayCenter.App.Localization;
using DisplayCenter.App.Services;
using DisplayCenter.App.ViewModels;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Sessions;
using DisplayCenter.Core.Settings;

namespace DisplayCenter.App.Tests;

public sealed class ViewModelTests
{
    private static async Task<Harness> Ready(Func<Core.Settings.AppSettings, Core.Settings.AppSettings>? settings = null)
    {
        var harness = new Harness(settings);
        await harness.ScanAsync();
        return harness;
    }

    [Fact]
    public async Task Scanning_and_opening_every_page_writes_nothing()
    {
        using var h = await Ready(s => s with { ShowExperimental = true, LinkedBrightness = true });

        foreach (var monitor in h.Monitors.Items)
        {
            h.Main.Page = monitor;
            _ = monitor.About;
        }

        h.Main.ShowSettings();
        await h.Service.RefreshAllAsync();
        await h.SettleAsync();

        Assert.Equal(0, h.WriteCount);
        Assert.True(h.Monitors.IsLinked);
    }

    [Fact]
    public async Task A_value_above_the_maximum_is_shown_and_left_alone()
    {
        using var h = await Ready();
        var sharpness = Harness.Range(h.Vg24, FeatureCatalog.Ids.Sharpness);

        Assert.Equal("125", sharpness.ValueText);
        Assert.Equal(100, sharpness.SliderValue);
        Assert.NotNull(sharpness.Message);

        sharpness.SetFromUser(100); // Where the slider already is.
        await h.SettleAsync();

        Assert.Equal(0, h.WriteCount);
    }

    [Fact]
    public async Task Saturation_sits_with_the_color_settings_of_a_monitor_that_lists_it()
    {
        using var h = await Ready();

        var color = h.Vg27.Sections.Single(s => s.Kind == SectionKind.Color);
        Assert.Contains(color.Rows, r => r.Id == FeatureCatalog.Ids.Saturation);
        Assert.Equal("Saturation", Harness.Range(h.Vg27, FeatureCatalog.Ids.Saturation).Name);
        Assert.DoesNotContain(
            h.Vg24.Sections.SelectMany(s => s.Rows.Concat(s.AdvancedRows)),
            r => r.Id == FeatureCatalog.Ids.Saturation);
    }

    [Fact]
    public async Task Monitor_states_are_reported()
    {
        using var h = await Ready();

        Assert.True(h.Vg27.IsReady);
        Assert.True(h.Silent.IsNotResponding);
        Assert.False(h.Silent.HasBrightness);
        Assert.False(h.Monitors.IsEmpty);

        h.Demo.Unplugged = true;
        await h.ScanAsync();

        Assert.True(h.Monitors.IsEmpty);
    }

    [Fact]
    public async Task Rescan_keeps_the_sessions_of_monitors_still_present()
    {
        using var h = await Ready();
        var vg27 = h.Vg27;
        var session = vg27.Managed.Session;

        h.Demo.IncludeSilent = false;
        await h.ScanAsync();

        Assert.Equal(2, h.Monitors.Items.Count);
        Assert.Same(vg27, h.Vg27);
        Assert.Same(session, h.Vg27.Managed.Session);
    }

    [Fact]
    public async Task A_user_change_is_shown_at_once_and_written()
    {
        using var h = await Ready();
        var brightness = h.Vg27.Brightness!;

        brightness.SetFromUser(55);

        Assert.Equal("55", brightness.ValueText);
        await h.SettleAsync();
        Assert.Equal(55u, h.Demo.Vg27.CurrentValue(Vcp.Brightness));
        Assert.Equal("55", brightness.ValueText);
        Assert.Null(brightness.Message);
    }

    [Fact]
    public async Task Late_read_backs_do_not_move_the_slider_back()
    {
        using var h = await Ready();
        var brightness = h.Vg27.Brightness!;

        foreach (int value in Enumerable.Range(31, 40))
        {
            brightness.SetFromUser(value);
            h.Ui.Pump();
            Assert.Equal(value, brightness.SliderValue);
        }

        await h.SettleAsync();
        Assert.Equal(70, brightness.SliderValue);
        Assert.Equal(70u, h.Demo.Vg27.CurrentValue(Vcp.Brightness));
    }

    [Fact]
    public async Task A_rejected_write_reverts_and_says_so()
    {
        using var h = await Ready();
        h.Demo.Vg27.IgnoreWrites(Vcp.Brightness);
        var brightness = h.Vg27.Brightness!;

        brightness.SetFromUser(90);
        await h.SettleAsync();

        Assert.Equal("30", brightness.ValueText);
        Assert.True(brightness.IsError);
        Assert.Equal("The monitor did not accept the change.", brightness.Message);
        Assert.True(brightness.IsEnabled);
    }

    [Fact]
    public async Task A_locked_setting_is_disabled_with_a_reason()
    {
        using var h = await Ready();
        h.Demo.Vg27.Lock(Vcp.Contrast);
        await h.Service.RefreshAllAsync();
        await h.SettleAsync();
        var contrast = Harness.Range(h.Vg27, FeatureCatalog.Ids.Contrast);

        contrast.SetFromUser(10);
        await h.SettleAsync();

        Assert.False(contrast.IsEnabled);
        Assert.Equal("Locked in the monitor's current picture mode.", contrast.Message);
        Assert.Equal(0, h.WriteCount);
    }

    [Fact]
    public async Task Input_is_only_written_after_confirmation()
    {
        using var h = await Ready();
        var input = h.Vg27.Input!;
        var hdmi = input.Options.Single(o => o.Value == 0x11);

        h.Main.Choose(input, hdmi);
        await h.SettleAsync();

        Assert.True(h.Main.IsConfirming);
        Assert.False(h.Flyout.IsConfirming);
        Assert.Equal(0, h.WriteCount);
        Assert.Contains("stop showing this PC", h.Main.Confirmation!.Body, StringComparison.Ordinal);

        h.Main.Confirmation.ConfirmCommand.Execute(null);
        await h.SettleAsync();

        Assert.False(h.Main.IsConfirming);
        Assert.Equal(0x11u, h.Demo.Vg27.CurrentValue(Vcp.InputSource));
        Assert.Single(h.Demo.Vg27.Writes);
        Assert.Equal(0x11u, input.Selected!.Value);
    }

    [Fact]
    public async Task Cancelling_an_input_change_reverts_the_picker()
    {
        using var h = await Ready();
        var input = h.Vg27.Input!;
        var before = input.Selected;
        var seen = new List<OptionItem?>();
        input.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(input.Selected))
            {
                seen.Add(input.Selected);
            }
        };

        h.Flyout.Choose(input, input.Options.Single(o => o.Value == 0x03));
        h.Flyout.CancelConfirmation();
        await h.SettleAsync();

        Assert.False(h.Flyout.IsConfirming);
        Assert.Same(before, input.Selected);
        Assert.Same(before, seen[^1]);
        Assert.Equal(0, h.WriteCount);
    }

    [Fact]
    public async Task The_input_of_this_pc_is_marked_from_the_connection()
    {
        using var h = await Ready();

        Assert.Equal(["DVI 1", "DisplayPort 1 (this PC)", "HDMI 1"], h.Vg27.Input!.Options.Select(o => o.Label));
        Assert.Equal(["DisplayPort 1", "HDMI 1 (this PC)", "HDMI 2"], h.Vg24.Input!.Options.Select(o => o.Label));
    }

    [Fact]
    public async Task A_value_nobody_has_named_shows_its_number()
    {
        var h = new Harness();
        using (h)
        {
            h.Demo.Vg27.SetValue(Vcp.ColorPreset, 0x0C, 0x0C);
            await h.ScanAsync();
            var preset = Assert.IsType<ChoiceFeatureViewModel>(h.Vg27.Feature(FeatureCatalog.Ids.ColorPreset));

            // 0x0C is a known name; 0x20 is not.
            Assert.Equal("User 2", preset.Selected!.Label);
            h.Demo.Vg27.SetValue(Vcp.ColorPreset, 0x20, 0x20);
            await h.Service.RefreshAllAsync();
            await h.SettleAsync();

            Assert.Equal("Unknown (0x20)", preset.Selected!.Label);
            Assert.Equal(0, h.WriteCount);
        }
    }

    [Fact]
    public async Task Unverified_features_are_hidden_until_experimental_is_on()
    {
        using var h = new Harness();
        h.Demo.Vg27Model = "AUS0000";
        await h.ScanAsync();

        Assert.Null(h.Monitor("AUS0000").Feature(FeatureCatalog.Ids.GameVisual));
        Assert.DoesNotContain(h.Monitor("AUS0000").Sections, s => s.Kind == SectionKind.Asus);

        await h.Main.Settings.SetShowExperimentalAsync(true);
        await h.SettleAsync();

        var mode = h.Monitor("AUS0000").Feature(FeatureCatalog.Ids.GameVisual);
        Assert.NotNull(mode);
        Assert.True(mode.IsExperimental);
        Assert.True(mode.IsEnabled);
        Assert.True(h.Monitor("AUS0000").Sections.Single(s => s.Kind == SectionKind.Asus).HasExperimental);
        Assert.DoesNotContain(h.Vg24.Sections, s => s.Kind == SectionKind.Asus);
        Assert.Equal(0, h.WriteCount);
    }

    [Fact]
    public async Task Verified_features_are_shown_without_the_experimental_mark()
    {
        using var h = await Ready();

        var asus = h.Vg27.Sections.Single(s => s.Kind == SectionKind.Asus);
        Assert.False(asus.HasExperimental);
        Assert.Equal(7, asus.Rows.Count);
        Assert.All(asus.Rows, row => Assert.False(row.IsExperimental));
        Assert.Null(h.Vg27.Feature(FeatureCatalog.Ids.Elmb));

        var timer = Assert.IsType<ChoiceFeatureViewModel>(h.Vg27.Feature(FeatureCatalog.Ids.Timer));
        Assert.Equal(["Off", "30 min", "40 min", "50 min", "60 min", "90 min"], timer.Options.Select(o => o.Label));
        Assert.Equal(0, h.WriteCount);
    }

    [Fact]
    public async Task Elmb_is_experimental_and_says_what_else_it_may_do()
    {
        using var h = await Ready(s => s with { ShowExperimental = true });

        var elmb = Assert.IsType<SwitchFeatureViewModel>(h.Vg27.Feature(FeatureCatalog.Ids.Elmb));
        Assert.True(elmb.IsExperimental);
        Assert.True(elmb.IsEnabled);
        Assert.False(elmb.IsOn);
        Assert.Contains("darken", elmb.Message);
        Assert.Null(h.Vg24.Feature(FeatureCatalog.Ids.Elmb));

        // A new profile offers it for this monitor and leaves it unticked.
        await h.Model.Profiles.NewAsync();
        var saved = h.Model.Profiles.Editor!.Monitors[0].Settings.Single(s => s.FeatureId == FeatureCatalog.Ids.Elmb);
        Assert.False(saved.IsIncluded);
        Assert.Equal(["Off", "On"], saved.Options.Select(o => o.Label));
        Assert.Equal(0, h.WriteCount);
    }

    [Theory]
    [InlineData("AUS27EA", "Dynamic", "Dinamik")]
    [InlineData("AUS0000", "3", "3")]
    public async Task The_top_shadow_boost_level_is_named_on_the_vg27vqm_only(string model, string english, string turkish)
    {
        using var h = new Harness();
        h.Demo.Vg27Model = model;
        h.Demo.Vg27.SetValue(Vcp.AsusShadowBoost, 3, 3);
        await h.ScanAsync();
        await h.Main.Settings.SetShowExperimentalAsync(true);
        await h.SettleAsync();

        var row = Assert.IsType<RangeFeatureViewModel>(h.Monitor(model).Feature(FeatureCatalog.Ids.ShadowBoost));
        Assert.Equal(english, row.ValueText);
        await h.Model.Profiles.NewAsync();
        var setting = h.Model.Profiles.Editor!.Monitors[0].Settings
            .Single(s => s.FeatureId == FeatureCatalog.Ids.ShadowBoost);
        Assert.Equal(english, setting.ValueText);
        setting.SetValueFromUser(2);
        Assert.Equal("2", setting.ValueText);
        setting.SetValueFromUser(3);

        Localizer.Instance.Apply(LanguageChoice.Tr);
        try
        {
            Assert.Equal(turkish, row.ValueText);
            Assert.Equal(turkish, setting.ValueText);
        }
        finally
        {
            Localizer.Instance.Apply(LanguageChoice.En);
        }

        Assert.Equal(0, h.WriteCount);
    }

    [Fact]
    public async Task A_monitor_that_goes_back_from_an_input_is_shown_with_a_neutral_note()
    {
        using var h = await Ready();
        h.Demo.Vg24.FallsBack(Vcp.InputSource, h.InputClock, TimeSpan.FromSeconds(2), 0x12);
        var input = h.Vg24.Input!;
        h.Flyout.Choose(input, input.Options.First(o => o.Value == 0x12));
        h.Flyout.Confirmation!.ConfirmCommand.Execute(null);
        await h.SettleAsync();
        Assert.Equal(0x12u, input.Selected!.Value);
        Assert.False(input.HasNote);

        h.InputClock.Wake();
        h.InputClock.NextWake();
        await h.SettleAsync();

        Assert.Equal(0x11u, input.Selected!.Value);
        Assert.Equal("The monitor went back to HDMI 1. It probably found no signal on HDMI 2.", input.Note);
        Assert.Equal(input.Note, input.Message);
        Assert.False(input.IsError);
        Assert.Equal(MonitorStatus.Ready, h.Vg24.Managed.Status);

        Localizer.Instance.Apply(LanguageChoice.Tr);
        try
        {
            Assert.Equal(
                "Monitör önceki girişe (HDMI 1) geri döndü. HDMI 2 girişinde sinyal bulamamış olabilir.", input.Note);
        }
        finally
        {
            Localizer.Instance.Apply(LanguageChoice.En);
        }

        // The next change takes the note away.
        input.SetFromUser(input.Options.First(o => o.Value == 0x0F), confirmed: true);
        await h.SettleAsync();
        Assert.False(input.HasNote);
    }

    [Fact]
    public async Task Cards_follow_the_features_of_each_monitor()
    {
        using var h = await Ready();

        Assert.Equal(
            [SectionKind.Picture, SectionKind.Color, SectionKind.Input, SectionKind.Sound, SectionKind.Asus],
            h.Vg27.Sections.Select(s => s.Kind));
        Assert.Equal(3, h.Vg27.Sections.Single(s => s.Kind == SectionKind.Color).AdvancedRows.Count);
        Assert.Null(h.Vg24.Feature(FeatureCatalog.Ids.Mute));
        Assert.Equal("2.1", h.Vg24.About.Single(a => a.Label == "MCCS version").Value);

        h.Vg24.CopyCapabilitiesCommand.Execute(null);
        Assert.Equal(h.Vg24.Capabilities, h.Clipboard.Text);
    }

    [Fact]
    public async Task Linking_writes_nothing_and_moves_monitors_with_their_offsets()
    {
        using var h = await Ready();

        h.Monitors.SetLinkedFromUser(true);

        Assert.Equal(0, h.WriteCount);
        Assert.Equal(30, h.Monitors.LinkedLevel);

        h.Monitors.SetLinkedLevelFromUser(60);
        await h.SettleAsync();

        Assert.Equal(60u, h.Demo.Vg27.CurrentValue(Vcp.Brightness));
        Assert.Equal(50u, h.Demo.Vg24.CurrentValue(Vcp.Brightness));
    }

    [Fact]
    public async Task Clamping_at_the_ends_does_not_lose_offsets()
    {
        using var h = await Ready();
        h.Monitors.SetLinkedFromUser(true);

        h.Monitors.SetLinkedLevelFromUser(5);
        await h.SettleAsync();

        Assert.Equal(5u, h.Demo.Vg27.CurrentValue(Vcp.Brightness));
        Assert.Equal(0u, h.Demo.Vg24.CurrentValue(Vcp.Brightness));
        Assert.Equal(5, h.Monitors.LinkedLevel);

        h.Monitors.SetLinkedLevelFromUser(40);
        await h.SettleAsync();

        Assert.Equal(30u, h.Demo.Vg24.CurrentValue(Vcp.Brightness));
    }

    [Fact]
    public async Task Moving_one_monitor_while_linked_changes_its_offset()
    {
        using var h = await Ready();
        h.Monitors.SetLinkedFromUser(true);

        h.Vg24.Brightness!.SetFromUser(28);
        await h.SettleAsync();

        Assert.Equal(-2, h.Monitors.Offset(h.Vg24.Managed.Key));
        Assert.Equal(30u, h.Demo.Vg27.CurrentValue(Vcp.Brightness));
        h.Monitors.SetLinkedLevelFromUser(50);
        await h.SettleAsync();
        Assert.Equal(48u, h.Demo.Vg24.CurrentValue(Vcp.Brightness));
    }

    [Fact]
    public async Task Stored_offsets_give_the_shared_level_again_and_outside_changes_update_it()
    {
        using var h = await Ready(s => s with
        {
            LinkedBrightness = true,
            BrightnessOffsets = new Dictionary<string, int> { ["AUS27EA|demo-1"] = 0, ["AUS2420|demo-2"] = -10 },
        });

        Assert.Equal(30, h.Monitors.LinkedLevel);

        // Changed with the monitors' own buttons.
        h.Demo.Vg27.SetValue(Vcp.Brightness, 70, 100);
        h.Demo.Vg24.SetValue(Vcp.Brightness, 60, 100);
        await h.Service.RefreshAllAsync();
        await h.SettleAsync();

        Assert.Equal(70, h.Monitors.LinkedLevel);
        Assert.Equal(0, h.WriteCount);
    }

    [Fact]
    public async Task The_conflict_banner_follows_the_process_probe()
    {
        using var h = await Ready();
        ((FakeProbe)h.Context.Processes).Running = true;

        h.Monitors.CheckForConflicts();
        for (int i = 0; i < 100 && !h.Monitors.HasConflict; i++)
        {
            await Task.Delay(10);
            h.Ui.Pump();
        }

        Assert.True(h.Monitors.HasConflict);
    }

    [Fact]
    public async Task Selection_survives_a_rescan()
    {
        using var h = await Ready();
        h.Main.Page = h.Vg24;

        h.Demo.IncludeSilent = false;
        await h.ScanAsync();

        Assert.Same(h.Vg24, h.Main.Page);
    }
}
