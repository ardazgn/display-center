using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DisplayCenter.App.Localization;
using DisplayCenter.App.Services;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Hotkeys;
using DisplayCenter.Core.Profiles;

namespace DisplayCenter.App.ViewModels;

/// <summary>One profile in the list, the quick panel and the tray menu.</summary>
internal sealed class ProfileItemViewModel : ObservableObject
{
    private readonly ProfilesViewModel _owner;

    public ProfileItemViewModel(ProfilesViewModel owner, string id, ShortcutRowViewModel shortcut)
    {
        _owner = owner;
        Id = id;
        Shortcut = shortcut;
        ApplyCommand = new RelayCommand(() => _ = owner.ApplyAsync(id));
        EditCommand = new AsyncRelayCommand(() => owner.EditAsync(id));
        DeleteCommand = new RelayCommand(() => owner.RequestDelete(this));
        MoveUpCommand = new RelayCommand(() => owner.Move(id, -1), () => CanMoveUp);
        MoveDownCommand = new RelayCommand(() => owner.Move(id, 1), () => CanMoveDown);
    }

    public string Id { get; }

    public ShortcutRowViewModel Shortcut { get; }

    public string Name { get; private set; } = "";

    /// <summary>Which monitors and settings it holds, one monitor per line.</summary>
    public string Summary { get; private set; } = "";

    /// <summary>The selected profile; only one is at a time.</summary>
    public bool IsActive { get; private set; }

    /// <summary>Selected, but the monitors are no longer set as it says.</summary>
    public bool IsChanged { get; private set; }

    public bool IsApplying { get; private set; }

    public bool CanMoveUp { get; private set; }

    public bool CanMoveDown { get; private set; }

    /// <summary>The line beside the name; empty most of the time.</summary>
    public string StateText => IsApplying ? ViewModelContext.Text["Profiles.Applying"]
        : IsActive ? ViewModelContext.Text[IsChanged ? "Profiles.ActiveChanged" : "Profiles.Active"]
        : "";

    public string AccessibleName => StateText.Length == 0 ? Name : $"{Name}, {StateText}";

    public string ApplyName => ViewModelContext.Text.Format("Profiles.ApplyNamed", Name);

    /// <summary>What clicking the profile in the quick panel does.</summary>
    public string ApplyHint => ViewModelContext.Text.Format("Profiles.ApplyHint", Name);

    public string EditName => ViewModelContext.Text.Format("Profiles.EditNamed", Name);

    public string DeleteName => ViewModelContext.Text.Format("Profiles.DeleteNamed", Name);

    public string UpName => ViewModelContext.Text.Format("Profiles.MoveUpNamed", Name);

    public string DownName => ViewModelContext.Text.Format("Profiles.MoveDownNamed", Name);

    public IRelayCommand ApplyCommand { get; }

    public IAsyncRelayCommand EditCommand { get; }

    public IRelayCommand DeleteCommand { get; }

    public IRelayCommand MoveUpCommand { get; }

    public IRelayCommand MoveDownCommand { get; }

    public void Set(string name, string summary, bool canUp, bool canDown)
    {
        Name = name;
        Summary = summary;
        CanMoveUp = canUp;
        CanMoveDown = canDown;
        MoveUpCommand.NotifyCanExecuteChanged();
        MoveDownCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(string.Empty);
    }

    public void SetState(bool active, bool changed, bool applying)
    {
        if (active != IsActive || changed != IsChanged || applying != IsApplying)
        {
            IsActive = active;
            IsChanged = changed;
            IsApplying = applying;
            OnPropertyChanged(string.Empty);
        }
    }
}

/// <summary>The profiles page, and the profile list shown elsewhere.</summary>
internal sealed class ProfilesViewModel : ObservableObject
{
    private readonly ViewModelContext _context;
    private readonly ProfileService _profiles;
    private readonly MonitorsViewModel _monitors;
    private readonly HotkeyService _hotkeys;
    private readonly ShortcutsViewModel _shortcuts;
    private ProfileEditorViewModel? _editor;
    private ProfileReport? _report;
    private bool _saveFailed;
    private bool _opening;

