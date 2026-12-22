using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DisplayCenter.App.Controls;
using DisplayCenter.App.ViewModels;

#pragma warning disable CA1822 // XAML event handlers must be instance members.

namespace DisplayCenter.App.Views;

internal partial class OverlayTemplates : ResourceDictionary
{
    public OverlayTemplates() => InitializeComponent();

    private void OnSliderChanged(object? sender, double value)
    {
        if (sender is FrameworkElement { DataContext: SliderSettingViewModel row })
        {
            row.SetFromUser(value);
        }
    }

    private void OnNumberChanged(object? sender, int value)
    {
        if (sender is NumberBox { DataContext: NumberSettingViewModel row })
        {
            row.SetFromUser(value);
        }
    }

    private void OnPicked(object? sender, object item)
    {
        if (sender is PickerBox { DataContext: ChoiceSettingViewModel row })
        {
            row.PickFromUser((OptionItem)item);
        }
    }

    private void OnToggled(object? sender, bool on)
    {
        if (sender is UserToggle { DataContext: ToggleSettingViewModel row })
        {
            row.SetFromUser(on);
        }
    }

    private void OnHexKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            TakeHex(sender);
            e.Handled = true;
        }
    }

    private void OnHexLeft(object sender, KeyboardFocusChangedEventArgs e) => TakeHex(sender);

    private static void TakeHex(object sender)
    {
        if (sender is TextBox { DataContext: ColorSettingViewModel row } box && box.Text != row.Hex)
        {
            row.Pick(box.Text);

            // Typing overrides the binding's value: show what is set now.
            box.Text = row.Hex;
            box.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();
        }
    }
}
