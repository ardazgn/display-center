using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using DisplayCenter.App.Services;
using DisplayCenter.App.ViewModels;

namespace DisplayCenter.App.Views;

internal sealed class MainWindow : Window
{
    public MainWindow(MainViewModel shell, ThemeManager theme)
    {
        Content = new MainView { DataContext = shell };
        Title = "Display Center";
        Icon = BitmapFrame.Create(new Uri("pack://application:,,,/DisplayCenter;component/Assets/app.ico"));
        Width = 900;
        Height = 660;
        MinWidth = 720;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        UseLayoutRounding = true;
        SetResourceReference(BackgroundProperty, "BgBrush");
        WindowChromeSupport.Attach(this, theme);
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && shell.IsConfirming)
            {
                shell.CancelConfirmation();
                e.Handled = true;
            }
        };
        Closed += (_, _) => shell.CancelConfirmation();
    }
}
