using DisplayCenter.App.Localization;
using DisplayCenter.App.Services;
using DisplayCenter.Core.Overlay;

namespace DisplayCenter.App.ViewModels;

/// <summary>The "Screen tools" page: what the app itself draws on the screen.</summary>
internal sealed class ScreenToolsViewModel : IDisposable
{
    private readonly IScreenSource _source;

    public ScreenToolsViewModel(ViewModelContext context, ShortcutsViewModel shortcuts, OverlayServices services)
    {
        _source = services.Screens;
        Screens = _source.Read();
        Crosshair = new CrosshairViewModel(context, shortcuts, () => Screens);
        Timer = new TimerViewModel(context, shortcuts, () => Screens, services);
        Fps = new FpsCounterViewModel(context, shortcuts, () => Screens, services.Frames);
        Fps.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
        Crosshair.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
        Timer.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
        Localizer.Instance.LanguageChanged += (_, _) =>
        {
            Crosshair.Refresh();
            Timer.Refresh();
            Fps.Refresh();
            Changed?.Invoke(this, EventArgs.Empty);
        };
    }

    /// <summary>Something an overlay shows, or where it goes, may have changed.</summary>
    public event EventHandler? Changed;

    public CrosshairViewModel Crosshair { get; }

    public TimerViewModel Timer { get; }

    public FpsCounterViewModel Fps { get; }

    public IReadOnlyList<OverlayScreen> Screens { get; private set; }

    /// <summary>Goes up with every look at the monitors, so that overlays are put in place again.</summary>
    public int ScreensVersion { get; private set; }

    /// <summary>
    /// Call when monitors, resolutions, scaling or the layout may have changed, and after sleep: Windows may
    /// have moved the windows, and the timer's next tick may be long overdue.
    /// </summary>
    public void RefreshScreens()
    {
        Screens = _source.Read();
        ScreensVersion++;
        Crosshair.Refresh();
        Timer.Update();
        Fps.Refresh();
    }

    public void Dispose() => Fps.Dispose();
}
