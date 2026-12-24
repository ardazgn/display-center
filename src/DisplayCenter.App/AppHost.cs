using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using DisplayCenter.App.Interop;
using DisplayCenter.App.Localization;
using DisplayCenter.App.Services;
using DisplayCenter.App.ViewModels;
using DisplayCenter.App.Views;
using DisplayCenter.Core.Capabilities;
using DisplayCenter.Core.Hotkeys;
using DisplayCenter.Core.Profiles;
using DisplayCenter.Core.Scheduling;
using DisplayCenter.Core.Settings;
using Microsoft.Win32;

namespace DisplayCenter.App;

/// <summary>The composition root: builds the services, the tray icon and the windows.</summary>
internal sealed class AppHost : IDisposable
{
    private static readonly TimeSpan RefreshThrottle = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan LayoutCheck = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ScreenSettle = TimeSpan.FromSeconds(2);

    private readonly Application _application;
    private readonly Log _log;
    private readonly SettingsService _settings;
    private readonly MonitorService _monitors;
    private readonly ThemeManager _theme;
    private readonly ProfileService _profiles;
    private readonly StartupService _startup;
    private readonly ScheduleService _schedule;
    private readonly StartupProfileService _startupProfile;
    private readonly AppModel _model;
    private readonly AppPaths _paths;
    private readonly FlyoutToggle _toggle = new(() => Environment.TickCount64);
    private SystemMessageWindow? _messages;
    private HotkeyService? _hotkeys;
    private RescanScheduler? _rescans;
    private DispatcherTimer? _layoutTimer;
    private TrayIcon? _tray;
    private FlyoutWindow? _flyout;
    private MainWindow? _main;
    private HudWindow? _hud;
    private PromptWindow? _prompt;
    private OverlayPresenter? _overlays;
    private readonly DispatcherTickScheduler _screenSettle = new();
    private long? _lastRefresh;

    public AppHost(Application application, AppPaths paths, IMonitorSource source, bool demo, Log log)
    {
        _application = application;
        _paths = paths;
        _log = log;
        _theme = new ThemeManager(application);
        _settings = new SettingsService(new SettingsStore(paths.Settings), log);
        _theme.Apply(_settings.Current.Theme);
        UiResources.Load(application);
        Localizer.Instance.Apply(_settings.Current.Language);

        var ui = new WpfDispatcher(application.Dispatcher);
        _monitors = new MonitorService(
            source,
            ui,
            new CapabilitiesCache(paths.Capabilities),
            () => MonitorService.SessionOptions(_settings.Current.ShowExperimental, log),
            log);
        var context = new ViewModelContext(
            _monitors, _settings, ui, new ProcessProbe(), new WpfClipboard(), log);
        _profiles = new ProfileService(new ProfileStore(paths.Profiles), _monitors, ui, log);

        // Demo mode must leave the real "Start with Windows" entry alone.
        _startup = new StartupService(demo ? null : new WindowsRunRegistry(), Environment.ProcessPath, log);
        _messages = new SystemMessageWindow();
        _hotkeys = new HotkeyService(_messages, new WindowsKeyboardLayouts(), _settings, log);
        _schedule = new ScheduleService(
            new ScheduleStore(paths.Schedule), _monitors, _profiles, ui,
            new DispatcherTickScheduler(), TimeProvider.System, log);
        _startupProfile = new StartupProfileService(_settings, _monitors, _profiles, _schedule, ui, log);
        _model = new AppModel(
            context, _profiles, _hotkeys, _startup, _schedule,
            OverlayServices.Windows(FrameServices.Windows(ui, log, demo)));
        _settings.Changed += OnSettingsChanged;
    }

