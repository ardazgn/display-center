using DisplayCenter.Core.Hotkeys;
using DisplayCenter.Core.Sessions;

namespace DisplayCenter.Core.Tests;

public class HotkeyTests
{
    private const HotkeyModifiers CtrlAlt = HotkeyModifiers.Control | HotkeyModifiers.Alt;
    private const int PageUp = 0x21;
    private const int TurkishQ = 0x041F041F;

    private static readonly FakeLayouts NoAltGr = new();

    [Theory]
    [InlineData("Ctrl+Alt+PageUp")]
    [InlineData("Ctrl+Alt+D")]
    [InlineData("Ctrl+Alt+Shift+7")]
    [InlineData("Alt+F9")]
    [InlineData("Ctrl+NumPad5")]
    [InlineData("Ctrl+Shift+Oem102")]
    [InlineData("Ctrl+0xB3")]
    public void Gestures_round_trip(string text)
    {
        Assert.True(HotkeyGesture.TryParse(text, out var gesture));
        Assert.Equal(text, gesture.ToString());
    }

    [Fact]
    public void Parsing_is_lenient_about_order_case_and_spaces()
    {
        Assert.True(HotkeyGesture.TryParse(" alt + CONTROL + pageup ", out var gesture));
        Assert.Equal(new HotkeyGesture(CtrlAlt, PageUp), gesture);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Ctrl+")]
    [InlineData("Ctrl+Ctrl+A")]
    [InlineData("A+Ctrl")]
    [InlineData("Ctrl+A+B")]
    [InlineData("Ctrl+Foo")]
    [InlineData("Hyper+A")]
    [InlineData("Ctrl+0x999")]
    public void Nonsense_does_not_parse(string? text) => Assert.False(HotkeyGesture.TryParse(text, out _));

    [Theory]
    [InlineData("D", HotkeyProblem.NoModifier)]
    [InlineData("F5", HotkeyProblem.NoModifier)]
    [InlineData("Shift+A", HotkeyProblem.ShiftOnly)]
    [InlineData("Shift+1", HotkeyProblem.ShiftOnly)]
    [InlineData("Shift+Insert", HotkeyProblem.ShiftOnly)]
    [InlineData("Shift+F10", HotkeyProblem.ShiftOnly)]
    [InlineData("Shift+F9", HotkeyProblem.None)]
    [InlineData("Ctrl+Shift+A", HotkeyProblem.None)]
    [InlineData("Win+L", HotkeyProblem.Reserved)]
    [InlineData("Ctrl+Win+F9", HotkeyProblem.Reserved)]
    [InlineData("Ctrl+Alt+Delete", HotkeyProblem.Reserved)]
    [InlineData("Alt+Tab", HotkeyProblem.Reserved)]
    [InlineData("Alt+Shift+Tab", HotkeyProblem.Reserved)]
    [InlineData("Alt+F4", HotkeyProblem.Reserved)]
    [InlineData("Alt+Escape", HotkeyProblem.Reserved)]
    [InlineData("Ctrl+Escape", HotkeyProblem.Reserved)]
    [InlineData("Ctrl+Shift+Escape", HotkeyProblem.Reserved)]
    [InlineData("Alt+Space", HotkeyProblem.Reserved)]
    [InlineData("Ctrl+F12", HotkeyProblem.Reserved)]
    [InlineData("Ctrl+0x11", HotkeyProblem.InvalidKey)]
    public void Rules(string text, HotkeyProblem expected)
    {
        Assert.True(HotkeyGesture.TryParse(text, out var gesture));
        Assert.Equal(expected, HotkeyRules.Validate(gesture, NoAltGr));
    }

    [Fact]
    public void Ctrl_Alt_is_rejected_only_where_AltGr_types_something()
    {
        // Turkish Q: AltGr+7 is '{'. Nothing on AltGr+Shift+7.
        var layouts = new FakeLayouts(('7', false));

        Assert.Equal(HotkeyProblem.TypesCharacter, HotkeyRules.Validate(new(CtrlAlt, '7'), layouts));
        Assert.Equal(HotkeyProblem.None, HotkeyRules.Validate(new(CtrlAlt | HotkeyModifiers.Shift, '7'), layouts));
        Assert.Equal(HotkeyProblem.None, HotkeyRules.Validate(new(HotkeyModifiers.Control, '7'), layouts));
        Assert.Equal(HotkeyProblem.None, HotkeyRules.Validate(new(HotkeyModifiers.Alt, '7'), layouts));
        Assert.Equal(
            HotkeyProblem.TypesCharacter,
            HotkeyRules.Validate(new(CtrlAlt | HotkeyModifiers.Shift, 'E'), new FakeLayouts(('E', true))));
    }

    [Fact]
    public void The_real_turkish_q_layout_types_characters_with_AltGr()
    {
        var installed = WindowsKeyboardLayouts.Installed();
        nint turkish = installed.FirstOrDefault(h => (int)h == TurkishQ);
        Assert.SkipWhen(turkish == 0, "The Turkish Q layout is not loaded on this machine.");
        var layouts = new WindowsKeyboardLayouts(() => [turkish]);

        Assert.True(layouts.ProducesAltGrCharacter('7', shift: false)); // {
        Assert.True(layouts.ProducesAltGrCharacter('Q', shift: false)); // @
        Assert.False(layouts.ProducesAltGrCharacter('D', shift: false));
        Assert.False(layouts.ProducesAltGrCharacter(PageUp, shift: false));
        Assert.False(layouts.ProducesAltGrCharacter(0x22, shift: false));
        Assert.Equal(installed, WindowsKeyboardLayouts.Installed());
    }

    [Fact]
    public void Defaults_leave_the_last_three_actions_unassigned()
    {
        var map = HotkeyMap.FromEntries([], NoAltGr);

        Assert.Equal("Ctrl+Alt+D", map.Get(HotkeyAction.ToggleQuickPanel).ToString());
        Assert.Equal("Ctrl+Alt+PageUp", map.Get(HotkeyAction.BrightnessUp).ToString());
        Assert.Equal("Ctrl+Alt+PageDown", map.Get(HotkeyAction.BrightnessDown).ToString());
        Assert.Null(map.Get(HotkeyAction.NextProfile));
        Assert.Null(map.Get(HotkeyAction.ApplyProfile("x")));
        Assert.Equal(3, map.Bindings.Count);
    }

    [Fact]
    public void A_default_that_types_a_character_stays_unassigned()
    {
        var map = HotkeyMap.FromEntries([], new FakeLayouts(('D', false)));

        Assert.Null(map.Get(HotkeyAction.ToggleQuickPanel));
        Assert.Equal(2, map.Bindings.Count);
    }

    [Fact]
    public void Conflicts_and_invalid_combinations_change_nothing()
    {
        var map = HotkeyMap.FromEntries([], NoAltGr);
        var used = new HotkeyGesture(CtrlAlt, 'D');

        var result = map.Assign(HotkeyAction.NextProfile, used, NoAltGr);

        Assert.Equal((HotkeyProblem.Conflict, HotkeyAction.ToggleQuickPanel), (result.Problem, result.ConflictsWith));
        Assert.Equal(HotkeyProblem.NoModifier, map.Assign(HotkeyAction.NextProfile, new(0, 'N'), NoAltGr).Problem);
        Assert.Null(map.Get(HotkeyAction.NextProfile));
        Assert.True(map.Assign(HotkeyAction.ToggleQuickPanel, used, NoAltGr).Succeeded); // its own

        map.Unassign(HotkeyAction.ToggleQuickPanel);
        Assert.True(map.Assign(HotkeyAction.NextProfile, used, NoAltGr).Succeeded);
    }

    [Fact]
    public void A_map_survives_saving_including_removed_defaults()
    {
        var map = HotkeyMap.FromEntries([], NoAltGr);
        var monitor = new MonitorId("AUS27EA", @"\\?\DISPLAY#AUS27EA#5&1:0#{e6f07b5f}");
        map.Unassign(HotkeyAction.BrightnessUp);
        map.Assign(HotkeyAction.ApplyProfile("abc"), new(CtrlAlt, 0x70), NoAltGr);
        map.Assign(HotkeyAction.SwitchInput(monitor, 0x11), new(CtrlAlt, 0x71), NoAltGr);

        var loaded = HotkeyMap.FromEntries(map.ToEntries(), NoAltGr);

        Assert.Equal(map.Bindings.ToHashSet(), loaded.Bindings.ToHashSet());
        Assert.Null(loaded.Get(HotkeyAction.BrightnessUp));
        Assert.NotNull(loaded.Get(HotkeyAction.SwitchInput(monitor, 0x11)));
    }

    [Fact]
    public void Stored_choices_win_over_defaults_and_bad_entries_are_ignored()
    {
        var map = HotkeyMap.FromEntries(
            [
                new("next-profile", "Ctrl+Alt+D"),
                new("brightness-up", "garbage"),
                new("brightness-down", "Ctrl+Alt+D"),
                new("unknown-action", "Ctrl+Alt+F1"),
                new("apply-profile:", "Ctrl+Alt+F2"),
                null,
            ],
            NoAltGr);

        Assert.Equal(HotkeyAction.NextProfile, map.FindAction(new(CtrlAlt, 'D')));
        Assert.Null(map.Get(HotkeyAction.ToggleQuickPanel));
        Assert.Equal("Ctrl+Alt+PageUp", map.Get(HotkeyAction.BrightnessUp).ToString());
        Assert.Equal("Ctrl+Alt+PageDown", map.Get(HotkeyAction.BrightnessDown).ToString());
        Assert.Equal(3, map.Bindings.Count);
    }

    [Fact]
    public void A_stored_hotkey_that_a_new_layout_types_with_is_kept_but_not_usable()
    {
        var turkish = new FakeLayouts(('Q', false));
        var map = HotkeyMap.FromEntries([new("next-profile", "Ctrl+Alt+Q")], turkish);

        Assert.NotNull(map.Get(HotkeyAction.NextProfile));
        Assert.DoesNotContain(map.Usable(turkish), b => b.Action == HotkeyAction.NextProfile);
        Assert.Contains(map.Usable(NoAltGr), b => b.Action == HotkeyAction.NextProfile);
    }

    private sealed class FakeLayouts(params (int Key, bool Shift)[] typing) : IKeyboardLayouts
    {
        public bool ProducesAltGrCharacter(int virtualKey, bool shift) => typing.Contains((virtualKey, shift));
    }
}
