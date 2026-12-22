using System.Windows.Input;
using DisplayCenter.App.Controls;
using DisplayCenter.App.Services;
using DisplayCenter.App.ViewModels;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Hotkeys;
using DisplayCenter.Core.Profiles;

namespace DisplayCenter.App.Tests;

public sealed class HotkeyTests
{
    private const HotkeyModifiers CtrlAlt = HotkeyModifiers.Control | HotkeyModifiers.Alt;

    private sealed class RecordingHud : IHud
    {
        public List<HudViewModel> Shown { get; } = [];

        public void Show(HudViewModel content) => Shown.Add(content);
    }

    private sealed class Setup : IDisposable
    {
        private Setup(Harness h)
        {
            H = h;
            Router = new HotkeyRouter(
                h.Monitors, h.Model.Profiles, h.Profiles, h.Settings, h.Model.Prompt, Hud, () => PanelToggles++);
        }

        public Harness H { get; }

        public RecordingHud Hud { get; } = new();

        public HotkeyRouter Router { get; }

        public int PanelToggles { get; private set; }

        public static async Task<Setup> StartAsync()
        {
            var h = new Harness();
            await h.ScanAsync();
            h.Hotkeys.Start();
            return new Setup(h);
        }

        public async Task RunAsync(HotkeyAction action)
        {
            await Router.RunAsync(action);
            await H.SettleAsync();
        }

        public (uint Vg27, uint Vg24) Brightness =>
            (H.Demo.Vg27.CurrentValue(Vcp.Brightness), H.Demo.Vg24.CurrentValue(Vcp.Brightness));

        public void Dispose() => H.Dispose();
    }

    [Fact]
    public async Task The_defaults_are_registered_and_only_brightness_repeats()
    {
        using var s = await Setup.StartAsync();

        Assert.Equal(
            [("Ctrl+Alt+D", false), ("Ctrl+Alt+PageDown", true), ("Ctrl+Alt+PageUp", true)],
            s.H.Registrar.Registered.Values.Order());
        Assert.Equal(0, s.H.WriteCount);
    }

    [Fact]
    public async Task A_pressed_combination_reports_its_action()
    {
        using var s = await Setup.StartAsync();
        var heard = new List<HotkeyAction>();
        s.H.Hotkeys.Triggered += (_, a) => heard.Add(a);

        s.H.Registrar.Press("Ctrl+Alt+PageUp");
        s.H.Hotkeys.Suspend();
        Assert.Empty(s.H.Registrar.Registered);
        s.H.Hotkeys.Resume();

        Assert.Equal([HotkeyAction.BrightnessUp], heard);
        Assert.Equal(3, s.H.Registrar.Registered.Count);
    }

    [Fact]
    public async Task A_combination_another_program_holds_is_said_beside_it()
    {
        using var s = await Setup.StartAsync();
        s.H.Registrar.Taken.Add("Ctrl+Alt+F9");
        var row = s.H.Model.Shortcuts.RowFor(HotkeyAction.NextProfile);

        row.SetRecording(true);
        row.Record(new HotkeyGesture(CtrlAlt, 0x78));
        Assert.Empty(s.H.Registrar.Registered);
        row.SetRecording(false);

        Assert.Equal(HotkeyStatus.Taken, s.H.Hotkeys.StatusOf(HotkeyAction.NextProfile));
        Assert.StartsWith("Another program", row.Message, StringComparison.Ordinal);
        Assert.Equal("Ctrl+Alt+F9", row.GestureText);
    }

    [Fact]
    public async Task Rejections_are_explained_and_change_nothing()
    {
        using var s = await Setup.StartAsync();
        var row = s.H.Model.Shortcuts.RowFor(HotkeyAction.NextProfile);

        row.Record(new HotkeyGesture(CtrlAlt, 'Q'));
        Assert.Contains("AltGr", row.Message, StringComparison.Ordinal);
        row.Record(new HotkeyGesture(CtrlAlt, 'D'));
        Assert.Contains("Open or close the quick panel", row.Message, StringComparison.Ordinal);
        row.Record(new HotkeyGesture(HotkeyModifiers.None, 'A'));
        Assert.StartsWith("Hold Ctrl or Alt", row.Message, StringComparison.Ordinal);
        Assert.Equal("", row.GestureText);
        Assert.Empty(s.H.Settings.Current.Hotkeys);
    }

