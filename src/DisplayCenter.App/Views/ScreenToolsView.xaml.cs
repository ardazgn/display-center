using System.Windows.Controls;
using DisplayCenter.App.ViewModels;

namespace DisplayCenter.App.Views;

internal partial class ScreenToolsView : UserControl
{
    public ScreenToolsView() => InitializeComponent();

    private void OnCrosshairToggled(object? sender, bool on) =>
        (DataContext as ScreenToolsViewModel)?.Crosshair.SetOn(on);

    private void OnTimerShown(object? sender, bool on) =>
        (DataContext as ScreenToolsViewModel)?.Timer.SetVisible(on);
}
