using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DisplayCenter.App.Controls;

/// <summary>
/// A combo box that reports only what the user picked. A closed box does not change on arrow keys or the
/// wheel, so nothing is written by scrolling past it.
/// </summary>
public class PickerBox : ComboBox
{
    public static readonly DependencyProperty ModelProperty = DependencyProperty.Register(
        nameof(Model), typeof(object), typeof(PickerBox),
        new PropertyMetadata(null, (d, _) => ((PickerBox)d).ApplyModel()));

    private bool _applying;

    public PickerBox()
    {
        IsSynchronizedWithCurrentItem = false;
        IsTextSearchEnabled = false;
    }

    public event EventHandler<object>? UserPicked;

    public object? Model
    {
        get => GetValue(ModelProperty);
        set => SetValue(ModelProperty, value);
    }

    protected override void OnSelectionChanged(SelectionChangedEventArgs e)
    {
        base.OnSelectionChanged(e);
        if (!_applying && SelectedItem is { } item && !ReferenceEquals(item, Model))
        {
            UserPicked?.Invoke(this, item);
        }
    }

    protected override void OnItemsChanged(NotifyCollectionChangedEventArgs e)
    {
        _applying = true;
        base.OnItemsChanged(e);
        _applying = false;
        ApplyModel();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (!IsDropDownOpen && e.Key is Key.Up or Key.Down or Key.Left or Key.Right or Key.Home or Key.End
            or Key.PageUp or Key.PageDown)
        {
            IsDropDownOpen = true;
            e.Handled = true;
            return;
        }

        base.OnPreviewKeyDown(e);
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        if (IsDropDownOpen)
        {
            base.OnMouseWheel(e);
        }
    }

    private void ApplyModel()
    {
        _applying = true;
        SetCurrentValue(SelectedItemProperty, Model is not null && Items.Contains(Model) ? Model : null);
        _applying = false;
    }
}
