using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DisplayCenter.App.Localization;

namespace DisplayCenter.App.ViewModels;

/// <summary>The in-window question asked before the monitor leaves this PC.</summary>
internal sealed class ConfirmationViewModel : ObservableObject
{
    private readonly Func<string> _title;
    private readonly Func<string> _body;

    private readonly Func<string> _action;

    public ConfirmationViewModel(
        Func<string> title, Func<string> body, Func<string> action, Action confirm, Action cancel)
    {
        _title = title;
        _body = body;
        _action = action;
        ConfirmCommand = new RelayCommand(confirm);
        CancelCommand = new RelayCommand(cancel);
    }

    public string Title => _title();

    public string Body => _body();

    /// <summary>The label of the button that goes ahead.</summary>
    public string Action => _action();

    /// <summary>The monitor the question is about, if any: the question goes when the monitor does.</summary>
    public MonitorViewModel? About { get; init; }

    public IRelayCommand ConfirmCommand { get; }

    public IRelayCommand CancelCommand { get; }

    public void Retranslate() => OnPropertyChanged(string.Empty);
}

/// <summary>A window: the monitors plus its own confirmation overlay.</summary>
internal abstract class ShellViewModel : ObservableObject
{
    private ConfirmationViewModel? _confirmation;

    protected ShellViewModel(MonitorsViewModel monitors)
    {
        Monitors = monitors;
        Localizer.Instance.LanguageChanged += (_, _) => Confirmation?.Retranslate();
        monitors.Items.CollectionChanged += (_, _) =>
        {
            if (Confirmation?.About is { } about && !monitors.Items.Contains(about))
            {
                CancelConfirmation();
            }
        };
    }

    public MonitorsViewModel Monitors { get; }

    public ConfirmationViewModel? Confirmation
    {
        get => _confirmation;
        private set
        {
            if (SetProperty(ref _confirmation, value))
            {
                OnPropertyChanged(nameof(IsConfirming));
            }
        }
    }

    public bool IsConfirming => Confirmation is not null;

    /// <summary>The user picked a value. Asks first where the write policy demands it.</summary>
    public void Choose(ChoiceFeatureViewModel feature, OptionItem item)
    {
        if (!feature.IsChange(item) || !feature.NeedsConfirmation(item.Value))
        {
            feature.SetFromUser(item);
            return;
        }

        CancelConfirmation();
        var text = Localizer.Instance;
        bool leavesThisPc = item.Value != feature.ThisPcValue;
        Confirmation = new ConfirmationViewModel(
            () => text.Format("Input.ConfirmTitle", feature.Monitor.Name, item.Label),
            () => text[leavesThisPc ? "Input.ConfirmBody" : "Input.ConfirmBodyOther"],
            () => text["Input.ConfirmAction"],
            confirm: () =>
            {
                Confirmation = null;
                feature.SetFromUser(item, confirmed: true);
            },
            cancel: () =>
            {
                Confirmation = null;
                feature.Revert();
            })
        {
            About = feature.Monitor,
        };
    }

    /// <summary>Asks before something that cannot be undone.</summary>
    public void Ask(Func<string> title, Func<string> body, Func<string> action, Action confirm)
    {
        CancelConfirmation();
        Confirmation = new ConfirmationViewModel(
            title,
            body,
            action,
            confirm: () =>
            {
                Confirmation = null;
                confirm();
            },
            cancel: () => Confirmation = null);
    }

    public void CancelConfirmation() => Confirmation?.CancelCommand.Execute(null);
}

internal sealed class FlyoutViewModel(MonitorsViewModel monitors, ProfilesViewModel profiles)
    : ShellViewModel(monitors)
{
    public ProfilesViewModel Profiles { get; } = profiles;
}

/// <summary>The small window that asks before a hotkey switches an input.</summary>
internal sealed class PromptViewModel(MonitorsViewModel monitors) : ShellViewModel(monitors);

internal sealed class MainViewModel : ShellViewModel
{
    private object? _page;
    private string? _pageKey;

