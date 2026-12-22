using DisplayCenter.App.Localization;
using DisplayCenter.App.Services;
using DisplayCenter.Core.Timing;

namespace DisplayCenter.App.ViewModels;

/// <summary>Puts text on the clipboard.</summary>
internal interface IClipboard
{
    bool SetText(string text);
}

/// <summary>What view models need from the rest of the application.</summary>
internal sealed record ViewModelContext(
    MonitorService Monitors,
    SettingsService Settings,
    IUiDispatcher Ui,
    IProcessProbe Processes,
    IClipboard Clipboard,
    Log Log)
{
    /// <summary>For telling a burst of hotkey presses from a later one.</summary>
    public IClock Clock { get; init; } = SystemClock.Instance;

    public static Localizer Text => Localizer.Instance;
}
