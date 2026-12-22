using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DisplayCenter.App.ViewModels;
using DisplayCenter.Core.Overlay;

namespace DisplayCenter.App.Views;

/// <summary>Draws a short line of text on a dark panel as a picture in physical pixels.</summary>
internal static class PanelImage
{
    private static readonly Typeface Face = new(
        new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    public static PixelImage Draw(PanelLook look, double scale)
    {
        _ = OverlayColor.TryParse(look.Color, out var color);
        var ink = Brush(255, color.R, color.G, color.B);
        FormattedText Measure(string line) => new(
            line, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, look.TextSize, ink, scale);
        var text = Measure(look.Text);
        double textWidth = text.WidthIncludingTrailingWhitespace;
        if (look.Widest is { } widest)
        {
            textWidth = Math.Max(textWidth, Measure(widest).WidthIncludingTrailingWhitespace);
        }

        double padX = look.TextSize * 0.4;
        double padY = look.TextSize * 0.1;
        int width = (int)Math.Ceiling((textWidth + (2 * padX)) * scale);
        int height = (int)Math.Ceiling((text.Height + (2 * padY)) * scale);

        var visual = new DrawingVisual();
        TextOptions.SetTextRenderingMode(visual, TextRenderingMode.Grayscale);
        using (var context = visual.RenderOpen())
        {
            byte alpha = (byte)Math.Round(look.BackgroundOpacity * 2.55);
            double corner = look.TextSize * 0.2;
            if (alpha > 0)
            {
                context.DrawRoundedRectangle(
                    Brush(alpha, 0, 0, 0), null, new Rect(0, 0, width / scale, height / scale), corner, corner);
            }
            else
            {
                // Without a panel a thin dark edge keeps the digits readable on light pictures.
                var shape = text.BuildGeometry(new Point(padX, padY));
                context.DrawGeometry(null, new Pen(Brush(200, 0, 0, 0), 2), shape);
            }

            context.DrawText(text, new Point(padX, padY));
        }

        var bitmap = new RenderTargetBitmap(width, height, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var pixels = new byte[width * height * 4];
        bitmap.CopyPixels(pixels, width * 4, 0);
        return new PixelImage(width, height, pixels);
    }

    private static SolidColorBrush Brush(byte a, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }
}
