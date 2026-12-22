using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using DisplayCenter.App.Localization;
using DisplayCenter.App.Services;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Hotkeys;

namespace DisplayCenter.App.ViewModels;

/// <summary>One action and its hotkey, as shown beside a recorder.</summary>
internal sealed class ShortcutRowViewModel : ObservableObject
{
    private readonly HotkeyService _hotkeys;
    private readonly Func<HotkeyAction, string> _name;
    private (HotkeyProblem Problem, HotkeyGesture Gesture, HotkeyAction? Owner)? _rejection;

    public ShortcutRowViewModel(HotkeyService hotkeys, HotkeyAction action, Func<HotkeyAction, string> name)
    {
        _hotkeys = hotkeys;
        Action = action;
        _name = name;
    }

    private static Localizer Text => ViewModelContext.Text;

    public HotkeyAction Action { get; }

    public string Label => _name(Action);

    public string AccessibleName => Text.Format("Shortcuts.For", Label);

    /// <summary>The assigned combination, empty if none.</summary>
    public string GestureText => _hotkeys.Get(Action)?.ToString() ?? "";

    /// <summary>Why the last combination was refused, or why the assigned one does not work.</summary>
    public string? Message => _rejection is { } r
        ? r.Problem switch
        {
            HotkeyProblem.NoModifier => Text["Shortcuts.NoModifier"],
            HotkeyProblem.ShiftOnly => Text["Shortcuts.ShiftOnly"],
            HotkeyProblem.Reserved => Text.Format("Shortcuts.Reserved", r.Gesture),
            HotkeyProblem.TypesCharacter => Text.Format("Shortcuts.TypesCharacter", r.Gesture),
            HotkeyProblem.Conflict => Text.Format("Shortcuts.Conflict", r.Gesture, _name(r.Owner!)),
            _ => Text["Shortcuts.InvalidKey"],
        }
        : _hotkeys.StatusOf(Action) switch
        {
            HotkeyStatus.Taken => Text["Shortcuts.Taken"],
            HotkeyStatus.Blocked => Text.Format("Shortcuts.Blocked", GestureText),
            _ => null,
        };

    public bool HasMessage => Message is not null;

    public void Record(HotkeyGesture gesture)
    {
        var result = _hotkeys.Assign(Action, gesture);
        _rejection = result.Succeeded ? null : (result.Problem, gesture, result.ConflictsWith);
        Refresh();
    }

    public void Clear()
    {
        _rejection = null;
        _hotkeys.Unassign(Action);
        Refresh();
    }

    /// <summary>The recorder got or lost the keyboard: registered hotkeys must not swallow what is pressed.</summary>
    public void SetRecording(bool recording)
    {
        if (recording)
        {
            _rejection = null;
            _hotkeys.Suspend();
        }
        else
        {
            _hotkeys.Resume();
        }

        Refresh();
    }

    public void Refresh() => OnPropertyChanged(string.Empty);
}

/// <summary>Every action that can have a hotkey.</summary>
internal sealed class ShortcutsViewModel : ObservableObject
{
    private readonly HotkeyService _hotkeys;
    private readonly ProfileService _profiles;
    private readonly MonitorsViewModel _monitors;
    private readonly Dictionary<HotkeyAction, ShortcutRowViewModel> _rows = [];

    public ShortcutsViewModel(HotkeyService hotkeys, ProfileService profiles, MonitorsViewModel monitors)
    {
        _hotkeys = hotkeys;
        _profiles = profiles;
        _monitors = monitors;
        hotkeys.Changed += (_, _) =>
        {
            foreach (var row in _rows.Values)
            {
                row.Refresh();
            }
        };
        profiles.Changed += (_, _) => Sync();
        monitors.Items.CollectionChanged += (_, _) => Sync();
        monitors.InputsChanged += (_, _) => Sync();
        Localizer.Instance.LanguageChanged += (_, _) =>
        {
            foreach (var row in _rows.Values)
            {
                row.Refresh();
            }
        };
        Sync();
    }

    public ObservableCollection<ShortcutRowViewModel> Rows { get; } = [];

    /// <summary>The row of an action; the same object wherever it is shown.</summary>
    public ShortcutRowViewModel RowFor(HotkeyAction action)
    {
        if (!_rows.TryGetValue(action, out var row))
        {
            _rows[action] = row = new ShortcutRowViewModel(_hotkeys, action, NameOf);
        }

        return row;
    }

    public string NameOf(HotkeyAction action)
    {
        var text = Localizer.Instance;
        switch (action.Kind)
        {
            case HotkeyActionKind.ToggleQuickPanel:
                return text["Shortcuts.TogglePanel"];
            case HotkeyActionKind.BrightnessUp:
                return text["Shortcuts.BrightnessUp"];
            case HotkeyActionKind.BrightnessDown:
                return text["Shortcuts.BrightnessDown"];
            case HotkeyActionKind.NextProfile:
                return text["Shortcuts.NextProfile"];
            case HotkeyActionKind.ToggleCrosshair:
                return text["Shortcuts.ToggleCrosshair"];
            case HotkeyActionKind.StartPauseTimer:
                return text["Shortcuts.StartPauseTimer"];
            case HotkeyActionKind.ResetTimer:
                return text["Shortcuts.ResetTimer"];
            case HotkeyActionKind.ToggleTimer:
                return text["Shortcuts.ToggleTimer"];
            case HotkeyActionKind.ToggleFpsCounter:
                return text["Shortcuts.ToggleFpsCounter"];
            case HotkeyActionKind.ApplyProfile:
                return text.Format("Shortcuts.Apply", _profiles.Find(action.ProfileId!)?.Name ?? "?");
            default:
                var monitor = _monitors.Items.FirstOrDefault(m => m.Managed.Id == action.Monitor);
                string input = monitor?.Input?.Options.FirstOrDefault(o => o.Value == action.Input)?.Label
                    ?? InputName(action.Input);
                return text.Format("Shortcuts.Input", monitor?.Name ?? action.Monitor!.Model, input);
        }
    }

    private static string InputName(uint value) =>
        FeatureCatalog.Get(FeatureCatalog.Ids.Input).KnownOptions.FirstOrDefault(o => o.Value == value) is { } option
            ? Localizer.Instance.OptionName(option)
            : Localizer.Instance.Unknown(value);

    private void Sync()
    {
        List<HotkeyAction> actions =
        [
            HotkeyAction.ToggleQuickPanel,
            HotkeyAction.BrightnessUp,
            HotkeyAction.BrightnessDown,
            HotkeyAction.NextProfile,
            HotkeyAction.ToggleCrosshair,
            HotkeyAction.StartPauseTimer,
            HotkeyAction.ResetTimer,
            HotkeyAction.ToggleTimer,
            HotkeyAction.ToggleFpsCounter,
            .. _profiles.Profiles.Select(p => HotkeyAction.ApplyProfile(p.Id)),
            .. _monitors.Items.Where(m => m.HasInput).SelectMany(m =>
                m.Input!.Options.Select(o => HotkeyAction.SwitchInput(m.Managed.Id, o.Value))),
        ];

        // Hotkeys for a monitor that is not connected stay visible, so that they can be removed.
        actions.AddRange(_hotkeys.Bindings.Select(b => b.Action)
            .Where(a => a.Kind == HotkeyActionKind.SwitchInput && !actions.Contains(a)));

        var rows = actions.Select(RowFor).ToList();
        if (!rows.SequenceEqual(Rows))
        {
            Rows.Clear();
            foreach (var row in rows)
            {
                Rows.Add(row);
            }
        }

        foreach (var row in rows)
        {
            row.Refresh();
        }
    }
}