    public void Start(bool showWindow)
    {
        _application.DispatcherUnhandledException += OnUnhandled;
        _tray = new TrayIcon(
            _theme,
            TrayProfiles,
            () => (_model.Tools.Crosshair.IsOn, _model.Tools.Timer.IsVisible, _model.Tools.Fps.IsOn),
            TraySchedule);
        _tray.PauseRequested += (_, paused) => _schedule.SetPaused(paused);
        _tray.FpsRequested += (_, _) => _model.Tools.Fps.Toggle();
        _tray.CrosshairRequested += (_, _) => _model.Tools.Crosshair.Toggle();
        _tray.TimerRequested += (_, _) => _model.Tools.Timer.ToggleVisible();
        _tray.Pressed += (_, _) => _toggle.Pressed(_flyout?.IsVisible == true);
        _tray.Clicked += (_, _) => OnTrayClicked();
        _tray.OpenRequested += (_, _) => ShowMain();
        _tray.RescanRequested += (_, _) => _model.Monitors.RescanCommand.Execute(null);
        _tray.ExitRequested += (_, _) => _application.Shutdown();
        _tray.ProfileRequested += (_, id) => _ = _model.Profiles.ApplyAsync(id);

        _startup.Repair();
        StartOverlays();
        StartHotkeys();
        StartRescans();
        _profiles.Applied += OnProfileApplied;

        _model.Monitors.CheckForConflicts();
        _schedule.Start();
        _startupProfile.Start();
        _ = _monitors.RescanAsync();
        _lastRefresh = Environment.TickCount64;
        if (showWindow)
        {
            ShowMain();
        }
    }

    public void Dispose()
    {
        _layoutTimer?.Stop();
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _overlays?.Dispose();
        _model.Tools.Dispose();
        _rescans?.Dispose();
        _startupProfile.Dispose();
        _schedule.Dispose();
        _hotkeys?.Dispose();
        _messages?.Dispose();
        _tray?.Dispose();
        _settings.Dispose();
        _monitors.Dispose();
        _theme.Dispose();
        _log.Info("Exited.");
    }

    /// <summary>A second start of the program asks this one to show itself.</summary>
    public void OnSecondStart(InstanceRequest request) => _application.Dispatcher.BeginInvoke(() =>
    {
        if (request == InstanceRequest.ShowWindow)
        {
            ShowMain();
        }
        else
        {
            ShowFlyoutPanel();
        }
    });

    /// <summary>Opens the panel without a tray click (demo mode aid).</summary>
    public void ShowFlyout() => _application.Dispatcher.BeginInvoke(ShowFlyoutPanel);

    /// <summary>The screen tools. Their windows exist only while they are on.</summary>
    private void StartOverlays()
    {
        _overlays = new OverlayPresenter(
            _model.Tools,
            () => new OverlayWindow(RefreshScreens),
            PanelImage.Draw,
            new DispatcherTickScheduler());
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        _messages!.RescanNeeded += reason =>
        {
            RefreshScreens();
            if (reason == RescanReason.Resume)
            {
                _model.Tools.Fps.Resume();
            }
        };
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) =>
        _application.Dispatcher.BeginInvoke(RefreshScreens);

    /// <summary>At once, and again when Windows has finished rearranging.</summary>
    private void RefreshScreens()
    {
        _model.Tools.RefreshScreens();
        _screenSettle.Schedule(ScreenSettle, _model.Tools.RefreshScreens);
    }

