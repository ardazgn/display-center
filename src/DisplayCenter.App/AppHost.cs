using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using DisplayCenter.App.Interop;
using DisplayCenter.App.Localization;
using DisplayCenter.App.Services;
using DisplayCenter.App.ViewModels;
using DisplayCenter.App.Views;
using DisplayCenter.Core.Capabilities;
using DisplayCenter.Core.Settings;

namespace DisplayCenter.App;

/// <summary>The composition root: builds the services, the tray icon and the windows.</summary>
internal sealed class AppHost : IDisposable
{
    private static readonly TimeSpan RefreshThrottle = TimeSpan.FromSeconds(10);

    private readonly Application _application;
    private readonly Log _log;
    private readonly SettingsService _settings;
    private readonly MonitorService _monitors;
    private readonly ThemeManager _theme;
    private readonly MonitorsViewModel _monitorsViewModel;
    private readonly FlyoutToggle _toggle = new(() => Environment.TickCount64);
    private TrayIcon? _tray;
    private FlyoutWindow? _flyout;
    private MainWindow? _main;
    private long? _lastRefresh;

    public AppHost(Application application, AppPaths paths, IMonitorSource source, Log log)
    {
        _application = application;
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
        _monitorsViewModel = new MonitorsViewModel(context);
        Flyout = new FlyoutViewModel(_monitorsViewModel);
        Main = new MainViewModel(_monitorsViewModel, new SettingsViewModel(context));
        _settings.Changed += OnSettingsChanged;
    }

    public FlyoutViewModel Flyout { get; }

    public MainViewModel Main { get; }

    public void Start(bool showWindow)
    {
        _application.DispatcherUnhandledException += OnUnhandled;
        _tray = new TrayIcon(_theme);
        _tray.Pressed += (_, _) => _toggle.Pressed(_flyout?.IsVisible == true);
        _tray.Clicked += (_, _) => OnTrayClicked();
        _tray.OpenRequested += (_, _) => ShowMain();
        _tray.RescanRequested += (_, _) => _monitorsViewModel.RescanCommand.Execute(null);
        _tray.ExitRequested += (_, _) => _application.Shutdown();

        _monitorsViewModel.CheckForConflicts();
        _ = _monitors.RescanAsync();
        _lastRefresh = Environment.TickCount64;
        if (showWindow)
        {
            ShowMain();
        }
    }

    public void Dispose()
    {
        _tray?.Dispose();
        _settings.Dispose();
        _monitors.Dispose();
        _theme.Dispose();
        _log.Info("Exited.");
    }

    /// <summary>Opens the panel without a tray click (demo mode aid).</summary>
    public void ShowFlyout() => _application.Dispatcher.BeginInvoke(() =>
    {
        _toggle.Pressed(isOpen: false);
        OnTrayClicked();
    });

    private void OnTrayClicked()
    {
        if (!_toggle.Released())
        {
            _flyout?.Dismiss();
            return;
        }

        if (_flyout is null)
        {
            _flyout = new FlyoutWindow(Flyout, _theme);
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
            _main = new MainWindow(Main, _theme);
            _main.Closed += (_, _) => _main = null;
            _main.Activated += (_, _) => RefreshValues();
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
        _monitorsViewModel.CheckForConflicts();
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
