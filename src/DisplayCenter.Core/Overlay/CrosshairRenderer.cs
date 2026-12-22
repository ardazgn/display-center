namespace DisplayCenter.Core.Overlay;

/// <summary>
/// Draws the crosshair pixel by pixel. The picture is square and mirrored about its own middle, and its side is
/// even or odd like the part in the middle (the line width, or the diameter), so straight edges always fall on
/// pixel boundaries. <see cref="OverlayGeometry.Center"/> puts it on the monitor.
/// </summary>
public static class CrosshairRenderer
{
    /// <summary>Samples per pixel in each direction for round edges.</summary>
    private const int Samples = 8;

    /// <summary>Dots up to this size are drawn square: rounding them would only blur them.</summary>
    private const int LargestSquareDot = 3;

    public static PixelImage Render(CrosshairSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var s = settings.Normalized();
        _ = OverlayColor.TryParse(s.Color, out var color);
        int outline = s.Outline ? s.OutlineThickness : 0;
        int body = s.Shape switch
        {
            CrosshairShape.Cross or CrosshairShape.T => s.Thickness + (2 * (s.Gap + s.Size)),
            _ => s.Size,
        };
        int side = body + (2 * outline);

        var fill = new double[side * side];
        var edge = new double[side * side];
        Draw(s, side, 0, fill);
        if (outline > 0)
        {
            Draw(s, side, outline, edge);
        }

        double opacity = s.Opacity / 100.0;
        var pixels = new byte[side * side * 4];
        for (int i = 0; i < fill.Length; i++)
        {
            // The colour lies on a black shape that is larger by the outline.
            double alpha = Math.Max(fill[i], edge[i]) * opacity;
            double lit = fill[i] * opacity;
            pixels[4 * i] = (byte)Math.Round(color.B * lit);
            pixels[(4 * i) + 1] = (byte)Math.Round(color.G * lit);
            pixels[(4 * i) + 2] = (byte)Math.Round(color.R * lit);
            pixels[(4 * i) + 3] = (byte)Math.Round(255 * alpha);
        }

        return new PixelImage(side, side, pixels);
    }

    /// <summary>Coverage of every pixel by the shape, grown by <paramref name="grow"/> pixels on all sides.</summary>
    private static void Draw(CrosshairSettings s, int side, int grow, double[] coverage)
    {
        switch (s.Shape)
        {
            case CrosshairShape.Cross:
            case CrosshairShape.T:
                Arms(s, side, grow, coverage);
                break;
            case CrosshairShape.Dot:
                Dot(s.Size, side, grow, coverage);
                break;
            default:
                double outer = s.Size / 2.0;
                double inner = outer - Math.Min(s.Thickness, outer);
                Ring(inner > 0 ? Math.Max(0, inner - grow) : 0, outer + grow, side, coverage);
                if (s.Shape == CrosshairShape.CircleDot)
                {
                    // As wide as the line, and one more where that is needed to stay on whole pixels.
                    int dot = Math.Max(s.Thickness, 2);
                    dot += (dot ^ s.Size) & 1;
                    Dot(Math.Min(dot, s.Size), side, grow, coverage);
                }

                break;
        }
    }

    private static void Arms(CrosshairSettings s, int side, int grow, double[] coverage)
    {
        int t = s.Thickness;
        int near = (side - t) / 2;
        int reach = s.Gap + s.Size;
        int beyond = near + t + s.Gap;

        // Left, right, down and, except for the T, up.
        Fill(near - reach, near, s.Size, t);
        Fill(beyond, near, s.Size, t);
        Fill(near, beyond, t, s.Size);
        if (s.Shape == CrosshairShape.Cross)
        {
            Fill(near, near - reach, t, s.Size);
        }

        // With no gap the arms meet in a filled middle.
        if (s.Gap == 0)
        {
            Fill(near, near, t, t);
        }

        void Fill(int left, int top, int width, int height)
        {
            for (int y = Math.Max(0, top - grow); y < Math.Min(side, top + height + grow); y++)
            {
                for (int x = Math.Max(0, left - grow); x < Math.Min(side, left + width + grow); x++)
                {
                    coverage[(y * side) + x] = 1;
                }
            }
        }
    }

    private static void Dot(int diameter, int side, int grow, double[] coverage)
    {
        if (diameter > LargestSquareDot)
        {
            Ring(0, (diameter / 2.0) + grow, side, coverage);
            return;
        }

        int from = ((side - diameter) / 2) - grow;
        int to = from + diameter + (2 * grow);
        for (int y = from; y < to; y++)
        {
            for (int x = from; x < to; x++)
            {
                coverage[(y * side) + x] = 1;
            }
        }
    }

    /// <summary>Adds a ring around the middle; an inner radius of zero makes a disc.</summary>
    private static void Ring(double inner, double outer, int side, double[] coverage)
    {
        double middle = side / 2.0;
        for (int y = 0; y < side; y++)
        {
            for (int x = 0; x < side; x++)
            {
                int inside = 0;
                for (int j = 0; j < Samples; j++)
                {
                    double dy = y + ((j + 0.5) / Samples) - middle;
                    for (int i = 0; i < Samples; i++)
                    {
                        double dx = x + ((i + 0.5) / Samples) - middle;
                        double d = (dx * dx) + (dy * dy);
                        if (d <= outer * outer && d >= inner * inner)
                        {
                            inside++;
                        }
                    }
                }

                int at = (y * side) + x;
                coverage[at] = Math.Max(coverage[at], inside / (double)(Samples * Samples));
            }
        }
    }
}
