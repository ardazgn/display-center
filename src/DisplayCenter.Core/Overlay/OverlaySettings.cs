namespace DisplayCenter.Core.Overlay;

// The first member of each enum is what a name this version does not know falls back to.
public enum CrosshairShape
{
    Cross,
    Dot,
    T,
    Circle,
    CircleDot,
}

public enum OverlayAnchor
{
    TopLeft,
    Top,
    TopRight,
    Left,
    Center,
    Right,
    BottomLeft,
    Bottom,
    BottomRight,
}

/// <summary>
/// Where a panel such as the timer goes. Offsets are physical pixels, to the right and down. A null monitor
/// means the primary one.
/// </summary>
public sealed record OverlayPlacement
{
    public const int MaximumOffset = 4000;

    public OverlayAnchor Anchor { get; init; } = OverlayAnchor.Top;

    public int OffsetX { get; init; }

    public int OffsetY { get; init; }

    public string? Monitor { get; init; }

    public OverlayPlacement Normalized() => this with
    {
        Anchor = Enum.IsDefined(Anchor) ? Anchor : OverlayAnchor.Top,
        OffsetX = Math.Clamp(OffsetX, -MaximumOffset, MaximumOffset),
        OffsetY = Math.Clamp(OffsetY, -MaximumOffset, MaximumOffset),
        Monitor = string.IsNullOrWhiteSpace(Monitor) ? null : Monitor,
    };
}

/// <summary>The crosshair. All lengths are physical pixels.</summary>
public sealed record CrosshairSettings
{
    public const int MinimumSize = 1;
    public const int MaximumSize = 200;
    public const int MinimumThickness = 1;
    public const int MaximumThickness = 20;
    public const int MaximumGap = 100;
    public const int MinimumOutline = 1;
    public const int MaximumOutline = 5;
    public const int MinimumOpacity = 10;
    public const int MaximumOffset = 500;

    public bool Enabled { get; init; }

    public CrosshairShape Shape { get; init; } = CrosshairShape.Cross;

    public string Color { get; init; } = OverlayColor.Green.ToString();

    /// <summary>The length of one arm of a cross or T; the diameter of a dot or circle.</summary>
    public int Size { get; init; } = 8;

    /// <summary>The width of the arms or of the ring. Even values sit exactly on an even sized screen.</summary>
    public int Thickness { get; init; } = 2;

    /// <summary>Free pixels between the middle square and each arm of a cross or T.</summary>
    public int Gap { get; init; } = 4;

    public bool Outline { get; init; } = true;

    public int OutlineThickness { get; init; } = 1;

    /// <summary>Percent.</summary>
    public int Opacity { get; init; } = 100;

    /// <summary>Null for the primary monitor.</summary>
    public string? Monitor { get; init; }

    public int OffsetX { get; init; }

    public int OffsetY { get; init; }

    public CrosshairSettings Normalized() => this with
    {
        Shape = Enum.IsDefined(Shape) ? Shape : CrosshairShape.Cross,
        Color = OverlayColor.Normalize(Color, OverlayColor.Green),
        Size = Math.Clamp(Size, MinimumSize, MaximumSize),
        Thickness = Math.Clamp(Thickness, MinimumThickness, MaximumThickness),
        Gap = Math.Clamp(Gap, 0, MaximumGap),
        OutlineThickness = Math.Clamp(OutlineThickness, MinimumOutline, MaximumOutline),
        Opacity = Math.Clamp(Opacity, MinimumOpacity, 100),
        Monitor = string.IsNullOrWhiteSpace(Monitor) ? null : Monitor,
        OffsetX = Math.Clamp(OffsetX, -MaximumOffset, MaximumOffset),
        OffsetY = Math.Clamp(OffsetY, -MaximumOffset, MaximumOffset),
    };
}

/// <summary>The on-screen timer. Whether it is running is not stored.</summary>
public sealed record TimerSettings
{
    public const int MinimumSeconds = 1;
    public const int MaximumSeconds = 24 * 60 * 60;
    public const int MinimumTextSize = 12;
    public const int MaximumTextSize = 160;

    private static readonly OverlayColor DefaultEndColor = OverlayColor.Red;

    public bool Visible { get; init; }

    public int DurationSeconds { get; init; } = 5 * 60;

    public bool CountUp { get; init; }

    public bool Sound { get; init; }

    /// <summary>In device independent units, so that it follows the monitor's scale.</summary>
    public int TextSize { get; init; } = 32;

    public string Color { get; init; } = OverlayColor.White.ToString();

    /// <summary>The colour once the time is up.</summary>
    public string EndColor { get; init; } = DefaultEndColor.ToString();

    /// <summary>Percent; the background is black.</summary>
    public int BackgroundOpacity { get; init; } = 60;

    public OverlayPlacement Placement { get; init; } = new();

    public TimerSettings Normalized() => this with
    {
        DurationSeconds = Math.Clamp(DurationSeconds, MinimumSeconds, MaximumSeconds),
        TextSize = Math.Clamp(TextSize, MinimumTextSize, MaximumTextSize),
        Color = OverlayColor.Normalize(Color, OverlayColor.White),
        EndColor = OverlayColor.Normalize(EndColor, DefaultEndColor),
        BackgroundOpacity = Math.Clamp(BackgroundOpacity, 0, 100),
        Placement = (Placement ?? new OverlayPlacement()).Normalized(),
    };
}

/// <summary>The on-screen frame rate counter.</summary>
public sealed record FpsCounterSettings
{
    public const int MinimumTextSize = 12;
    public const int MaximumTextSize = 96;

    public bool Enabled { get; init; }

    public bool ShowFrameTime { get; init; }

    /// <summary>The 1% low.</summary>
    public bool ShowLow { get; init; }

    /// <summary>The word "FPS" before the number.</summary>
    public bool ShowLabel { get; init; } = true;

    /// <summary>Also for programs that do not look full screen.</summary>
    public bool AnyProgram { get; init; }

    /// <summary>In device independent units, so that it follows the monitor's scale.</summary>
    public int TextSize { get; init; } = 20;

    public string Color { get; init; } = OverlayColor.CounterGreen.ToString();

    /// <summary>Percent; the background is black.</summary>
    public int BackgroundOpacity { get; init; } = 40;

    /// <summary>On the monitor of the measured window; otherwise on the one the placement names.</summary>
    public bool FollowGame { get; init; } = true;

    public OverlayPlacement Placement { get; init; } = new() { Anchor = OverlayAnchor.TopLeft };

    public FpsCounterSettings Normalized() => this with
    {
        TextSize = Math.Clamp(TextSize, MinimumTextSize, MaximumTextSize),
        Color = OverlayColor.Normalize(Color, OverlayColor.CounterGreen),
        BackgroundOpacity = Math.Clamp(BackgroundOpacity, 0, 100),
        Placement = (Placement ?? new OverlayPlacement { Anchor = OverlayAnchor.TopLeft }).Normalized(),
    };
}
