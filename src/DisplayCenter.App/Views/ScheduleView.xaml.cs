using System.Windows;
using System.Windows.Controls;
using DisplayCenter.App.ViewModels;

#pragma warning disable CA1822 // XAML event handlers must be instance members.

namespace DisplayCenter.App.Views;

/// <summary>The schedule page and its editor.</summary>
internal partial class ScheduleView : UserControl
{
    public ScheduleView() => InitializeComponent();

    private ScheduleViewModel? Page => DataContext as ScheduleViewModel;

    private ScheduleEditorViewModel? Editor => Page?.Editor;

    private void OnToggled(object? sender, bool on) => Page?.SetEnabledFromUser(on);

    private void OnEntryToggled(object? sender, bool on)
    {
        if (sender is FrameworkElement { DataContext: ScheduleItemViewModel item })
        {
            item.SetOnFromUser(on);
        }
    }

    private void OnCheck(object? sender, bool on)
    {
        if (sender is FrameworkElement { DataContext: CheckItem item })
        {
            item.IsOn = on;
        }
    }

    private void OnActionPicked(object? sender, object item) => Editor?.PickAction((OptionItem)item);

    private void OnProfilePicked(object? sender, object item) => Editor?.PickProfile((OptionItem)item);

    private void OnUseBrightness(object? sender, bool on) => Editor?.SetUseBrightness(on);

    private void OnBrightness(object? sender, double value) => Editor?.SetBrightness(value);

    private void OnUseBlueLight(object? sender, bool on) => Editor?.SetUseBlueLight(on);

    private void OnBlueLight(object? sender, double value) => Editor?.SetBlueLight(value);

    private void OnAllMonitors(object? sender, bool on) => Editor?.SetAllMonitors(on);
}
