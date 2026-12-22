using System.Windows.Controls;
using DisplayCenter.App.ViewModels;

namespace DisplayCenter.App.Views;

internal partial class FpsCounterCard : UserControl
{
    public FpsCounterCard() => InitializeComponent();

    private void OnShown(object? sender, bool on) => (DataContext as FpsCounterViewModel)?.SetOn(on);
}
