using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DisplayCenter.App.Localization;
using DisplayCenter.App.Services;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Profiles;
using DisplayCenter.Core.Scheduling;
using DisplayCenter.Core.Sessions;
using Ids = DisplayCenter.Core.Features.FeatureCatalog.Ids;

namespace DisplayCenter.App.ViewModels;

/// <summary>One entry in the list.</summary>
internal sealed class ScheduleItemViewModel : ObservableObject
{
    private readonly ScheduleViewModel _owner;

    public ScheduleItemViewModel(ScheduleViewModel owner, string id)
    {
        _owner = owner;
        Id = id;
        EditCommand = new RelayCommand(() => owner.Edit(Id));
        DeleteCommand = new RelayCommand(() => owner.RequestDelete(this));
        TryCommand = new RelayCommand(() => owner.TryNow(Id));
    }

    public string Id { get; }

    public IRelayCommand EditCommand { get; }

    public IRelayCommand DeleteCommand { get; }

    public IRelayCommand TryCommand { get; }

    public string TimeText { get; private set; } = "";

    public string Name { get; private set; } = "";

    public string Summary { get; private set; } = "";

    /// <summary>Days and monitors.</summary>
    public string Details { get; private set; } = "";

    public bool IsOn { get; private set; }

    /// <summary>Why the entry does nothing, or null.</summary>
    public string? Attention { get; private set; }

    public bool NeedsAttention => Attention is not null;

    public string Label => Name.Length > 0 ? $"{TimeText} {Name}" : TimeText;

    public string ToggleName => ViewModelContext.Text.Format("Schedule.OnNamed", Label);

    public string TryName => ViewModelContext.Text.Format("Schedule.TryNamed", Label);

    public string EditName => ViewModelContext.Text.Format("Profiles.EditNamed", Label);

    public string DeleteName => ViewModelContext.Text.Format("Profiles.DeleteNamed", Label);

    public void Set(string time, string name, string summary, string details, bool on, string? attention)
    {
        (TimeText, Name, Summary, Details, IsOn, Attention) = (time, name, summary, details, on, attention);
        OnPropertyChanged(string.Empty);
    }

    public void SetOnFromUser(bool on) => _owner.SetEntryEnabled(Id, on);
}

/// <summary>The "Schedule" page. Only "Try now" and switching something on write to a monitor.</summary>
internal sealed class ScheduleViewModel : ObservableObject
{
    private readonly ScheduleService _schedule;
    private readonly ProfileService _profiles;
    private readonly MonitorsViewModel _monitors;
    private ScheduleEditorViewModel? _editor;
    private ScheduleRun? _lastRun;
    private bool _saveFailed;

    public ScheduleViewModel(ScheduleService schedule, ProfileService profiles, MonitorsViewModel monitors)
    {
        _schedule = schedule;
        _profiles = profiles;
        _monitors = monitors;
        NewCommand = new RelayCommand(() => Open(null));
        ExampleCommand = new RelayCommand(CreateExample);
        ResumeCommand = new RelayCommand(() => schedule.SetPaused(false));
        schedule.Changed += (_, _) => Sync();
        schedule.Starting += (_, _) => monitors.ResetSteps();
        schedule.Ran += OnRan;
        profiles.Changed += (_, _) => Sync();
        Localizer.Instance.LanguageChanged += (_, _) =>
        {
            Sync();
            Editor?.Retranslate();
        };
        Sync();
    }

    private static Localizer Text => ViewModelContext.Text;

    /// <summary>The user asked to delete an entry; the window asks whether they mean it.</summary>
    public event EventHandler<ScheduleItemViewModel>? DeleteRequested;

    /// <summary>What to tell on screen about a run that changed or missed something.</summary>
    public event EventHandler<HudViewModel>? Announced;

    public ObservableCollection<ScheduleItemViewModel> Items { get; } = [];

    public IRelayCommand NewCommand { get; }

    public IRelayCommand ExampleCommand { get; }

    public IRelayCommand ResumeCommand { get; }

    public bool IsOn => _schedule.Data.Enabled;

    public ScheduleEditorViewModel? Editor
    {
        get => _editor;
        private set
        {
            if (SetProperty(ref _editor, value))
            {
                NotifyShown();
            }
        }
    }

    public bool IsEditing => Editor is not null;

    public bool IsEmpty => !IsEditing && Items.Count == 0;

    public bool IsListShown => !IsEditing && Items.Count > 0;

    public bool IsPaused => IsOn && _schedule.IsPaused;

