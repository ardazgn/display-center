using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using DisplayCenter.App.ViewModels;

namespace DisplayCenter.App.Views;

internal partial class MainView : UserControl
{
    public MainView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    /// <summary>The scrolling page area, for snapshots and tests.</summary>
    public ScrollViewer Scroller => PageScroller;

    private MainViewModel? Shell => DataContext as MainViewModel;

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is MainViewModel old)
        {
            old.PropertyChanged -= OnShellChanged;
        }

        if (e.NewValue is MainViewModel shell)
        {
            shell.PropertyChanged += OnShellChanged;
            SelectPage(shell);
        }
    }

    private void OnShellChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.IsSettings) or nameof(MainViewModel.IsProfiles)
            or nameof(MainViewModel.IsSchedule) or nameof(MainViewModel.IsTools) or nameof(MainViewModel.Page) && Shell is { } shell)
        {
            SelectPage(shell);
        }

        // A new page starts at the top.
        if (e.PropertyName is nameof(MainViewModel.IsSettings) or nameof(MainViewModel.IsProfiles)
            or nameof(MainViewModel.IsSchedule) or nameof(MainViewModel.IsTools) or nameof(MainViewModel.SelectedMonitor))
        {
            PageScroller.ScrollToTop();
        }
    }

    private void SelectPage(MainViewModel shell)
    {
        SettingsItem.IsSelected = shell.IsSettings;
        ProfilesItem.IsSelected = shell.IsProfiles;
        ScheduleItem.IsSelected = shell.IsSchedule;
        ToolsItem.IsSelected = shell.IsTools;
    }

    private void OnBottomSelected(object sender, SelectionChangedEventArgs e)
    {
        if (SettingsItem.IsSelected)
        {
            Shell?.ShowSettings();
        }
        else if (ProfilesItem.IsSelected)
        {
            Shell?.ShowProfiles();
        }
        else if (ScheduleItem.IsSelected)
        {
            Shell?.ShowSchedule();
        }
        else if (ToolsItem.IsSelected)
        {
            Shell?.ShowTools();
        }
    }

    private void OnLanguagePicked(object? sender, object item) => Shell?.Settings.SetLanguage((OptionItem)item);

    private void OnThemePicked(object? sender, object item) => Shell?.Settings.SetTheme((OptionItem)item);

    private void OnStepChanged(object? sender, double value) => Shell?.Settings.SetBrightnessStep(value);

    private void OnStartupToggled(object? sender, bool on) => Shell?.Settings.SetStartWithWindows(on);

    private void OnStartupProfilePicked(object? sender, object item) =>
        Shell?.Settings.SetStartupProfile((ProfileChoice)item);

    private void OnHudToggled(object? sender, bool on) => Shell?.Settings.SetShowHud(on);

    private void OnExperimentalToggled(object? sender, bool on) => _ = Shell?.Settings.SetShowExperimentalAsync(on);
}
