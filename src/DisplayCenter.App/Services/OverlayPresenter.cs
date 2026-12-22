using DisplayCenter.App.ViewModels;
using DisplayCenter.Core.Overlay;

namespace DisplayCenter.App.Services;

/// <summary>One overlay window.</summary>
internal interface IOverlaySurface : IDisposable
{
    /// <summary>Puts the picture with its top left corner at a point of the desktop, in physical pixels.</summary>
    void Show(PixelImage image, int x, int y);

    void KeepOnTop();
}

/// <summary>
/// One thing drawn over the screen: a window while there is something to show and none otherwise, redrawn only
/// when what it shows or where it goes has changed.
/// </summary>
internal sealed class OverlaySlot(Func<IOverlaySurface> create) : IDisposable
{
    private IOverlaySurface? _surface;
    private object? _shown;

    public bool IsOpen => _surface is not null;

    /// <param name="key">Everything the picture and its place depend on, comparable by value.</param>
    public void Show(object key, Func<(PixelImage Image, int X, int Y)> draw)
    {
        if (_surface is not null && key.Equals(_shown))
        {
            return;
        }

        _surface ??= create();
        var (image, x, y) = draw();
        _surface.Show(image, x, y);
        _shown = key;
    }

    public void KeepOnTop() => _surface?.KeepOnTop();

    public void Dispose()
    {
        _surface?.Dispose();
        _surface = null;
        _shown = null;
    }
}

/// <summary>Keeps the overlay windows in step with the screen tools. UI thread.</summary>
internal sealed class OverlayPresenter : IDisposable
{
    private static readonly TimeSpan TopmostInterval = TimeSpan.FromSeconds(5);

    private readonly ScreenToolsViewModel _tools;
    private readonly Func<TimerLook, double, PixelImage> _drawTimer;
    private readonly ITickScheduler _topmost;
    private readonly OverlaySlot _crosshair;
    private readonly OverlaySlot _timer;

    public OverlayPresenter(
        ScreenToolsViewModel tools,
        Func<IOverlaySurface> create,
        Func<TimerLook, double, PixelImage> drawTimer,
        ITickScheduler topmost)
    {
        _tools = tools;
        _drawTimer = drawTimer;
        _topmost = topmost;
        _crosshair = new OverlaySlot(create);
        _timer = new OverlaySlot(create);
        _tools.Changed += OnChanged;
        Update();
    }

    public void Dispose()
    {
        _tools.Changed -= OnChanged;
        _topmost.Cancel();
        _crosshair.Dispose();
        _timer.Dispose();
    }

    private void OnChanged(object? sender, EventArgs e) => Update();

    private void Update()
    {
        bool wasOpen = _crosshair.IsOpen || _timer.IsOpen;
        UpdateCrosshair();
        UpdateTimer();
        bool open = _crosshair.IsOpen || _timer.IsOpen;
        if (open && !wasOpen)
        {
            _topmost.Schedule(TopmostInterval, Raise);
        }
        else if (!open)
        {
            _topmost.Cancel();
        }
    }

    /// <summary>Another topmost window may have come in front since.</summary>
    private void Raise()
    {
        _crosshair.KeepOnTop();
        _timer.KeepOnTop();
        _topmost.Schedule(TopmostInterval, Raise);
    }

    private void UpdateCrosshair()
    {
        var settings = _tools.Crosshair.Settings;
        var screen = settings.Enabled ? OverlayGeometry.Resolve(_tools.Screens, settings.Monitor) : null;
        if (screen is null)
        {
            _crosshair.Dispose();
            return;
        }

        _crosshair.Show((settings, screen, _tools.ScreensVersion), () =>
        {
            var image = CrosshairRenderer.Render(settings);
            var (x, y) = OverlayGeometry.Center(
                screen.Bounds, image.Width, image.Height, settings.OffsetX, settings.OffsetY);
            return (image, x, y);
        });
    }

    private void UpdateTimer()
    {
        var settings = _tools.Timer.Settings;
        var screen = settings.Visible ? OverlayGeometry.Resolve(_tools.Screens, settings.Placement.Monitor) : null;
        if (screen is null)
        {
            _timer.Dispose();
            return;
        }

        var look = _tools.Timer.Look;
        _timer.Show((look, settings.Placement, screen, _tools.ScreensVersion), () =>
        {
            var image = _drawTimer(look, screen.Scale);
            var (x, y) = OverlayGeometry.Place(screen, image.Width, image.Height, settings.Placement);
            return (image, x, y);
        });
    }
}
