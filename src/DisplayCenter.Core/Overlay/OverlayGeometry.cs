namespace DisplayCenter.Core.Overlay;

/// <summary>A rectangle of the desktop in physical pixels.</summary>
public readonly record struct PixelBox(int Left, int Top, int Width, int Height);

/// <summary>One monitor as overlays see it.</summary>
/// <param name="Key">Stays the same while the monitor is on the same connector; stored in settings.</param>
/// <param name="Scale">Windows display scaling, 1 for 100 %.</param>
public sealed record OverlayScreen(string Key, string Name, PixelBox Bounds, double Scale, bool IsPrimary);

public static class OverlayGeometry
{
    /// <summary>Distance of a panel from the screen's edge, in device independent units.</summary>
    public const int EdgeMargin = 16;

    /// <summary>
    /// The chosen monitor, or the primary one while it is not there. The choice itself is kept, so the overlay
    /// goes back when the monitor does. Null only if there is no monitor at all.
    /// </summary>
    public static OverlayScreen? Resolve(IReadOnlyList<OverlayScreen> screens, string? key)
    {
        ArgumentNullException.ThrowIfNull(screens);
        return screens.FirstOrDefault(s => key is not null && s.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
            ?? screens.FirstOrDefault(s => s.IsPrimary)
            ?? (screens.Count > 0 ? screens[0] : null);
    }

    /// <summary>
    /// The top left corner that centres a picture on a monitor. It is exact when the picture and the monitor are
    /// both even or both odd in that direction; otherwise the picture is half a pixel to the left or up, which
    /// is as close as whole pixels allow.
    /// </summary>
    public static (int X, int Y) Center(PixelBox screen, int width, int height, int offsetX = 0, int offsetY = 0) =>
    (
        screen.Left + ((screen.Width - width) >> 1) + offsetX,
        screen.Top + ((screen.Height - height) >> 1) + offsetY
    );

    /// <summary>
    /// The top left corner of a panel at one of the nine places, moved by the offsets but never off the monitor.
    /// </summary>
    public static (int X, int Y) Place(OverlayScreen screen, int width, int height, OverlayPlacement placement)
    {
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(placement);
        var bounds = screen.Bounds;
        int margin = (int)Math.Round(EdgeMargin * screen.Scale);
        var center = Center(bounds, width, height);

        // The enum lists the places row by row, three to a row.
        int column = (int)placement.Anchor % 3;
        int row = (int)placement.Anchor / 3;
        int x = column switch
        {
            0 => bounds.Left + margin,
            1 => center.X,
            _ => bounds.Left + bounds.Width - width - margin,
        };
        int y = row switch
        {
            0 => bounds.Top + margin,
            1 => center.Y,
            _ => bounds.Top + bounds.Height - height - margin,
        };
        return (
            Math.Clamp(x + placement.OffsetX, bounds.Left, bounds.Left + Math.Max(0, bounds.Width - width)),
            Math.Clamp(y + placement.OffsetY, bounds.Top, bounds.Top + Math.Max(0, bounds.Height - height)));
    }
}
