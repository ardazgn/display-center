namespace DisplayCenter.Core.Hotkeys;

/// <summary>One stored assignment. A null gesture records that the user removed the hotkey.</summary>
public sealed record HotkeyEntry(string Action, string? Gesture);

public sealed record HotkeyBinding(HotkeyAction Action, HotkeyGesture Gesture);

/// <summary>Result of an assignment.</summary>
/// <param name="ConflictsWith">The action already using the combination, for a conflict.</param>
public sealed record HotkeyAssignResult(HotkeyProblem Problem, HotkeyAction? ConflictsWith = null)
{
    public bool Succeeded => Problem == HotkeyProblem.None;
}

/// <summary>Which combination does what. No combination is used twice. Not thread safe.</summary>
public sealed class HotkeyMap
{
    private const HotkeyModifiers CtrlAlt = HotkeyModifiers.Control | HotkeyModifiers.Alt;

    private static readonly HotkeyBinding[] Defaults =
    [
        new(HotkeyAction.ToggleQuickPanel, new(CtrlAlt, 'D')),
        new(HotkeyAction.BrightnessUp, new(CtrlAlt, 0x21)),   // PageUp
        new(HotkeyAction.BrightnessDown, new(CtrlAlt, 0x22)), // PageDown
    ];

    // A null gesture is an explicit "none", which must survive saving so that no default comes back.
    private readonly Dictionary<HotkeyAction, HotkeyGesture?> _assignments = [];

    /// <summary>The assigned hotkeys.</summary>
    public IReadOnlyList<HotkeyBinding> Bindings =>
        [.. _assignments.Where(a => a.Value is not null).Select(a => new HotkeyBinding(a.Key, a.Value!.Value))];

    /// <summary>The defaults, minus any that would take a character away on these keyboard layouts.</summary>
    public static HotkeyMap CreateDefault(IKeyboardLayouts layouts) => FromEntries([], layouts);

    /// <summary>
    /// Defaults overridden by what was stored. Stored hotkeys are kept even if they do not pass the rules on
    /// the present layouts (see <see cref="Usable"/>), so that they are not lost by saving. Entries that
    /// cannot be read, and repeats of a combination, are ignored.
    /// </summary>
    public static HotkeyMap FromEntries(IEnumerable<HotkeyEntry?> entries, IKeyboardLayouts layouts)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(layouts);
        var map = new HotkeyMap();
        foreach (var entry in entries)
        {
            if (entry is null || !HotkeyAction.TryParse(entry.Action, out var action))
            {
                continue;
            }

            if (entry.Gesture is null)
            {
                map._assignments[action] = null;
            }
            else if (HotkeyGesture.TryParse(entry.Gesture, out var gesture))
            {
                // An unreadable or repeated gesture leaves the action to its default.
                if (map.FindAction(gesture) is null)
                {
                    map._assignments[action] = gesture;
                }
            }
        }

        foreach (var (action, gesture) in Defaults)
        {
            if (!map._assignments.ContainsKey(action)
                && map.FindAction(gesture) is null
                && HotkeyRules.Validate(gesture, layouts) == HotkeyProblem.None)
            {
                map._assignments[action] = gesture;
            }
        }

        return map;
    }

    public IReadOnlyList<HotkeyEntry> ToEntries() =>
        [.. _assignments.Select(a => new HotkeyEntry(a.Key.ToString(), a.Value?.ToString()))];

    public HotkeyGesture? Get(HotkeyAction action) => _assignments.GetValueOrDefault(action);

    public HotkeyAction? FindAction(HotkeyGesture gesture) =>
        _assignments.FirstOrDefault(a => a.Value == gesture).Key;

    /// <summary>Assigns a hotkey if it passes the rules and is free; otherwise changes nothing.</summary>
    public HotkeyAssignResult Assign(HotkeyAction action, HotkeyGesture gesture, IKeyboardLayouts layouts)
    {
        ArgumentNullException.ThrowIfNull(action);
        var problem = HotkeyRules.Validate(gesture, layouts);
        if (problem != HotkeyProblem.None)
        {
            return new(problem);
        }

        if (FindAction(gesture) is { } owner && owner != action)
        {
            return new(HotkeyProblem.Conflict, owner);
        }

        _assignments[action] = gesture;
        return new(HotkeyProblem.None);
    }

    public void Unassign(HotkeyAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        _assignments[action] = null;
    }

    /// <summary>The hotkeys that are safe to register with the present keyboard layouts.</summary>
    public IReadOnlyList<HotkeyBinding> Usable(IKeyboardLayouts layouts) =>
        [.. Bindings.Where(b => HotkeyRules.Validate(b.Gesture, layouts) == HotkeyProblem.None)];
}
