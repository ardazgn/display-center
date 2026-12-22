using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DisplayCenter.App.ViewModels;
using DisplayCenter.Core.Overlay;

namespace DisplayCenter.App.Views;

/// <summary>
/// An overlay as it will look, at the same pixel size, on a background that is half light and half dark. What
/// does not fit is cut off.
/// </summary>
internal sealed class OverlayPreview : FrameworkElement
{
    public static readonly DependencyProperty ImageProperty = Register<PixelImage>(nameof(Image));

    public static readonly DependencyProperty PanelProperty = Register<PanelLook>(nameof(Panel));

    public PixelImage? Image
    {
        get => (PixelImage?)GetValue(ImageProperty);
        set => SetValue(ImageProperty, value);
    }

    /// <summary>A panel to draw instead of a ready picture, at this window's scale.</summary>
    public PanelLook? Panel
    {
        get => (PanelLook?)GetValue(PanelProperty);
        set => SetValue(PanelProperty, value);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        double width = ActualWidth, height = ActualHeight;
        drawingContext.PushClip(new RectangleGeometry(new Rect(0, 0, width, height), 6, 6));
        drawingContext.DrawRectangle(Fill(0xE9, 0xEC, 0xEF), null, new Rect(0, 0, width / 2, height));
        drawingContext.DrawRectangle(Fill(0x1D, 0x24, 0x2B), null, new Rect(width / 2, 0, width / 2, height));

        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        if ((Panel is { } look ? PanelImage.Draw(look, scale) : Image) is { } image)
        {
            var bitmap = BitmapSource.Create(
                image.Width, image.Height, 96, 96, PixelFormats.Pbgra32, null, image.Pixels, image.Stride);

            // Whole pixels, so that one pixel of the picture is one pixel of the screen.
            double x = Math.Floor(((width * scale) - image.Width) / 2) / scale;
            double y = Math.Floor(((height * scale) - image.Height) / 2) / scale;
            drawingContext.DrawImage(bitmap, new Rect(x, y, image.Width / scale, image.Height / scale));
        }

        drawingContext.Pop();
    }

    private static SolidColorBrush Fill(byte r, byte g, byte b) => new(Color.FromRgb(r, g, b));

    private static DependencyProperty Register<T>(string name) => DependencyProperty.Register(
        name, typeof(T), typeof(OverlayPreview),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>So that a screen reader finds the preview by its name.</summary>
    private sealed class Peer(OverlayPreview owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;
    }
}