    public MainViewModel(
        MonitorsViewModel monitors,
        SettingsViewModel settings,
        ProfilesViewModel profiles,
        ScheduleViewModel schedule,
        ScreenToolsViewModel tools)
        : base(monitors)
    {
        Settings = settings;
        Profiles = profiles;
        Schedule = schedule;
        Tools = tools;
        schedule.DeleteRequested += (_, item) => Ask(
            () => Localizer.Instance.Format("Profiles.DeleteTitle", item.Label),
            () => Localizer.Instance["Schedule.DeleteBody"],
            () => Localizer.Instance["Profiles.Delete"],
            () => schedule.Delete(item.Id));
        profiles.DeleteRequested += (_, item) => Ask(
            () => Localizer.Instance.Format("Profiles.DeleteTitle", item.Name),
            () => Localizer.Instance["Profiles.DeleteBody"],
            () => Localizer.Instance["Profiles.Delete"],
            () => profiles.Delete(item.Id));
        tools.Fps.AllowRequested += (_, _) => Ask(
            () => Localizer.Instance["Tools.Fps.ConfirmTitle"],
            tools.Fps.ExplainGrant,
            () => Localizer.Instance["Tools.Fps.ConfirmAction"],
            () => _ = tools.Fps.GrantAsync());
        monitors.Items.CollectionChanged += (_, _) => KeepSelection();
        KeepSelection();
    }

    public SettingsViewModel Settings { get; }

    public ProfilesViewModel Profiles { get; }

    public ScheduleViewModel Schedule { get; }

    public ScreenToolsViewModel Tools { get; }

    /// <summary>
    /// A <see cref="MonitorViewModel"/>, <see cref="Profiles"/>, <see cref="Schedule"/>, <see cref="Tools"/> or
    /// <see cref="Settings"/>.
    /// </summary>
    public object? Page
    {
        get => _page;
        set
        {
            // The navigation list reports null while its items are rebuilt.
            if (value is null)
            {
                return;
            }

            CancelConfirmation();
            _pageKey = (value as MonitorViewModel)?.Managed.Key;
            if (ReferenceEquals(value, Settings))
            {
                Settings.RefreshStartup();
            }

            if (ReferenceEquals(value, Tools))
            {
                _ = Tools.Fps.RefreshAccessAsync();
            }

            if (SetProperty(ref _page, value))
            {
                OnPropertyChanged(nameof(SelectedMonitor));
                OnPropertyChanged(nameof(IsSettings));
                OnPropertyChanged(nameof(IsProfiles));
                OnPropertyChanged(nameof(IsSchedule));
                OnPropertyChanged(nameof(IsTools));
                OnPropertyChanged(nameof(IsMonitorPage));
            }
        }
    }

    public MonitorViewModel? SelectedMonitor
    {
        get => Page as MonitorViewModel;
        set => Page = value;
    }

    public bool IsSettings => Page is SettingsViewModel;

    public bool IsProfiles => Page is ProfilesViewModel;

    public bool IsSchedule => Page is ScheduleViewModel;

    public bool IsTools => Page is ScreenToolsViewModel;

    public bool IsMonitorPage => !IsSettings && !IsProfiles && !IsSchedule && !IsTools;

    public void ShowSettings() => Page = Settings;

    public void ShowProfiles() => Page = Profiles;

    public void ShowSchedule() => Page = Schedule;

    public void ShowTools() => Page = Tools;

    private void KeepSelection()
    {
        // A rescan rebuilds the list in steps; wait until it has items again.
        if (!IsMonitorPage)
        {
            return;
        }

        var next = Monitors.Items.FirstOrDefault(m => m.Managed.Key == _pageKey) ?? Monitors.Items.FirstOrDefault();
        if (next is not null)
        {
            _page = next;
            _pageKey ??= next.Managed.Key;
        }
        else if (Monitors.Items.Count == 0)
        {
            _page = null;
        }

        OnPropertyChanged(nameof(Page));
        OnPropertyChanged(nameof(SelectedMonitor));
    }
}
