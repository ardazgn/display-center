using System.Collections.ObjectModel;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DisplayCenter.App.Localization;
using DisplayCenter.App.Services;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Profiles;
using DisplayCenter.Core.Sessions;
using Ids = DisplayCenter.Core.Features.FeatureCatalog.Ids;

namespace DisplayCenter.App.ViewModels;

/// <summary>One setting of a profile being edited. Changing it changes the draft only, never a monitor.</summary>
internal sealed class ProfileSettingViewModel : ObservableObject
{
    private readonly ProfileMonitorViewModel _monitor;
    private readonly FeatureValue? _feature;
    private bool _included;
    private uint _value;

    public ProfileSettingViewModel(
        ProfileMonitorViewModel monitor, string featureId, FeatureValue? feature, uint value, bool included)
    {
        _monitor = monitor;
        _feature = feature;
        FeatureId = featureId;
        _value = value;
        _included = included;
        if (feature is { Definition.Kind: not FeatureKind.Range })
        {
            var values = feature.Options.Select(o => (uint)o.Value).ToList();
            if (!values.Contains(value))
            {
                values.Add(value);
            }

            foreach (uint option in values)
            {
                Options.Add(new OptionItem(option));
            }
        }

        Ticks = new DoubleCollection(feature?.AllowedValues.Select(v => (double)v) ?? []);
        Ticks.Freeze();
        Label();
    }

    private static Localizer Text => ViewModelContext.Text;

    public string FeatureId { get; }

    public string Name => Text["Feature." + FeatureId];

    public string AccessibleName => $"{_monitor.Name}, {Name}";

    public bool IsIncluded => _included;

    public uint Value => _value;

    /// <summary>Without the monitor there is no telling what values are possible, so the value is only shown.</summary>
    public bool IsSlider => _feature is { Definition.Kind: FeatureKind.Range, Maximum: > 0 };

    public bool IsPicker => Options.Count > 0;

    public bool IsReadOnly => !IsSlider && !IsPicker;

    public double SliderValue => _value;

    public double Maximum => _feature?.Maximum ?? 100;

    public double Minimum => _feature?.AllowedValues is { Count: > 0 } allowed ? allowed[0] : 0;

    public DoubleCollection Ticks { get; }

    public string ValueText => RangeFeatureViewModel.ValueLabel(_monitor.Id.Model, FeatureId, _value);

    public double ValueWidth => ModelFacts.HasValueNames(_monitor.Id.Model, FeatureId) ? 64 : 40;

    public ObservableCollection<OptionItem> Options { get; } = [];

    public OptionItem? Selected => Options.FirstOrDefault(o => o.Value == _value);

    public void SetIncludedFromUser(bool included)
    {
        _included = included;
        OnPropertyChanged(nameof(IsIncluded));
        _monitor.OnIncludedChanged(this);
    }

    public void SetValueFromUser(double value)
    {
        _value = _feature?.Coerce((uint)Math.Clamp(Math.Round(value), 0, Maximum)) ?? _value;
        OnPropertyChanged(nameof(SliderValue));
        OnPropertyChanged(nameof(ValueText));
    }

    public void PickFromUser(OptionItem item)
    {
        _value = item.Value;
        OnPropertyChanged(nameof(Selected));
        _monitor.Refresh();
    }

    public void Label()
    {
        foreach (var item in Options)
        {
            var known = _feature?.Options.FirstOrDefault(o => o.Value == item.Value);
            item.Label = known is null ? Text.Unknown(item.Value) : Text.OptionName(known);
        }

        OnPropertyChanged(string.Empty);
    }
}

/// <summary>One monitor of a profile being edited.</summary>
internal sealed class ProfileMonitorViewModel : ObservableObject
{
    /// <summary>User presets of the color temperature; RGB gains only take effect in one of them.</summary>
    private static readonly uint[] UserPresets = [0x0B, 0x0C, 0x0D];

