using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DisplayCenter.App.Services;
using DisplayCenter.Core.Profiles;
using DisplayCenter.Core.Scheduling;

namespace DisplayCenter.App.ViewModels;

/// <summary>A tick box of the editor: a day or a monitor.</summary>
internal sealed class CheckItem(string label, bool isOn) : ObservableObject
{
    private string _label = label;
    private bool _isOn = isOn;

    public string Label
    {
        get => _label;
        set => SetProperty(ref _label, value);
    }

    public bool IsOn
    {
        get => _isOn;
        set => SetProperty(ref _isOn, value);
    }

    /// <summary>The day or monitor it stands for.</summary>
    public object? Value { get; init; }
}

/// <summary>A new or existing entry being edited. Nothing here touches a monitor.</summary>
internal sealed class ScheduleEditorViewModel : ObservableObject
{
    private const uint Values = 0;
    private const uint ApplyProfile = 1;

    /// <summary>What a monitor without the filter would show on the slider.</summary>
    private const int DefaultBlueLightMaximum = 4;

    private readonly ScheduleViewModel _owner;
    private readonly ScheduleEntry? _original;
    private readonly IReadOnlyList<Profile> _profiles;
    private readonly bool _filterAvailable;
    private ScheduleError _error;
    private bool _badTime;
    private OptionItem _action;
    private OptionItem? _profile;

    public ScheduleEditorViewModel(
        ScheduleViewModel owner,
        ScheduleEntry? entry,
        IReadOnlyList<ScheduledMonitor> connected,
        IReadOnlyList<Profile> profiles,
        int? blueLightMaximum,
        TimeOnly time)
    {
        _owner = owner;
        _original = entry;
        _profiles = profiles;
        _filterAvailable = blueLightMaximum is not null;
        Name = entry?.Name ?? "";
        Time = ScheduleViewModel.TimeText(time);

        var days = entry?.Days ?? Weekdays.All;
        var first = ViewModelContext.Text.Culture.DateTimeFormat.FirstDayOfWeek;
        for (int i = 0; i < 7; i++)
        {
            var day = (DayOfWeek)(((int)first + i) % 7);
            Days.Add(new CheckItem("", (days & (Weekdays)(1 << (int)day)) != 0) { Value = day });
        }

        Actions = [new OptionItem(Values), new OptionItem(ApplyProfile)];
        _action = Actions[entry?.ProfileId is null ? 0 : 1];
        for (int i = 0; i < profiles.Count; i++)
        {
            Profiles.Add(new OptionItem((uint)i) { Label = profiles[i].Name });
        }

        _profile = Profiles.FirstOrDefault(p => profiles[(int)p.Value].Id == entry?.ProfileId);

        UseBrightness = entry is null || entry.Brightness is not null;
        Brightness = entry?.Brightness ?? 40;
        UseBlueLight = entry?.BlueLight is not null;
        BlueLightMaximum = Math.Max(blueLightMaximum ?? DefaultBlueLightMaximum, entry?.BlueLight ?? 0);
        BlueLight = entry?.BlueLight ?? (BlueLightMaximum + 1) / 2;

        var chosen = entry?.Monitors ?? [];
        AllMonitors = chosen.Count == 0;
        foreach (var monitor in connected.Concat(chosen.Where(c => connected.All(m => m.Id != c.Id))))
        {
            Monitors.Add(new CheckItem(monitor.Name, chosen.Count == 0 || chosen.Any(c => c.Id == monitor.Id))
            {
                Value = monitor,
            });
        }

        SaveCommand = new RelayCommand(Save);
        CancelCommand = new RelayCommand(owner.CloseEditor);
        Retranslate();
    }

    public string Title => ViewModelContext.Text[_original is null ? "Schedule.NewTitle" : "Schedule.EditTitle"];

    public string Name { get; set; }

    /// <summary>As typed.</summary>
    public string Time { get; set; }

    public ObservableCollection<CheckItem> Days { get; } = [];

    public IReadOnlyList<OptionItem> Actions { get; }

    public OptionItem Action => _action;

    public bool IsProfileAction => _action.Value == ApplyProfile;

    public bool IsValueAction => !IsProfileAction;

    public ObservableCollection<OptionItem> Profiles { get; } = [];

    public OptionItem? Profile => _profile;

    public bool HasNoProfiles => IsProfileAction && Profiles.Count == 0;

    public bool UseBrightness { get; private set; }

    public int Brightness { get; private set; }

