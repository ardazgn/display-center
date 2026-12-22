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
            SettingsItem.IsSelected = shell.IsSettings;
        }
    }

    private void OnShellChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.IsSettings) or nameof(MainViewModel.Page) && Shell is { } shell)
        {
            SettingsItem.IsSelected = shell.IsSettings;
        }

        // A new page starts at the top.
        if (e.PropertyName == nameof(MainViewModel.IsSettings) || e.PropertyName == nameof(MainViewModel.SelectedMonitor))
        {
            PageScroller.ScrollToTop();
        }
    }

    private void OnSettingsSelected(object sender, SelectionChangedEventArgs e)
    {
        if (SettingsItem.IsSelected)
        {
            Shell?.ShowSettings();
        }
    }

    private void OnLanguagePicked(object? sender, object item) => Shell?.Settings.SetLanguage((OptionItem)item);

    private void OnThemePicked(object? sender, object item) => Shell?.Settings.SetTheme((OptionItem)item);

    private void OnStepChanged(object? sender, double value) => Shell?.Settings.SetBrightnessStep(value);

    private void OnExperimentalToggled(object? sender, bool on) => _ = Shell?.Settings.SetShowExperimentalAsync(on);
}
