using DisplayCenter.App.Localization;
using DisplayCenter.App.ViewModels;
using DisplayCenter.Core.Hotkeys;

namespace DisplayCenter.App.Services;

/// <summary>Does what a pressed hotkey says and confirms it on screen. UI thread.</summary>
internal sealed class HotkeyRouter(
    MonitorsViewModel monitors,
    ProfilesViewModel profiles,
    ProfileService store,
    SettingsService settings,
    PromptViewModel prompt,
    IHud hud,
    Action togglePanel,
    ScreenToolsViewModel? tools = null)
{
    private static Localizer Text => ViewModelContext.Text;

    public async Task RunAsync(HotkeyAction action)
    {
        switch (action.Kind)
        {
            case HotkeyActionKind.ToggleQuickPanel:
                togglePanel();
                break;
            case HotkeyActionKind.BrightnessUp:
                await StepAsync(1);
                break;
            case HotkeyActionKind.BrightnessDown:
                await StepAsync(-1);
                break;
            case HotkeyActionKind.NextProfile:
                await ApplyAsync(store.Next()?.Id);
                break;
            case HotkeyActionKind.ApplyProfile:
                await ApplyAsync(action.ProfileId);
                break;
            case HotkeyActionKind.SwitchInput:
                SwitchInput(action);
                break;
            case HotkeyActionKind.ToggleCrosshair when tools is not null:
                tools.Crosshair.Toggle();
                Show(Text["Tools.Crosshair"], Text[tools.Crosshair.IsOn ? "Hud.On" : "Hud.Off"]);
                break;
            case HotkeyActionKind.StartPauseTimer when tools is not null:
                tools.Timer.StartPause();
                Show(Text["Tools.Timer"], tools.Timer.StateText);
                break;
            case HotkeyActionKind.ResetTimer when tools is not null:
                tools.Timer.Reset();
                Show(Text["Tools.Timer"], tools.Timer.StateText);
                break;
            case HotkeyActionKind.ToggleTimer when tools is not null:
                tools.Timer.ToggleVisible();
                Show(Text["Tools.Timer"], Text[tools.Timer.IsVisible ? "Hud.On" : "Hud.Off"]);
                break;
            case HotkeyActionKind.ToggleFpsCounter when tools is not null:
                tools.Fps.Toggle();
                Show(Text["Tools.Fps"], Text[tools.Fps.IsOn ? "Hud.On" : "Hud.Off"]);
                break;
        }
    }

    private void Show(string title, string? detail = null, IReadOnlyList<HudLine>? lines = null)
    {
        if (settings.Current.ShowHud)
        {
            hud.Show(new HudViewModel(title, lines ?? [], detail));
        }
    }

    private async Task StepAsync(int direction)
    {
        var now = await monitors.StepBrightnessAsync(direction * settings.Current.BrightnessStep);
        Show(
            Text["Feature.brightness"],
            now.Count == 0 ? Text["Hud.NoBrightness"] : null,
            [.. now.Select(m => new HudLine(m.Monitor.Name, m.Percent))]);
    }

    private async Task ApplyAsync(string? id)
    {
        if (id is null || store.Find(id) is not { } profile)
        {
            Show(Text["Nav.Profiles"], Text["Hud.NoProfile"]);
            return;
        }

        Show(profile.Name, Text["Profiles.Applying"]);
        if (await profiles.ApplyAsync(id) is { } report)
        {
            Show(profile.Name, report.Succeeded ? null : Text["Hud.ProfileIncomplete"]);
        }
    }

    /// <summary>Pressing the keys is not a yes to losing the picture: the question is asked every time.</summary>
    private void SwitchInput(HotkeyAction action)
    {
        var monitor = monitors.Items.FirstOrDefault(m => m.Managed.Id == action.Monitor);
        var input = monitor?.Input;
        var item = input?.Options.FirstOrDefault(o => o.Value == action.Input);
        if (monitor is null || input is not { IsEnabled: true } || item is null)
        {
            Show(Text["Feature.input"], Text["Hud.InputUnavailable"]);
        }
        else if (!input.IsChange(item))
        {
            Show(monitor.Name, item.Label);
        }
        else
        {
            prompt.Choose(input, item);
        }
    }
}
