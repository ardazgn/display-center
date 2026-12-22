using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using DisplayCenter.App.Interop;
using DisplayCenter.App.Services;

namespace DisplayCenter.App.Views;

/// <summary>Rounded corners and a title bar matching the theme, through the desktop window manager.</summary>
internal static class WindowChromeSupport
{
    public static void Attach(Window window, ThemeManager theme)
    {
        void Apply()
        {
            nint handle = new WindowInteropHelper(window).Handle;
            if (handle == 0)
            {
                return;
            }

            NativeMethods.SetAttribute(handle, NativeMethods.DwmWindowCornerPreference, NativeMethods.DwmCornerRound);
            NativeMethods.SetAttribute(handle, NativeMethods.DwmUseImmersiveDarkMode, theme.IsDark ? 1 : 0);
            NativeMethods.SetAttribute(handle, NativeMethods.DwmCaptionColor, ColorRef(theme.Background));
        }

        void OnChanged(object? sender, EventArgs e) => Apply();

        window.SourceInitialized += (_, _) => Apply();
        theme.Changed += OnChanged;
        window.Closed += (_, _) => theme.Changed -= OnChanged;
    }

    private static int ColorRef(Color c) => c.R | (c.G << 8) | (c.B << 16);
}