    public bool UseBlueLight { get; private set; }

    public int BlueLight { get; private set; }

    public int BlueLightMaximum { get; }

    public string BlueLightText => BlueLight == 0
        ? ViewModelContext.Text["Hud.Off"]
        : BlueLight.ToString(CultureInfo.CurrentCulture);

    public string BlueLightHelp => ViewModelContext.Text[
        _filterAvailable ? "Schedule.BlueLightHelp" : "Schedule.BlueLightNone"];

    public bool AllMonitors { get; private set; }

    public bool IsChoosingMonitors => !AllMonitors;

    public ObservableCollection<CheckItem> Monitors { get; } = [];

    public string? Error => _badTime ? ViewModelContext.Text["Schedule.BadTime"]
        : _error == ScheduleError.None ? null
        : ViewModelContext.Text["Schedule.Error." + _error];

    public bool HasError => Error is not null;

    public IRelayCommand SaveCommand { get; }

    public IRelayCommand CancelCommand { get; }

    public void PickAction(OptionItem item)
    {
        _action = item;
        _profile ??= Profiles.FirstOrDefault();
        OnPropertyChanged(string.Empty);
    }

    public void PickProfile(OptionItem item)
    {
        _profile = item;
        OnPropertyChanged(nameof(Profile));
    }

    public void SetUseBrightness(bool on)
    {
        UseBrightness = on;
        OnPropertyChanged(nameof(UseBrightness));
    }

    public void SetBrightness(double value)
    {
        Brightness = (int)Math.Clamp(Math.Round(value), 0, ScheduleEntry.MaximumBrightness);
        OnPropertyChanged(nameof(Brightness));
    }

    public void SetUseBlueLight(bool on)
    {
        UseBlueLight = on;
        OnPropertyChanged(nameof(UseBlueLight));
    }

    public void SetBlueLight(double value)
    {
        BlueLight = (int)Math.Clamp(Math.Round(value), 0, BlueLightMaximum);
        OnPropertyChanged(nameof(BlueLight));
        OnPropertyChanged(nameof(BlueLightText));
    }

    public void SetAllMonitors(bool on)
    {
        AllMonitors = on;
        OnPropertyChanged(nameof(AllMonitors));
        OnPropertyChanged(nameof(IsChoosingMonitors));
    }

    public void Retranslate()
    {
        var text = ViewModelContext.Text;
        foreach (var day in Days)
        {
            day.Label = text.Culture.DateTimeFormat.GetAbbreviatedDayName((DayOfWeek)day.Value!);
        }

        Actions[0].Label = text["Schedule.ActionValues"];
        Actions[1].Label = text["Schedule.ActionProfile"];
        OnPropertyChanged(string.Empty);
    }

    /// <summary>The user's clock format, or plain hours and minutes.</summary>
    internal static bool TryParseTime(string text, out TimeOnly time)
    {
        text = text.Trim();
        return TimeOnly.TryParse(text, CultureInfo.CurrentCulture, out time)
            || TimeOnly.TryParseExact(text, ["H:mm", "H.mm", "HHmm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
    }

    private void Save()
    {
        _badTime = !TryParseTime(Time, out var time);
        _error = ScheduleError.None;
        if (!_badTime)
        {
            var days = Days.Where(d => d.IsOn)
                .Aggregate(Weekdays.None, (all, d) => all | (Weekdays)(1 << (int)(DayOfWeek)d.Value!));
            var monitors = AllMonitors
                ? []
                : Monitors.Where(m => m.IsOn).Select(m => (ScheduledMonitor)m.Value!).ToList();
            string? profile = IsProfileAction && _profile is not null ? _profiles[(int)_profile.Value].Id : null;
            bool noMonitor = !AllMonitors && monitors.Count == 0;
            _error = noMonitor
                ? ScheduleError.NoMonitor
                : _owner.Save(new ScheduleEntry
                {
                    Id = _original?.Id ?? Core.Profiles.Profile.NewId(),
                    Name = Name,
                    Enabled = _original?.Enabled ?? true,
                    Time = time,
                    Days = days,
                    Brightness = IsValueAction && UseBrightness ? Brightness : null,
                    BlueLight = IsValueAction && UseBlueLight ? BlueLight : null,
                    ProfileId = profile,
                    Monitors = monitors,
                });
        }

        OnPropertyChanged(nameof(Error));
        OnPropertyChanged(nameof(HasError));
    }
}
