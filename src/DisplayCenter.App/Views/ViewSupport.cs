using System.Windows;
using System.Windows.Media;
using DisplayCenter.App.Controls;
using DisplayCenter.App.ViewModels;

namespace DisplayCenter.App.Views;

/// <summary>Routes what the user did on a setting to its view model.</summary>
internal static class ViewSupport
{
    public static ShellViewModel? ShellOf(DependencyObject element)
    {
        for (var current = element; current is not null; current = VisualTreeHelper.GetParent(current))
        {
            if (current is FrameworkElement { DataContext: ShellViewModel shell })
            {
                return shell;
            }
        }

        return null;
    }

    public static void SliderChanged(object? sender, double value)
    {
        if (sender is UserSlider { DataContext: RangeFeatureViewModel feature })
        {
            feature.SetFromUser(value);
        }
        else if (sender is UserSlider { DataContext: MonitorViewModel { Brightness: { } brightness } })
        {
            brightness.SetFromUser(value);
        }
    }

    public static void Picked(object? sender, object item)
    {
        if (sender is not PickerBox picker || item is not OptionItem option)
        {
            return;
        }

        var feature = picker.DataContext switch
        {
            ChoiceFeatureViewModel choice => choice,
            MonitorViewModel monitor => monitor.Input,
            _ => null,
        };
        if (feature is not null)
        {
            ShellOf(picker)?.Choose(feature, option);
        }
    }

    public static void Toggled(object? sender, bool on)
    {
        if (sender is UserToggle { DataContext: SwitchFeatureViewModel feature })
        {
            feature.SetFromUser(on);
        }
    }
}
