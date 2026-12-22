using DisplayCenter.Core.Hotkeys;

namespace DisplayCenter.App.Services;

/// <summary>Registers system-wide hotkeys; RegisterHotKey, or a fake in tests.</summary>
internal interface IHotkeyRegistrar
{
    /// <summary>A registered combination was pressed.</summary>
    event Action<int>? Pressed;

    /// <returns>False if Windows refuses, normally because another program has the combination.</returns>
    bool Register(int id, HotkeyGesture gesture, bool repeats);

    void Unregister(int id);
}

internal enum HotkeyStatus
{
    /// <summary>No combination is assigned.</summary>
    None,
    Active,

    /// <summary>Another program has the combination.</summary>
    Taken,

    /// <summary>Not registered: a keyboard layout now types a character with it.</summary>
    Blocked,
}

/// <summary>The user's hotkeys: keeps them, registers them and says when one is pressed. UI thread.</summary>
internal sealed class HotkeyService : IDisposable
{
    private readonly IHotkeyRegistrar _registrar;
    private readonly IKeyboardLayouts _layouts;
    private readonly SettingsService _settings;
    private readonly Log _log;
    private readonly Dictionary<int, HotkeyAction> _registered = [];
    private readonly Dictionary<HotkeyAction, HotkeyStatus> _status = [];
    private HotkeyMap _map;
    private bool _started;
    private bool _suspended;

    public HotkeyService(IHotkeyRegistrar registrar, IKeyboardLayouts layouts, SettingsService settings, Log log)
    {
        _registrar = registrar;
        _layouts = layouts;
        _settings = settings;
        _log = log;
        _map = HotkeyMap.FromEntries(settings.Current.Hotkeys, layouts);
        _registrar.Pressed += OnPressed;
    }

    /// <summary>Assignments or their status changed.</summary>
    public event EventHandler? Changed;

    public event EventHandler<HotkeyAction>? Triggered;

    public IReadOnlyList<HotkeyBinding> Bindings => _map.Bindings;

    public HotkeyGesture? Get(HotkeyAction action) => _map.Get(action);

    public HotkeyStatus StatusOf(HotkeyAction action) =>
        _map.Get(action) is null ? HotkeyStatus.None : _status.GetValueOrDefault(action, HotkeyStatus.Active);

    public void Start()
    {
        _started = true;
        Register();
    }

    public HotkeyAssignResult Assign(HotkeyAction action, HotkeyGesture gesture)
    {
        var result = _map.Assign(action, gesture, _layouts);
        if (result.Succeeded)
        {
            Save();
            Register();
        }

        return result;
    }

    public void Unassign(HotkeyAction action)
    {
        _map.Unassign(action);
        Save();
        Register();
    }

    /// <summary>Drops every trace of an action, for a deleted profile.</summary>
    public void Forget(HotkeyAction action)
    {
        if (_map.ToEntries().All(e => e.Action != action.ToString()))
        {
            return;
        }

        _map = HotkeyMap.FromEntries(_map.ToEntries().Where(e => e.Action != action.ToString()), _layouts);
        Save();
        Register();
    }

    /// <summary>While a shortcut is being recorded the keys must reach the recorder.</summary>
    public void Suspend()
    {
        if (!_suspended)
        {
            _suspended = true;
            UnregisterAll();
        }
    }

    public void Resume()
    {
        if (_suspended)
        {
            _suspended = false;
            Register();
        }
    }

    /// <summary>Call when the installed keyboard layouts changed.</summary>
    public void Revalidate() => Register();

    public void Dispose()
    {
        _registrar.Pressed -= OnPressed;
        UnregisterAll();
    }

    private static bool Repeats(HotkeyAction action) =>
        action.Kind is HotkeyActionKind.BrightnessUp or HotkeyActionKind.BrightnessDown;

    private void Register()
    {
        if (!_started)
        {
            return;
        }

        UnregisterAll();
        _status.Clear();
        var usable = _map.Usable(_layouts);
        foreach (var blocked in _map.Bindings.Except(usable))
        {
            _status[blocked.Action] = HotkeyStatus.Blocked;
        }

        int id = 1;
        foreach (var binding in usable)
        {
            if (_registrar.Register(id, binding.Gesture, Repeats(binding.Action)))
            {
                _registered[id++] = binding.Action;
            }
            else
            {
                _status[binding.Action] = HotkeyStatus.Taken;
                _log.Warning($"Hotkey {binding.Gesture} is taken by another program.");
            }
        }

        // While suspended this only finds out which combinations are free.
        if (_suspended)
        {
            UnregisterAll();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void UnregisterAll()
    {
        foreach (int id in _registered.Keys)
        {
            _registrar.Unregister(id);
        }

        _registered.Clear();
    }

    private void Save() => _settings.Update(s => s with { Hotkeys = _map.ToEntries() });

    private void OnPressed(int id)
    {
        if (!_suspended && _registered.TryGetValue(id, out var action))
        {
            Triggered?.Invoke(this, action);
        }
    }
}
