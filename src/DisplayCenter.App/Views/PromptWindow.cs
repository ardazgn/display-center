using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using DisplayCenter.App.Interop;
using DisplayCenter.App.Services;
using DisplayCenter.App.ViewModels;

namespace DisplayCenter.App.Views;

/// <summary>
/// The input question on its own, for a hotkey pressed while no window is open. Closing it, Escape or Cancel
/// mean no.
/// </summary>
internal sealed class PromptWindow : Window
{
    private readonly PromptViewModel _prompt;

    public PromptWindow(PromptViewModel prompt, ThemeManager theme)
    {
        _prompt = prompt;
        var view = new ConfirmView();
        view.SetBinding(DataContextProperty, new Binding(nameof(PromptViewModel.Confirmation)) { Source = prompt });
        Content = view;

        // The question stands alone here: nothing behind it to dim.
        Resources["ScrimBrush"] = Brushes.Transparent;
        Title = "Display Center";
        Width = 448;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;
        UseLayoutRounding = true;
        SetResourceReference(BackgroundProperty, "BgBrush");
        WindowChromeSupport.Attach(this, theme);
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                _prompt.CancelConfirmation();
            }
        };
        prompt.PropertyChanged += OnPromptChanged;
    }

    /// <summary>Shows the window in front; a hotkey press gives the right to do that.</summary>
    public void Ask()
    {
        Show();
        NativeMethods.BringToFront(new WindowInteropHelper(this).Handle);
        Activate();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        _prompt.PropertyChanged -= OnPromptChanged;
        _prompt.CancelConfirmation();
    }

    private void OnPromptChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ShellViewModel.IsConfirming) && !_prompt.IsConfirming)
        {
            _prompt.PropertyChanged -= OnPromptChanged;
            Close();
        }
    }
}