    public ProfilesViewModel(
        ViewModelContext context,
        ProfileService profiles,
        MonitorsViewModel monitors,
        HotkeyService hotkeys,
        ShortcutsViewModel shortcuts)
    {
        _context = context;
        _profiles = profiles;
        _monitors = monitors;
        _hotkeys = hotkeys;
        _shortcuts = shortcuts;
        NewCommand = new AsyncRelayCommand(NewAsync);

        profiles.Changed += (_, _) => Sync();
        profiles.ApplyingChanged += (_, _) =>
        {
            monitors.ResetSteps();
            if (profiles.ApplyingId is not null)
            {
                Report(null);
            }

            RefreshState();
        };
        profiles.Applied += (_, report) =>
        {
            // The shared brightness level and offsets follow what the profile set.
            if (report.Monitors.Any(m => m.Settings.Any(s => s.FeatureId == FeatureCatalog.Ids.Brightness
                && s.Result == SettingResult.Applied)))
            {
                monitors.Rebase();
            }

            Report(report);
            RefreshState();
        };
        profiles.SelectedChanged += (_, _) => RefreshState();
        context.Monitors.MonitorsChanged += (_, _) => Sync();
        context.Monitors.ValueChanged += (_, _) => RefreshState();
        Localizer.Instance.LanguageChanged += (_, _) =>
        {
            Sync();
            Editor?.Retranslate();
            OnPropertyChanged(string.Empty);
        };
        Sync();
    }

    /// <summary>The user asked to delete a profile; the window asks whether they mean it.</summary>
    public event EventHandler<ProfileItemViewModel>? DeleteRequested;

    public ObservableCollection<ProfileItemViewModel> Items { get; } = [];

    public IAsyncRelayCommand NewCommand { get; }

    public bool HasItems => Items.Count > 0;

    /// <summary>The line above the profiles in the quick panel.</summary>
    public string Heading
    {
        get
        {
            var text = ViewModelContext.Text;
            if (Items.FirstOrDefault(i => i.IsApplying) is { } applying)
            {
                return text.Format("Profiles.HeadingApplying", applying.Name);
            }

            return Items.FirstOrDefault(i => i.IsActive) is { } selected
                ? text.Format("Profiles.HeadingSelected", selected.Name)
                : text["Profiles.HeadingNone"];
        }
    }

    /// <summary>The tooltip of the heading; it says so when settings differ from the selected profile.</summary>
    public string HeadingTip => Items.Any(i => i.IsChanged) && !Items.Any(i => i.IsApplying)
        ? $"{Heading}\n{ViewModelContext.Text["Profiles.ChangedHint"]}"
        : Heading;

    /// <summary>Set while a profile is being made or changed; the page shows it instead of the list.</summary>
    public ProfileEditorViewModel? Editor
    {
        get => _editor;
        private set
        {
            if (SetProperty(ref _editor, value))
            {
                OnPropertyChanged(nameof(IsEditing));
                OnPropertyChanged(nameof(IsEmpty));
                OnPropertyChanged(nameof(IsListShown));
            }
        }
    }

    public bool IsEditing => Editor is not null;

    public bool IsEmpty => !IsEditing && !HasItems;

    public bool IsListShown => !IsEditing && HasItems;

    /// <summary>Settings are being read for the editor.</summary>
    public bool IsOpening
    {
        get => _opening;
        private set => SetProperty(ref _opening, value);
    }

    /// <summary>What did not stick the last time a profile was applied; empty after a success.</summary>
    public IReadOnlyList<string> ResultLines => _report is null ? [] : Describe(_report);

    public bool HasResult => ResultLines.Count > 0;

    /// <summary>A problem with the profile file.</summary>
    public string? Notice => _saveFailed ? ViewModelContext.Text["Profiles.SaveFailed"]
        : _profiles.LoadStatus switch
        {
            ProfileLoadStatus.Recovered => ViewModelContext.Text["Profiles.Recovered"],
            ProfileLoadStatus.Unreadable => ViewModelContext.Text["Profiles.Unreadable"],
            _ => null,
        };

    public bool HasNotice => Notice is not null;

    public Task<ProfileReport?> ApplyAsync(string id) => _profiles.ApplyAsync(id);

    public Task NewAsync() => OpenAsync(null);

    public Task EditAsync(string id) => _profiles.Find(id) is { } profile ? OpenAsync(profile) : Task.CompletedTask;

    public void CloseEditor() => Editor = null;

    public void RequestDelete(ProfileItemViewModel item) => DeleteRequested?.Invoke(this, item);

    public void Delete(string id)
    {
        _saveFailed = false;
        if (_profiles.Delete(id))
        {
            _hotkeys.Forget(HotkeyAction.ApplyProfile(id));
            if (_context.Settings.Current.StartupProfile == id)
            {
                _context.Settings.Update(s => s with { StartupProfile = null });
            }
        }
        else
        {
            _saveFailed = true;
        }

        Report(null);
        NotifyNotice();
    }

    public void Move(string id, int by)
    {
        int index = _profiles.Profiles.ToList().FindIndex(p => p.Id == id);
        if (index >= 0)
        {
            _saveFailed = !_profiles.Move(id, index + by);
            NotifyNotice();
        }
    }

