using DisplayCenter.App.Services;

namespace DisplayCenter.App.ViewModels;

/// <summary>All view models, wired to each other. The application, the snapshots and the tests use this.</summary>
internal sealed class AppModel
{
    public AppModel(
        ViewModelContext context,
        ProfileService profiles,
        HotkeyService hotkeys,
        StartupService startup,
        ScheduleService schedule,
        OverlayServices? overlay = null)
    {
        Monitors = new MonitorsViewModel(context);
        Shortcuts = new ShortcutsViewModel(hotkeys, profiles, Monitors);
        Profiles = new ProfilesViewModel(context, profiles, Monitors, hotkeys, Shortcuts);
        Settings = new SettingsViewModel(context, startup, profiles, Shortcuts);
        Tools = new ScreenToolsViewModel(context, Shortcuts, overlay ?? OverlayServices.None);
        Schedule = new ScheduleViewModel(schedule, profiles, Monitors);
        Flyout = new FlyoutViewModel(Monitors, Profiles);
        Main = new MainViewModel(Monitors, Settings, Profiles, Schedule, Tools);
        Prompt = new PromptViewModel(Monitors);
    }

    public MonitorsViewModel Monitors { get; }

    public ShortcutsViewModel Shortcuts { get; }

    public ProfilesViewModel Profiles { get; }

    public SettingsViewModel Settings { get; }

    public ScreenToolsViewModel Tools { get; }

    public ScheduleViewModel Schedule { get; }

    public FlyoutViewModel Flyout { get; }

    public MainViewModel Main { get; }

    public PromptViewModel Prompt { get; }
}
