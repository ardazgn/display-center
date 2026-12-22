using System.Windows;

#pragma warning disable CA1822 // XAML event handlers must be instance members.

namespace DisplayCenter.App.Views;

internal partial class FeatureTemplates : ResourceDictionary
{
    public FeatureTemplates() => InitializeComponent();

    private void OnSliderChanged(object? sender, double value) => ViewSupport.SliderChanged(sender, value);

    private void OnPicked(object? sender, object item) => ViewSupport.Picked(sender, item);

    private void OnToggled(object? sender, bool on) => ViewSupport.Toggled(sender, on);
}
