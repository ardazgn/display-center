using System.Windows.Threading;
using DisplayCenter.App.Interop;
using DisplayCenter.App.Services;
using DisplayCenter.Core.Overlay;
using Forms = System.Windows.Forms;

namespace DisplayCenter.App.Views;

/// <summary>
/// A picture over everything else: topmost, never focused, not in Alt+Tab or the taskbar, and clicks go through
/// it. It is a plain layered window as large as its picture and takes physical pixels, so no scaling touches
/// it. It is not visible over exclusive full screen, and nothing is done to hide it from screen capture.
/// </summary>
/// <remarks>Not a WPF window: WPF removes the layered style from windows whose picture it does not draw.</remarks>
internal sealed class OverlayWindow : IOverlaySurface
{
    private readonly Native _window;

    /// <param name="dpiChanged">The scale of the window's monitor changed: draw again.</param>
    public OverlayWindow(Action dpiChanged) => _window = new Native(dpiChanged);

    /// <summary>For tests: the window has a picture and is up.</summary>
    internal bool IsShown => _window.Handle != 0 && NativeMethods.IsShown(_window.Handle);

    public void Show(PixelImage image, int x, int y)
    {
        if (_window.Handle != 0 && NativeMethods.ShowLayered(_window.Handle, image, x, y))
        {
            NativeMethods.KeepOnTop(_window.Handle);
        }
    }

    public void KeepOnTop()
    {
        if (_window.Handle != 0)
        {
            NativeMethods.KeepOnTop(_window.Handle);
        }
    }

    public void Dispose()
    {
        if (_window.Handle != 0)
        {
            _window.DestroyHandle();
        }
    }

    private sealed class Native : Forms.NativeWindow
    {
        private const int DpiChanged = 0x02E0;
        private const int Popup = unchecked((int)0x80000000);
        private const int TopMost = 0x00000008;
        private const int Transparent = 0x00000020;
        private const int ToolWindow = 0x00000080;
        private const int Layered = 0x00080000;
        private const int NoActivate = 0x08000000;

        private readonly Action _dpiChanged;

        public Native(Action dpiChanged)
        {
            _dpiChanged = dpiChanged;
            CreateHandle(new Forms.CreateParams
            {
                Caption = "Display Center overlay",
                Style = Popup,
                ExStyle = TopMost | Transparent | ToolWindow | Layered | NoActivate,
                Width = 1,
                Height = 1,
            });
        }

        protected override void WndProc(ref Forms.Message m)
        {
            if (m.Msg == DpiChanged)
            {
                // Size and place are set with the next picture, not by Windows' suggestion.
                Dispatcher.CurrentDispatcher.BeginInvoke(() =>
                {
                    if (Handle != 0)
                    {
                        _dpiChanged();
                    }
                });
                return;
            }

            base.WndProc(ref m);
        }
    }
}
