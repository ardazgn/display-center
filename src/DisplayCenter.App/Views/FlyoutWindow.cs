using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using DisplayCenter.App.Interop;
using DisplayCenter.App.Services;
using DisplayCenter.App.ViewModels;

namespace DisplayCenter.App.Views;

/// <summary>The quick panel: opens next to the taskbar and closes when it loses the focus or on Escape.</summary>
internal sealed class FlyoutWindow : Window
{
    private readonly FlyoutViewModel _shell;
    private readonly FlyoutView _view;
    private PixelPoint _anchor;
    private bool _closing;

    public FlyoutWindow(FlyoutViewModel shell, ThemeManager theme)
    {
        _shell = shell;
        _view = new FlyoutView { DataContext = shell };
        Content = _view;
        Title = "Display Center";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        UseLayoutRounding = true;
        SetResourceReference(BackgroundProperty, "SurfaceBrush");
        WindowChromeSupport.Attach(this, theme);
        Deactivated += (_, _) => Dismiss();
        KeyDown += OnKey;

        // A confirmation needs room even when the panel is short.
        shell.PropertyChanged += OnShellChanged;
    }

    private const int WindowSizeMessage = 0x0005;

    public event EventHandler? Dismissed;

    public event EventHandler? OpenWindowRequested
    {
        add => _view.OpenWindowRequested += value;
        remove => _view.OpenWindowRequested -= value;
    }

    public void ShowAt(PixelPoint anchor)
    {
        _anchor = anchor;
        var screen = NativeMethods.ScreenAt(anchor);
        _view.MaxHeight = Math.Max(240, (screen.Work.Height / screen.Scale) - 24);

        nint handle = new WindowInteropHelper(this).EnsureHandle();

        // Lay out on the target screen (for its DPI) before anything is visible.
        NativeMethods.SetAttribute(handle, NativeMethods.DwmCloak, 1);
        NativeMethods.Move(handle, screen.Work.Left, screen.Work.Top);
        Show();
        UpdateLayout();
        Reposition();
        NativeMethods.SetAttribute(handle, NativeMethods.DwmCloak, 0);
        NativeMethods.BringToFront(handle);
        Activate();
    }

    public void Dismiss()
    {
        if (!IsVisible || _closing)
        {
            return;
        }

        _closing = true;
        _shell.CancelConfirmation();
        Hide();
        _closing = false;
        Dismissed?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // Follow the native size: WPF reports a new size before the window has it, which would leave the
        // panel one step behind (and over the taskbar) when its content grows.
        HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(
            (nint window, int message, nint wParam, nint lParam, ref bool handled) =>
            {
                if (message == WindowSizeMessage)
                {
                    Dispatcher.BeginInvoke(Reposition);
                }

                return 0;
            });
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // Alt+F4 only hides the panel.
        // Hiding is not allowed while closing, so it is posted; at shutdown the cancel is ignored anyway.
        ArgumentNullException.ThrowIfNull(e);
        e.Cancel = true;
        Dispatcher.BeginInvoke(Dismiss);
        base.OnClosing(e);
    }

    private void Reposition()
    {
        nint handle = new WindowInteropHelper(this).Handle;
        if (handle == 0 || !IsVisible)
        {
            return;
        }

        var rect = NativeMethods.WindowRect(handle);
        var position = FlyoutPlacement.Place(
            NativeMethods.ScreenAt(_anchor), _anchor, new PixelSize(rect.Width, rect.Height));
        NativeMethods.Move(handle, position.X, position.Y);
    }

    private void OnShellChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ShellViewModel.IsConfirming))
        {
            _view.MinHeight = _shell.IsConfirming ? Math.Min(260, _view.MaxHeight) : 0;
        }
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
        {
            return;
        }

        e.Handled = true;
        if (_shell.IsConfirming)
        {
            _shell.CancelConfirmation();
        }
        else
        {
            Dismiss();
        }
    }
}