    [Fact]
    public async Task A_new_layout_that_types_the_combination_switches_it_off_without_losing_it()
    {
        using var s = await Setup.StartAsync();
        s.H.Layouts.AltGr.Add('D');

        s.H.Hotkeys.Revalidate();

        var row = s.H.Model.Shortcuts.RowFor(HotkeyAction.ToggleQuickPanel);
        Assert.Equal(2, s.H.Registrar.Registered.Count);
        Assert.Equal("Ctrl+Alt+D", row.GestureText);
        Assert.Contains("is off", row.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Removed_hotkeys_stay_removed_after_a_restart()
    {
        using var s = await Setup.StartAsync();
        s.H.Model.Shortcuts.RowFor(HotkeyAction.ToggleQuickPanel).Clear();

        using var again = new HotkeyService(new FakeRegistrar(), s.H.Layouts, s.H.Settings, Log.None);

        Assert.Null(again.Get(HotkeyAction.ToggleQuickPanel));
        Assert.NotNull(again.Get(HotkeyAction.BrightnessUp));
    }

    [Fact]
    public async Task Brightness_keys_move_all_monitors_and_keep_their_distance()
    {
        using var s = await Setup.StartAsync();

        await s.RunAsync(HotkeyAction.BrightnessUp);
        Assert.Equal((40u, 30u), s.Brightness);
        Assert.Equal([40, 30], s.Hud.Shown[^1].Lines.Select(l => l.Percent));

        // Down past the bottom of the darker one: the distance comes back on the way up.
        for (int i = 0; i < 4; i++)
        {
            await s.RunAsync(HotkeyAction.BrightnessDown);
        }

        Assert.Equal((0u, 0u), s.Brightness);
        await s.RunAsync(HotkeyAction.BrightnessUp);
        Assert.Equal((10u, 0u), s.Brightness);
        await s.RunAsync(HotkeyAction.BrightnessUp);
        Assert.Equal((20u, 10u), s.Brightness);
    }

    [Fact]
    public async Task A_slider_moved_between_presses_is_taken_into_account()
    {
        using var s = await Setup.StartAsync();
        await s.RunAsync(HotkeyAction.BrightnessUp);

        s.H.Vg24.Brightness!.SetFromUser(75);
        await s.H.SettleAsync();
        await s.RunAsync(HotkeyAction.BrightnessUp);

        Assert.Equal((50u, 85u), s.Brightness);
    }

    [Fact]
    public async Task Linked_brightness_keys_move_the_shared_level_and_keep_offsets()
    {
        using var s = await Setup.StartAsync();
        s.H.Monitors.SetLinkedFromUser(true);

        await s.RunAsync(HotkeyAction.BrightnessUp);
        Assert.Equal((40u, 30u), s.Brightness);
        Assert.Equal(40, s.H.Monitors.LinkedLevel);
        Assert.Equal(-10, s.H.Monitors.Offset(s.H.Vg24.Managed.Key));

        for (int i = 0; i < 8; i++)
        {
            await s.RunAsync(HotkeyAction.BrightnessUp);
        }

        Assert.Equal((100u, 90u), s.Brightness);
        Assert.Equal(100, s.H.Monitors.LinkedLevel);
        await s.RunAsync(HotkeyAction.BrightnessDown);
        Assert.Equal((90u, 80u), s.Brightness);
        Assert.Equal(-10, s.H.Monitors.Offset(s.H.Vg24.Managed.Key));
    }

    [Fact]
    public async Task A_level_above_every_monitor_does_not_swallow_presses()
    {
        using var s = await Setup.StartAsync();
        s.H.Monitors.SetLinkedFromUser(true);
        s.H.Monitors.SetLinkedLevelFromUser(100);
        s.H.Vg27.Brightness!.SetFromUser(60);
        await s.H.SettleAsync();

        await s.RunAsync(HotkeyAction.BrightnessUp);

        Assert.Equal((70u, 100u), s.Brightness);
    }

    [Fact]
    public async Task Linked_keys_start_from_what_something_else_set()
    {
        using var s = await Setup.StartAsync();
        s.H.Monitors.SetLinkedFromUser(true);
        s.H.Demo.Vg24.SetValue(Vcp.Brightness, 55, 100);
        await s.H.Service.RefreshAllAsync();
        await s.H.SettleAsync();

        await s.RunAsync(HotkeyAction.BrightnessUp);

        Assert.Equal((40u, 65u), s.Brightness);
        Assert.Equal(65 - s.H.Monitors.LinkedLevel, s.H.Monitors.Offset(s.H.Vg24.Managed.Key));
    }

    [Fact]
    public async Task The_on_screen_confirmation_can_be_switched_off()
    {
        using var s = await Setup.StartAsync();
        s.H.Model.Settings.SetShowHud(false);

        await s.RunAsync(HotkeyAction.BrightnessUp);
        await s.RunAsync(HotkeyAction.ToggleQuickPanel);

        Assert.Empty(s.Hud.Shown);
        Assert.Equal(1, s.PanelToggles);
    }

    [Fact]
    public async Task Next_profile_walks_the_list_and_confirms_by_name()
    {
        using var s = await Setup.StartAsync();
        foreach (var (name, value) in new[] { ("a", 5u), ("b", 6u) })
        {
            s.H.Profiles.Add(new Profile
            {
                Id = name,
                Name = name,
                Monitors =
                [
                    new MonitorProfile(s.H.Vg24.Managed.Id, "24",
                        new Dictionary<string, uint> { [FeatureCatalog.Ids.Brightness] = value }),
                ],
            });
        }

        await s.RunAsync(HotkeyAction.NextProfile);
        Assert.Equal(5u, s.Brightness.Vg24);
        await s.RunAsync(HotkeyAction.NextProfile);
        Assert.Equal(6u, s.Brightness.Vg24);
        Assert.Equal("b", s.Hud.Shown[^1].Title);
        Assert.Null(s.Hud.Shown[^1].Detail);
    }

    [Fact]
    public async Task An_input_hotkey_asks_before_switching()
    {
        using var s = await Setup.StartAsync();
        var action = HotkeyAction.SwitchInput(s.H.Vg27.Managed.Id, 0x11);

        await s.RunAsync(action);
        Assert.True(s.H.Model.Prompt.IsConfirming);
        Assert.Equal(0, s.H.WriteCount);
        s.H.Model.Prompt.CancelConfirmation();
        await s.H.SettleAsync();
        Assert.Equal(0, s.H.WriteCount);

        await s.RunAsync(action);
        s.H.Model.Prompt.Confirmation!.ConfirmCommand.Execute(null);
        await s.H.SettleAsync();
        Assert.Equal(0x11u, s.H.Demo.Vg27.CurrentValue(Vcp.InputSource));
    }

    [Fact]
    public async Task The_question_goes_when_its_monitor_does()
    {
        using var s = await Setup.StartAsync();
        await s.RunAsync(HotkeyAction.SwitchInput(s.H.Vg27.Managed.Id, 0x11));

        s.H.Demo.Unplugged = true;
        await s.H.ScanAsync();

        Assert.False(s.H.Model.Prompt.IsConfirming);
        Assert.Empty(s.H.Monitors.Items);
    }

    [Fact]
    public async Task The_recorder_handles_its_keys()
    {
        using var s = await Setup.StartAsync();
        var row = s.H.Model.Shortcuts.RowFor(HotkeyAction.NextProfile);
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var recorder = new HotkeyRecorder { DataContext = row };
                Assert.False(recorder.HandleKey(Key.Tab, ModifierKeys.None));
                Assert.True(recorder.HandleKey(Key.LeftCtrl, ModifierKeys.Control));
                Assert.Equal("Ctrl+…", recorder.Pending);
                recorder.HandleKey(Key.F9, ModifierKeys.Control | ModifierKeys.Alt);
                Assert.Equal("Ctrl+Alt+F9", row.GestureText);
                recorder.HandleKey(Key.Escape, ModifierKeys.None);
                Assert.Equal("Ctrl+Alt+F9", row.GestureText);
                recorder.HandleKey(Key.Back, ModifierKeys.None);
                Assert.Equal("", row.GestureText);
            }
            catch (Exception e)
            {
                failure = e;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.True(failure is null, failure?.ToString());
    }
}