    private static readonly string[] Gains = [Ids.RedGain, Ids.GreenGain, Ids.BlueGain];

    private bool _included = true;

    public ProfileMonitorViewModel(Core.Sessions.MonitorId id, string name, bool isConnected)
    {
        Id = id;
        Name = name;
        IsConnected = isConnected;
    }

    private static Localizer Text => ViewModelContext.Text;

    public Core.Sessions.MonitorId Id { get; }

    public string Name { get; }

    public bool IsConnected { get; }

    public string StateText => IsConnected ? "" : Text["Profiles.NotConnected"];

    public bool IsIncluded => _included;

    public ObservableCollection<ProfileSettingViewModel> Settings { get; } = [];

    /// <summary>Why the color temperature goes with the RGB gains.</summary>
    public string? Hint
    {
        get
        {
            if (!Settings.Any(s => Gains.Contains(s.FeatureId) && s.IsIncluded))
            {
                return null;
            }

            var preset = Settings.FirstOrDefault(s => s.FeatureId == Ids.ColorPreset);
            return preset is { IsIncluded: true } && UserPresets.Contains(preset.Value)
                ? Text["Profiles.GainsHint"]
                : Text["Profiles.GainsWarning"];
        }
    }

    public bool HasHint => Hint is not null;

    public void SetIncludedFromUser(bool included)
    {
        _included = included;
        OnPropertyChanged(nameof(IsIncluded));
    }

    public void OnIncludedChanged(ProfileSettingViewModel setting)
    {
        // A gain without its preset may do nothing: take the preset along, set to a user one.
        if (setting.IsIncluded && Gains.Contains(setting.FeatureId)
            && Settings.FirstOrDefault(s => s.FeatureId == Ids.ColorPreset) is { } preset)
        {
            if (preset.Options.FirstOrDefault(o => UserPresets.Contains(o.Value)) is { } user
                && !UserPresets.Contains(preset.Value))
            {
                preset.PickFromUser(user);
            }

            if (!preset.IsIncluded)
            {
                preset.SetIncludedFromUser(true);
            }
        }

        Refresh();
    }

    public void Refresh()
    {
        OnPropertyChanged(nameof(Hint));
        OnPropertyChanged(nameof(HasHint));
    }

    public void Retranslate()
    {
        foreach (var setting in Settings)
        {
            setting.Label();
        }

        OnPropertyChanged(string.Empty);
    }
}

/// <summary>A new or existing profile being edited.</summary>
internal sealed class ProfileEditorViewModel : ObservableObject
{
    /// <summary>What a new profile holds unless the user says otherwise.</summary>
    private static readonly string[] IncludedByDefault =
        [Ids.Brightness, Ids.Contrast, Ids.ColorPreset, Ids.GameVisual];

    private readonly ProfilesViewModel _owner;
    private readonly Profile _original;
    private string? _errorKey;
    private string _name;

    private ProfileEditorViewModel(ProfilesViewModel owner, Profile original, bool isNew)
    {
        _owner = owner;
        _original = original;
        IsNew = isNew;
        _name = original.Name;
        SaveCommand = new RelayCommand(Save);
        CancelCommand = new RelayCommand(owner.CloseEditor);
    }

    public bool IsNew { get; }