    /// <summary>What happens next.</summary>
    public string Status
    {
        get
        {
            if (!IsOn)
            {
                return Text["Schedule.Off"];
            }

            string next = NextText() ?? Text["Schedule.NothingNext"];
            return IsPaused ? Text.Format("Schedule.Paused", next) : next;
        }
    }

    /// <summary>"Next: 21:00 Night", with the day if it is not today; null if nothing is coming.</summary>
    public string? NextText()
    {
        if (_schedule.Next is not { } next)
        {
            return null;
        }

        string when = TimeText(next.Entry.Time);
        var today = TimeZoneInfo.ConvertTime(_schedule.Now, _schedule.Zone).Date;
        if (next.Local.Date != today)
        {
            when = $"{Text.Culture.DateTimeFormat.GetAbbreviatedDayName(next.Local.DayOfWeek)} {when}";
        }

        return Text.Format("Schedule.Next", next.Entry.Name.Length > 0 ? $"{when} {next.Entry.Name}" : when);
    }

    /// <summary>What did not stick the last time an entry ran; empty after a success.</summary>
    public IReadOnlyList<string> ResultLines
    {
        get
        {
            if (_saveFailed)
            {
                return [Text["Schedule.SaveFailed"]];
            }

            if (_lastRun is not { Report: { } report } run)
            {
                return [];
            }

            var lines = ProfilesViewModel.Describe(report);
            if (run.Manual && report.Monitors.Count == 0)
            {
                lines.Add(Text["Schedule.NothingToChange"]);
            }

            return lines;
        }
    }

    public bool HasResult => ResultLines.Count > 0;

    /// <summary>The user's own clock format.</summary>
    public static string TimeText(TimeOnly time) => time.ToString("t", CultureInfo.CurrentCulture);

    public void SetEnabledFromUser(bool on)
    {
        _saveFailed = !_schedule.SetEnabled(on);
        Sync();
    }

    public void SetEntryEnabled(string id, bool on)
    {
        _saveFailed = !_schedule.SetEntryEnabled(id, on);
        Sync();
    }

    public void Edit(string id)
    {
        if (_schedule.Data.Entries.FirstOrDefault(e => e.Id == id) is { } entry)
        {
            Open(entry);
        }
    }

    public void CloseEditor() => Editor = null;

    /// <summary>Stores what the editor holds; the reason if that was not possible.</summary>
    public ScheduleError Save(ScheduleEntry entry)
    {
        var error = _schedule.Save(entry);
        if (error == ScheduleError.None)
        {
            _saveFailed = false;
            _lastRun = null;
            Editor = null;
            Sync();
        }

        return error;
    }

    public void RequestDelete(ScheduleItemViewModel item) => DeleteRequested?.Invoke(this, item);

    public void Delete(string id)
    {
        _lastRun = null;
        _saveFailed = !_schedule.Delete(id);
        Sync();
    }

    public void TryNow(string id)
    {
        _lastRun = null;
        NotifyResult();
        _schedule.TryNow(id);
    }

    /// <summary>A day and a night entry, taken from the brightness now; the schedule stays off.</summary>
    private void CreateExample()
    {
        int day = _monitors.Items
            .Select(m => m.Brightness?.Percent)
            .FirstOrDefault(p => p is not null) ?? 70;
        int night = Math.Min(day, Math.Max(10, (int)Math.Round(day * 0.4)));
        int? filter = BlueLightMaximum() is { } maximum ? Math.Max(1, (int)maximum / 2) : null;
        _saveFailed = !_schedule.CreateExample(
        [
            new ScheduleEntry
            {
                Id = Profile.NewId(),
                Name = Text["Schedule.Day"],
                Time = new TimeOnly(8, 0),
                Brightness = day,
                BlueLight = filter is null ? null : 0,
            },
            new ScheduleEntry
            {
                Id = Profile.NewId(),
                Name = Text["Schedule.Night"],
                Time = new TimeOnly(21, 0),
                Brightness = night,
                BlueLight = filter,
            },
        ]);
        Sync();
    }

    /// <summary>The highest filter level a connected monitor offers; null if none offers the filter.</summary>
    private uint? BlueLightMaximum() => _monitors.Items
        .Select(m => m.Managed.Session)
        .Select(s => s.GetFeature(Ids.BlueLight) is { Maximum: > 0 } f && (f.IsVerified || s.AllowsUnverified)
            ? f.Coerce(uint.MaxValue)
            : (uint?)null)
        .Max();

