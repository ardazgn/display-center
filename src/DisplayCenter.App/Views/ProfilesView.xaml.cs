using System.Windows;
using System.Windows.Controls;
using DisplayCenter.App.Controls;
using DisplayCenter.App.ViewModels;

#pragma warning disable CA1822 // XAML event handlers must be instance members.

namespace DisplayCenter.App.Views;

/// <summary>The profiles page. Its editor changes only the draft of a profile, never a monitor.</summary>
internal partial class ProfilesView : UserControl
{
    public ProfilesView() => InitializeComponent();

    private void OnSettingIncluded(object? sender, bool on)
    {
        if (sender is FrameworkElement { DataContext: ProfileSettingViewModel setting })
        {
            setting.SetIncludedFromUser(on);
        }
    }

    private void OnMonitorIncluded(object? sender, bool on)
    {
        if (sender is FrameworkElement { DataContext: ProfileMonitorViewModel monitor })
        {
            monitor.SetIncludedFromUser(on);
        }
    }

    private void OnValueChanged(object? sender, double value)
    {
        if (sender is UserSlider { DataContext: ProfileSettingViewModel setting })
        {
            setting.SetValueFromUser(value);
        }
    }

    private void OnValuePicked(object? sender, object item)
    {
        if (sender is PickerBox { DataContext: ProfileSettingViewModel setting } && item is OptionItem option)
        {
            setting.PickFromUser(option);
        }
    }
}
