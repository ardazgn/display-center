using System.Globalization;
using DisplayCenter.Core.Overlay;

namespace DisplayCenter.Core.Frames;

/// <summary>The line the on-screen counter shows.</summary>
public static class CounterText
{
    /// <summary>A space as wide as a digit.</summary>
    private const char FigureSpace = '\u2007';

    /// <summary>
    /// Whole frames per second, the frame time with one decimal and the whole 1% low, padded so that numbers of
    /// different lengths take the same room.
    /// </summary>
    /// <param name="frames">A snapshot with data.</param>
    /// <param name="settings">Which parts to show.</param>
    /// <param name="culture">For the decimal separator.</param>
    /// <param name="lowFormat">The 1% low with its name, such as "1% low {0}".</param>
    public static string Format(
        FrameSnapshot frames, FpsCounterSettings settings, CultureInfo culture, string lowFormat)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(culture);
        return Line(
            Whole(frames.Fps, culture),
            (frames.FrameTimeMs ?? 0).ToString("0.0", culture),
            Whole(frames.OnePercentLowFps, culture),
            settings,
            culture,
            lowFormat);
    }

    /// <summary>The widest line with these parts that is to be expected, for a panel that does not change size.</summary>
    public static string Widest(FpsCounterSettings settings, CultureInfo culture, string lowFormat)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(culture);
        return Line("000", 0.0.ToString("00.0", culture), "000", settings, culture, lowFormat);
    }

    /// <summary>A dash until there are enough frames for the number.</summary>
    private static string Whole(double? value, CultureInfo culture) =>
        value is { } v ? Math.Round(v, MidpointRounding.AwayFromZero).ToString("0", culture) : "–";

    private static string Line(
        string fps, string frameTime, string low, FpsCounterSettings settings, CultureInfo culture, string lowFormat)
    {
        string line = (settings.ShowLabel ? "FPS " : "") + fps.PadLeft(3, FigureSpace);
        string gap = new(FigureSpace, 2);
        if (settings.ShowFrameTime)
        {
            line += gap + frameTime.PadLeft(4, FigureSpace) + " ms";
        }

        if (settings.ShowLow)
        {
            line += gap + string.Format(culture, lowFormat, low.PadLeft(3, FigureSpace));
        }

        return line;
    }
}
