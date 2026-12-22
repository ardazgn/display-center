namespace DisplayCenter.App.Interop;

internal readonly record struct PixelPoint(int X, int Y);

internal readonly record struct PixelSize(int Width, int Height);

internal readonly record struct PixelRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;

    public int Height => Bottom - Top;
}

internal sealed record ScreenArea(PixelRect Bounds, PixelRect Work, double Scale);

internal enum TaskbarEdge
{
    Left,
    Top,
    Right,
    Bottom,
}

/// <summary>Where the quick panel goes: in the corner next to the taskbar, like the Windows panels.</summary>
internal static class FlyoutPlacement
{
    private const int MarginDips = 12;
    private const int HiddenTaskbarDips = 48;

    public static TaskbarEdge Edge(ScreenArea screen, PixelPoint anchor)
    {
        var (bounds, work) = (screen.Bounds, screen.Work);
        (TaskbarEdge Edge, int Reserved)[] sides =
        [
            (TaskbarEdge.Bottom, bounds.Bottom - work.Bottom),
            (TaskbarEdge.Right, bounds.Right - work.Right),
            (TaskbarEdge.Top, work.Top - bounds.Top),
            (TaskbarEdge.Left, work.Left - bounds.Left),
        ];
        var largest = sides.MaxBy(s => s.Reserved);
        if (largest.Reserved > 0)
        {
            return largest.Edge;
        }

        // An auto-hidden taskbar reserves nothing: take the edge the tray icon was clicked at.
        (TaskbarEdge Edge, int Distance)[] distances =
        [
            (TaskbarEdge.Bottom, bounds.Bottom - anchor.Y),
            (TaskbarEdge.Right, bounds.Right - anchor.X),
            (TaskbarEdge.Top, anchor.Y - bounds.Top),
            (TaskbarEdge.Left, anchor.X - bounds.Left),
        ];
        return distances.MinBy(d => d.Distance).Edge;
    }

    /// <summary>Top left corner of the panel in physical pixels.</summary>
    public static PixelPoint Place(ScreenArea screen, PixelPoint anchor, PixelSize size)
    {
        var (bounds, work) = (screen.Bounds, screen.Work);
        int margin = (int)Math.Round(MarginDips * screen.Scale);
        var edge = Edge(screen, anchor);

        if (work == bounds)
        {
            int hidden = (int)Math.Round(HiddenTaskbarDips * screen.Scale);
            work = edge switch
            {
                TaskbarEdge.Bottom => work with { Bottom = work.Bottom - hidden },
                TaskbarEdge.Top => work with { Top = work.Top + hidden },
                TaskbarEdge.Left => work with { Left = work.Left + hidden },
                _ => work with { Right = work.Right - hidden },
            };
        }

        int x = edge == TaskbarEdge.Left ? work.Left + margin : work.Right - size.Width - margin;
        int y = edge == TaskbarEdge.Top ? work.Top + margin : work.Bottom - size.Height - margin;
        return new PixelPoint(
            Math.Max(x, work.Left),
            Math.Max(y, work.Top));
    }
}
