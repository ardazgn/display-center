using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DisplayCenter.App.Interop;
using DisplayCenter.App.ViewModels;

namespace DisplayCenter.App.Views;

/// <summary>
/// The confirmation shown after a hotkey, at the bottom of the screen with the pointer. It never takes the
/// focus or a click, so that a game or a video keeps running underneath.
/// </summary>
internal sealed class HudWindow : Window, IHud
{
    private const int BottomMarginDips = 48;
    private const int WindowSizeMessage = 0x0005;

    private static readonly TimeSpan Duration = TimeSpan.FromSeconds(1.5);

    private readonly HudView _view = new();
    private readonly DispatcherTimer _timer;
    private PixelPoint _pointer;

    public HudWindow()
    {
        Content = _view;
        Title = "Display Center";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        UseLayoutRounding = true;
        _timer = new DispatcherTimer { Interval = Duration };
        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            Hide();
        };
    }

    public void Show(HudViewModel content)
    {
        _view.DataContext = content;
        _timer.Stop();
        _timer.Start();
        _pointer = NativeMethods.CursorPosition();
        nint handle = new WindowInteropHelper(this).EnsureHandle();
        if (!IsVisible)
        {
            // Lay out on the target screen (for its DPI) before it is seen.
            var work = NativeMethods.ScreenAt(_pointer).Work;
            NativeMethods.SetAttribute(handle, NativeMethods.DwmCloak, 1);
            NativeMethods.Move(handle, work.Left, work.Top);
            Show();
        }

        UpdateLayout();
        Reposition();
        NativeMethods.SetAttribute(handle, NativeMethods.DwmCloak, 0);
        NativeMethods.KeepOnTop(handle);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        nint handle = new WindowInteropHelper(this).Handle;
        NativeMethods.MakeClickThrough(handle);
        HwndSource.FromHwnd(handle)?.AddHook(
            (nint window, int message, nint wParam, nint lParam, ref bool handled) =>
            {
                if (message == WindowSizeMessage)
                {
                    Dispatcher.BeginInvoke(Reposition);
                }

                return 0;
            });
    }

    private void Reposition()
    {
        nint handle = new WindowInteropHelper(this).Handle;
        if (handle == 0 || !IsVisible)
        {
            return;
        }

        var screen = NativeMethods.ScreenAt(_pointer);
        var rect = NativeMethods.WindowRect(handle);
        NativeMethods.Move(
            handle,
            screen.Work.Left + ((screen.Work.Width - rect.Width) / 2),
            screen.Work.Bottom - rect.Height - (int)Math.Round(BottomMarginDips * screen.Scale));
    }
}
