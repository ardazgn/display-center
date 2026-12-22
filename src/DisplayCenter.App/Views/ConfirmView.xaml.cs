using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace DisplayCenter.App.Views;

internal partial class ConfirmView : UserControl
{
    public ConfirmView()
    {
        InitializeComponent();

        // The safe answer has the focus.
        IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is true)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Input, () => Keyboard.Focus(CancelButton));
            }
        };
    }
}
