using DisplayCenter.App.Localization;
using DisplayCenter.App.Services;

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
    public static Localizer Text => Localizer.Instance;
}
