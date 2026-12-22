using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DisplayCenter.App.Controls;

/// <summary>
/// A box for a whole number. It reports on Enter, on leaving and on the arrow keys, and only values the user
/// entered; text that is not a number goes back to what it was.
/// </summary>
public class NumberBox : TextBox
{
    public static readonly DependencyProperty ModelProperty = DependencyProperty.Register(
        nameof(Model), typeof(int), typeof(NumberBox),
        new PropertyMetadata(0, (d, _) => ((NumberBox)d).ShowModel()));

    public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(
        nameof(Minimum), typeof(int), typeof(NumberBox), new PropertyMetadata(int.MinValue));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(int), typeof(NumberBox), new PropertyMetadata(int.MaxValue));

    public NumberBox()
    {
        MaxLength = 6;
        ShowModel();
    }

    public event EventHandler<int>? UserChanged;

    public int Model
    {
        get => (int)GetValue(ModelProperty);
        set => SetValue(ModelProperty, value);
    }

    public int Minimum
    {
        get => (int)GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    public int Maximum
    {
        get => (int)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    /// <summary>Takes what is typed.</summary>
    internal void Commit()
    {
        if (int.TryParse(Text, NumberStyles.AllowLeadingSign | NumberStyles.AllowLeadingWhite
            | NumberStyles.AllowTrailingWhite, CultureInfo.CurrentCulture, out int value))
        {
            Report(value);
        }

        ShowModel();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        int step = e.Key switch { Key.Up => 1, Key.Down => -1, Key.PageUp => 10, Key.PageDown => -10, _ => 0 };
        if (e.Key == Key.Enter)
        {
            Commit();
            SelectAll();
            e.Handled = true;
        }
        else if (step != 0)
        {
            Commit();
            Report((int)Math.Clamp((long)Model + step, int.MinValue, int.MaxValue));
            ShowModel();
            e.Handled = true;
        }

        base.OnPreviewKeyDown(e);
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        SelectAll();
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        Commit();
    }

    private void Report(int value)
    {
        value = Math.Clamp(value, Minimum, Maximum);
        if (value != Model)
        {
            UserChanged?.Invoke(this, value);
        }
    }

    private void ShowModel() => Text = Model.ToString(CultureInfo.CurrentCulture);
}
