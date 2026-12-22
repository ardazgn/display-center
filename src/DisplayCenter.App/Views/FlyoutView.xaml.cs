using System.Windows;
using System.Windows.Controls;
using DisplayCenter.App.ViewModels;

#pragma warning disable CA1822 // XAML event handlers must be instance members.

namespace DisplayCenter.App.Views;

internal partial class FlyoutView : UserControl
{
    public FlyoutView() => InitializeComponent();

    public event EventHandler? OpenWindowRequested;

    private FlyoutViewModel? Shell => DataContext as FlyoutViewModel;

    private void OnOpenWindow(object sender, RoutedEventArgs e) => OpenWindowRequested?.Invoke(this, EventArgs.Empty);

    private void OnSliderChanged(object? sender, double value) => ViewSupport.SliderChanged(sender, value);

    private void OnPicked(object? sender, object item) => ViewSupport.Picked(sender, item);

    private void OnLinkToggled(object? sender, bool on) => Shell?.Monitors.SetLinkedFromUser(on);

    private void OnLinkedChanged(object? sender, double value) => Shell?.Monitors.SetLinkedLevelFromUser(value);
}