    private void Open(ScheduleEntry? entry)
    {
        var monitors = _monitors.Items.Select(m => new ScheduledMonitor(m.Managed.Id, m.Name)).ToList();
        Editor = new ScheduleEditorViewModel(
            this, entry, monitors, _profiles.Profiles, (int?)BlueLightMaximum(), ExampleTime(entry));
    }

    /// <summary>A free time for a new entry.</summary>
    private TimeOnly ExampleTime(ScheduleEntry? entry)
    {
        if (entry is not null)
        {
            return entry.Time;
        }

        var time = new TimeOnly(21, 0);
        while (_schedule.Data.Entries.Any(e => e.Time == time))
        {
            time = time.AddHours(1);
        }

        return time;
    }

    private void OnRan(object? sender, ScheduleRun run)
    {
        _lastRun = run;
        NotifyResult();

        // As after a profile: the linked brightness takes its level and offsets from what is there now.
        _monitors.Rebase();

        var settings = run.Report?.Monitors.SelectMany(m => m.Settings).ToList() ?? [];
        bool missed = run.Report is { Succeeded: false };
        bool wrote = settings.Any(s => s.Result is SettingResult.Applied or SettingResult.DryRun);
        if (!wrote && !missed && !run.Manual)
        {
            return;
        }

        var entry = run.Entry;
        string title = entry.Name.Length > 0 ? entry.Name : TimeText(entry.Time);
        bool filtered = settings.Any(s => s.FeatureId == Ids.BlueLight);
        string detail = missed ? Text["Hud.ProfileIncomplete"]
            : Describe(entry with { BlueLight = filtered ? entry.BlueLight : null });
        Announced?.Invoke(this, new HudViewModel(title, [], detail));
    }

    /// <summary>"Brightness 20, blue light 2" or the profile's name.</summary>
    private string Describe(ScheduleEntry entry)
    {
        if (entry.ProfileId is { } id)
        {
            return _profiles.Find(id) is { } profile
                ? Text.Format("Schedule.ApplyProfile", profile.Name)
                : Text["Schedule.ProfileGone"];
        }

        var parts = new List<string>();
        if (entry.Brightness is { } brightness)
        {
            parts.Add(Text.Format("Schedule.Brightness", brightness));
        }

        if (entry.BlueLight is { } level)
        {
            parts.Add(level == 0 ? Text["Schedule.BlueLightOff"] : Text.Format("Schedule.BlueLight", level));
        }

        string joined = string.Join(", ", parts);
        return joined.Length == 0 ? "" : char.ToUpper(joined[0], Text.Culture) + joined[1..];
    }

    private static string Details(ScheduleEntry entry)
    {
        var format = Text.Culture.DateTimeFormat;
        string days = entry.Days == Weekdays.All
            ? Text["Schedule.EveryDay"]
            : string.Join(", ", Enumerable.Range(0, 7)
                .Select(i => (DayOfWeek)(((int)format.FirstDayOfWeek + i) % 7))
                .Where(entry.RunsOn)
                .Select(format.GetAbbreviatedDayName));
        string monitors = entry.Monitors.Count == 0
            ? Text["Flyout.AllMonitors"]
            : string.Join(", ", entry.Monitors.Select(m => m.Name));
        return $"{days} · {monitors}";
    }

    private void Sync()
    {
        var entries = _schedule.Data.Entries;
        var items = entries
            .Select(e => Items.FirstOrDefault(i => i.Id == e.Id) ?? new ScheduleItemViewModel(this, e.Id))
            .ToList();
        if (!items.SequenceEqual(Items))
        {
            Items.Clear();
            foreach (var item in items)
            {
                Items.Add(item);
            }
        }

        for (int i = 0; i < items.Count; i++)
        {
            var entry = entries[i];
            bool gone = entry.ProfileId is { } id && _profiles.Find(id) is null;
            items[i].Set(
                TimeText(entry.Time),
                entry.Name,
                Describe(entry),
                Details(entry),
                entry.Enabled,
                gone ? Text["Schedule.Attention"] : null);
        }

        NotifyShown();
        OnPropertyChanged(nameof(IsOn));
        OnPropertyChanged(nameof(IsPaused));
        OnPropertyChanged(nameof(Status));
        NotifyResult();
    }

    private void NotifyShown()
    {
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(IsListShown));
    }

    private void NotifyResult()
    {
        OnPropertyChanged(nameof(ResultLines));
        OnPropertyChanged(nameof(HasResult));
    }
}