    private void StartHotkeys()
    {
        var hud = new LazyHud(() => _hud ??= new HudWindow());
        _model.Schedule.Announced += (_, content) =>
        {
            if (_settings.Current.ShowHud)
            {
                hud.Show(content);
            }
        };
        var router = new HotkeyRouter(
            _model.Monitors, _model.Profiles, _profiles, _settings, _model.Prompt, hud, ToggleFlyout, _model.Tools);
        _model.Prompt.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ShellViewModel.IsConfirming) && _model.Prompt.IsConfirming)
            {
                if (_prompt is null)
                {
                    _prompt = new PromptWindow(_model.Prompt, _theme);
                    _prompt.Closed += (_, _) => _prompt = null;
                }

                _prompt.Ask();
            }
        };
        _hotkeys!.Triggered += (_, action) => _ = router.RunAsync(action);
        _hotkeys.Start();

        // Nothing announces an added keyboard layout to a window without the focus, so look now and then.
        string layouts = WindowsKeyboardLayouts.Signature();
        _layoutTimer = new DispatcherTimer { Interval = LayoutCheck };
        _layoutTimer.Tick += (_, _) =>
        {
            string now = WindowsKeyboardLayouts.Signature();
            if (now != layouts)
            {
                layouts = now;
                _hotkeys.Revalidate();
            }
        };
        _layoutTimer.Start();
    }

    private void StartRescans()
    {
        _rescans = new RescanScheduler(
            keepTrying => _application.Dispatcher.InvokeAsync(
                () => _monitors.RescanAsync(keepTrying: keepTrying)).Task.Unwrap(),
            _log);
        _messages!.RescanNeeded += reason =>
        {
            // Monitors answer late after sleep: the schedule waits until they have been read again.
            if (reason is RescanReason.Resume or RescanReason.Unlock)
            {
                _schedule.Hold();
            }

            _rescans.Notify(reason);
        };
        _messages.Suspending += _schedule.Hold;
        _messages.TimeChanged += _schedule.Check;
        _rescans.Settled += () => _application.Dispatcher.BeginInvoke(_schedule.Release);
    }

    private (string Next, bool Paused)? TraySchedule()
    {
        if (!_model.Schedule.IsOn || !_schedule.Data.Entries.Any(e => e.Enabled))
        {
            return null;
        }

        return (_model.Schedule.NextText() ?? Localizer.Instance["Schedule.NothingNext"], _model.Schedule.IsPaused);
    }

    private List<TrayProfile> TrayProfiles()
    {
        var active = _profiles.FindAllActive().Select(p => p.Id).ToHashSet();
        return [.. _profiles.Profiles.Select(p => new TrayProfile(p.Id, p.Name, active.Contains(p.Id)))];
    }

    /// <summary>With no window and no on-screen confirmation in sight, a failure is told from the tray.</summary>
    private void OnProfileApplied(object? sender, ProfileReport report)
    {
        if (!report.Succeeded && _flyout?.IsVisible != true && _main?.IsVisible != true
            && _hud?.IsVisible != true)
        {
            _tray?.Notify(string.Join('\n', _model.Profiles.ResultLines));
        }
    }

    private void ToggleFlyout()
    {
        if (_flyout?.IsVisible == true)
        {
            _flyout.Dismiss();
        }
        else
        {
            ShowFlyoutPanel();
        }
    }

    private void OnTrayClicked()
    {
        if (!_toggle.Released())
        {
            _flyout?.Dismiss();
            return;
        }

        ShowFlyoutPanel();
    }

    private void ShowFlyoutPanel()
    {
        if (_flyout is null)
        {
            _flyout = new FlyoutWindow(_model.Flyout, _theme);
            _flyout.Dismissed += (_, _) => _toggle.Closed();
            _flyout.OpenWindowRequested += (_, _) =>
            {
                _flyout.Dismiss();
                ShowMain();
            };
        }

        RefreshValues();
        _flyout.ShowAt(NativeMethods.CursorPosition());
    }

    private void ShowMain()
    {
        if (_main is null)
        {
            _main = new MainWindow(_model.Main, _theme);
            _main.Closed += (_, _) => _main = null;
            _main.Activated += (_, _) =>
            {
                RefreshValues();
                _model.Settings.RefreshStartup();
                if (_model.Main.IsTools)
                {
                    _ = _model.Tools.Fps.RefreshAccessAsync();
                }
            };
        }

        _main.Show();
        if (_main.WindowState == WindowState.Minimized)
        {
            _main.WindowState = WindowState.Normal;
        }

        _main.Activate();
    }

    /// <summary>The monitor's own buttons may have changed something since the last look.</summary>
    private void RefreshValues()
    {
        _model.Monitors.CheckForConflicts();
        if (_lastRefresh is { } last && Environment.TickCount64 - last < RefreshThrottle.TotalMilliseconds)
        {
            return;
        }

        _lastRefresh = Environment.TickCount64;
        _ = _monitors.RefreshAllAsync();
    }

    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        _theme.Apply(_settings.Current.Theme);
        Localizer.Instance.Apply(_settings.Current.Language);
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _log.Error("Unhandled error", e.Exception);
        _tray?.Notify(Localizer.Instance["Error.Unexpected"]);
        e.Handled = true;
    }

    /// <summary>The window of the on-screen confirmation is made when it is first needed.</summary>
    private sealed class LazyHud(Func<HudWindow> window) : IHud
    {
        public void Show(HudViewModel content) => window().Show(content);
    }

    private sealed class WpfClipboard : IClipboard
    {
        public bool SetText(string text)
        {
            try
            {
                Clipboard.SetText(text);
                return true;
            }
            catch (ExternalException)
            {
                // Another program holds the clipboard; the user can try again.
                return false;
            }
        }
    }
}