    public string Title => ViewModelContext.Text[IsNew ? "Profiles.NewTitle" : "Profiles.EditTitle"];

    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value);
    }

    public ObservableCollection<ProfileMonitorViewModel> Monitors { get; } = [];

    public string? Error => _errorKey is null ? null : ViewModelContext.Text[_errorKey];

    public bool HasError => _errorKey is not null;

    public IRelayCommand SaveCommand { get; }

    public IRelayCommand CancelCommand { get; }

    /// <summary>Reads the current settings (nothing is written) and lays the stored profile over them.</summary>
    public static async Task<ProfileEditorViewModel> CreateAsync(
        ViewModelContext context,
        ProfilesViewModel owner,
        MonitorsViewModel monitors,
        Profile? profile,
        string defaultName)
    {
        var ready = monitors.Items.Where(m => m.IsReady).ToList();
        var targets = ready.Select(m => new ProfileTarget(m.Managed.Session, m.Name)).ToList();
        string[] ids = [.. FeatureCatalog.All.Select(f => f.Id).Where(Profile.CanContain)];
        var now = await ProfileCapture.CaptureAsync(defaultName, targets, ids);

        var editor = new ProfileEditorViewModel(owner, profile ?? now, profile is null);
        var absent = profile?.Assign([.. targets.Select(t => t.Session.Id)]).Absent ?? [];
        var stored = profile?.Monitors.Except(absent).ToList() ?? [];

        foreach (var target in targets)
        {
            var id = target.Session.Id;
            var current = now.Monitors.FirstOrDefault(m => m.Id == id)?.Settings
                ?? new Dictionary<string, uint>();
            var own = stored.FirstOrDefault(m => m.Id == id)
                ?? stored.FirstOrDefault(m => m.Id.Model == id.Model && targets.All(t => t.Session.Id != m.Id));
            if (current.Count == 0 && own is null)
            {
                continue;
            }

            var monitor = new ProfileMonitorViewModel(id, target.Name, isConnected: true);
            foreach (string feature in ids.Where(f => current.ContainsKey(f) || own?.Settings.ContainsKey(f) == true))
            {
                uint value = own is not null && own.Settings.TryGetValue(feature, out uint saved)
                    ? saved
                    : current[feature];
                bool included = profile is null
                    ? IncludedByDefault.Contains(feature)
                    : own?.Settings.ContainsKey(feature) == true;
                monitor.Settings.Add(new ProfileSettingViewModel(
                    monitor, feature, target.Session.GetFeature(feature), value, included));
            }

            // A monitor the profile did not cover can be added, but is not taken along by itself.
            if (profile is not null && own is null)
            {
                monitor.SetIncludedFromUser(false);
            }

            editor.Monitors.Add(monitor);
        }

        // Stored monitors that are not connected (or not answering) are shown by name and kept.
        foreach (var gone in profile?.Monitors.Where(m => editor.Monitors.All(e => e.Id != m.Id)
            && (absent.Contains(m) || monitors.Items.Any(i => i.Managed.Id == m.Id && !i.IsReady))) ?? [])
        {
            var monitor = new ProfileMonitorViewModel(gone.Id, gone.Name, isConnected: false);
            foreach (var (feature, value) in gone.Settings)
            {
                monitor.Settings.Add(new ProfileSettingViewModel(monitor, feature, null, value, included: true));
            }

            editor.Monitors.Add(monitor);
        }

        return editor;
    }

    public void Retranslate()
    {
        foreach (var monitor in Monitors)
        {
            monitor.Retranslate();
        }

        OnPropertyChanged(string.Empty);
    }

    private void Save()
    {
        string name = Name.Trim();
        var monitors = Monitors
            .Where(m => m.IsIncluded)
            .Select(m => new MonitorProfile(
                m.Id, m.Name, m.Settings.Where(s => s.IsIncluded).ToDictionary(s => s.FeatureId, s => s.Value)))
            .Where(m => m.Settings.Count > 0)
            .ToList();
        _errorKey = name.Length == 0 ? "Profiles.NameMissing"
            : _owner.IsNameTaken(name, _original.Id) ? "Profiles.NameTaken"
            : monitors.Count == 0 && _original.AllMonitors.Count == 0 ? "Profiles.NothingChosen"
            : null;
        if (_errorKey is null && !_owner.Save(_original with { Name = name, Monitors = monitors }, IsNew))
        {
            _errorKey = "Profiles.SaveFailed";
        }

        OnPropertyChanged(nameof(Error));
        OnPropertyChanged(nameof(HasError));
    }
}