    /// <summary>Stores what the editor holds. False leaves the editor open with the reason.</summary>
    public bool Save(Profile profile, bool isNew)
    {
        bool saved = isNew ? _profiles.Add(profile) is not null : _profiles.Update(profile);
        if (saved)
        {
            _saveFailed = false;
            Editor = null;
            Report(null);
            NotifyNotice();
        }

        return saved;
    }

    public bool IsNameTaken(string name, string id) => _profiles.Profiles.Any(
        p => p.Id != id && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

    private async Task OpenAsync(Profile? profile)
    {
        if (IsOpening)
        {
            return;
        }

        IsOpening = true;
        try
        {
            Editor = await ProfileEditorViewModel.CreateAsync(
                _context, this, _monitors, profile, DefaultName());
        }
        catch (Exception e)
        {
            _context.Log.Error("Opening the profile editor failed", e);
        }
        finally
        {
            IsOpening = false;
        }
    }

    private string DefaultName()
    {
        for (int number = Items.Count + 1; ; number++)
        {
            string name = ViewModelContext.Text.Format("Profiles.DefaultName", number);
            if (!IsNameTaken(name, ""))
            {
                return name;
            }
        }
    }

    private void Sync()
    {
        var profiles = _profiles.Profiles;
        var items = profiles
            .Select(p => Items.FirstOrDefault(i => i.Id == p.Id)
                ?? new ProfileItemViewModel(this, p.Id, _shortcuts.RowFor(HotkeyAction.ApplyProfile(p.Id))))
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
            items[i].Set(profiles[i].Name, Summarize(profiles[i]), i > 0, i < items.Count - 1);
        }

        RefreshState();
        OnPropertyChanged(nameof(HasItems));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(IsListShown));
        NotifyNotice();
    }

    private void RefreshState()
    {
        if (Items.Count == 0)
        {
            return;
        }

        string? selected = _profiles.Selected?.Id;
        bool changed = _profiles.IsSelectedChanged;
        foreach (var item in Items)
        {
            bool active = item.Id == selected;
            item.SetState(active, active && changed, item.Id == _profiles.ApplyingId);
        }

        OnPropertyChanged(nameof(Heading));
        OnPropertyChanged(nameof(HeadingTip));
    }

    private void Report(ProfileReport? report)
    {
        _report = report;
        OnPropertyChanged(nameof(ResultLines));
        OnPropertyChanged(nameof(HasResult));
    }

    private void NotifyNotice()
    {
        OnPropertyChanged(nameof(Notice));
        OnPropertyChanged(nameof(HasNotice));
    }

    private string Summarize(Profile profile)
    {
        var text = Localizer.Instance;
        string Names(IEnumerable<string> ids) => string.Join(", ", ids
            .OrderBy(FeatureOrder)
            .Select(id => FeatureName(id)));
        var lines = profile.Monitors.Select(m =>
        {
            bool connected = _context.Monitors.Monitors.Any(c => c.Id == m.Id);
            string name = connected || _context.Monitors.IsScanningFirstTime
                ? m.Name
                : text.Format("Profiles.NotConnectedName", m.Name);
            return $"{name}: {Names(m.Settings.Keys)}";
        }).ToList();
        if (profile.AllMonitors.Count > 0)
        {
            lines.Add($"{text["Flyout.AllMonitors"]}: {Names(profile.AllMonitors.Keys)}");
        }

        return string.Join('\n', lines);
    }

    private static int FeatureOrder(string id)
    {
        int index = FeatureCatalog.All.ToList().FindIndex(f => f.Id == id);
        return index < 0 ? int.MaxValue : index;
    }

    private static string FeatureName(string id) => Localizer.Instance["Feature." + id];

    internal static List<string> Describe(ProfileReport report)
    {
        var text = Localizer.Instance;
        var lines = new List<string>();
        foreach (var monitor in report.Monitors)
        {
            foreach (var setting in monitor.Settings)
            {
                string? key = setting.Result switch
                {
                    SettingResult.Failed => "Profiles.Failed",
                    SettingResult.Locked => "Profiles.Locked",
                    SettingResult.NotSupported => "Profiles.NotSupported",
                    SettingResult.Unverified => "Profiles.Unverified",
                    SettingResult.Skipped => "Profiles.Skipped",
                    _ => null,
                };
                if (key is not null)
                {
                    lines.Add(text.Format(key, FeatureName(setting.FeatureId), monitor.Name));
                }
            }
        }

        // Nothing at all to do is worth a word too: the user pressed Apply and nothing changed.
        if (report.Monitors.Count > 0
            && report.Monitors.All(m => m.Settings.All(s => s.Result == SettingResult.MonitorAbsent)))
        {
            lines.Add(text["Profiles.NoneConnected"]);
        }

        return lines;
    }
}
