using System.Windows;
using System.Windows.Controls;

namespace DisplayCenter.App.Controls;

/// <summary>An on/off switch that reports only what the user did (mouse, keyboard or UI Automation).</summary>
public class UserToggle : CheckBox
{
    public static readonly DependencyProperty ModelProperty = DependencyProperty.Register(
        nameof(Model), typeof(bool), typeof(UserToggle),
        new PropertyMetadata(false, (d, e) => ((UserToggle)d).SetCurrentValue(IsCheckedProperty, e.NewValue)));

    public event EventHandler<bool>? UserToggled;

    public bool Model
    {
        get => (bool)GetValue(ModelProperty);
        set => SetValue(ModelProperty, value);
    }

    protected override void OnToggle()
    {
        base.OnToggle();
        bool wanted = IsChecked == true;
        UserToggled?.Invoke(this, wanted);

        // If nothing came of it, show the real state again.
        SetCurrentValue(IsCheckedProperty, Model);
    }
}
