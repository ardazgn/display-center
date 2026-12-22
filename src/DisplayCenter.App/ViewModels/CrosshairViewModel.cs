using CommunityToolkit.Mvvm.ComponentModel;
using DisplayCenter.Core.Hotkeys;
using DisplayCenter.Core.Overlay;
using Limits = DisplayCenter.Core.Overlay.CrosshairSettings;

namespace DisplayCenter.App.ViewModels;

/// <summary>The crosshair card.</summary>
internal sealed class CrosshairViewModel : ObservableObject
{
    private const string Card = "Tools.Crosshair";

    private readonly ViewModelContext _context;
    private PixelImage? _preview;

    public CrosshairViewModel(
        ViewModelContext context, ShortcutsViewModel shortcuts, Func<IReadOnlyList<OverlayScreen>> screens)
    {
        _context = context;
        Shortcuts = [shortcuts.RowFor(HotkeyAction.ToggleCrosshair)];
        Shape = new ChoiceSettingViewModel(
            Card,
            "Tools.Shape",
            () => [.. Enum.GetValues<CrosshairShape>().Select(s => ViewModelContext.Text[$"Tools.Shape.{s}"])],
            () => (int)Settings.Shape,
            i => Change(s => s with { Shape = (CrosshairShape)i }));
        Color = new ColorSettingViewModel(
            Card, "Tools.Color", () => Settings.Color, c => Change(s => s with { Color = c }));
        Size = new SliderSettingViewModel(
            Card, "Tools.Size", Limits.MinimumSize, Limits.MaximumSize,
            () => Settings.Size, v => Change(s => s with { Size = v }));
        Thickness = new SliderSettingViewModel(
            Card, "Tools.Thickness", Limits.MinimumThickness, Limits.MaximumThickness,
            () => Settings.Thickness, v => Change(s => s with { Thickness = v }),
            () => Settings.Shape != CrosshairShape.Dot);
        Gap = new SliderSettingViewModel(
            Card, "Tools.Gap", 0, Limits.MaximumGap,
            () => Settings.Gap, v => Change(s => s with { Gap = v }),
            () => Settings.Shape is CrosshairShape.Cross or CrosshairShape.T);
        Outline = new ToggleSettingViewModel(
            Card, "Tools.Outline", () => Settings.Outline, on => Change(s => s with { Outline = on }));
        OutlineThickness = new SliderSettingViewModel(
            Card, "Tools.OutlineThickness", Limits.MinimumOutline, Limits.MaximumOutline,
            () => Settings.OutlineThickness, v => Change(s => s with { OutlineThickness = v }),
            () => Settings.Outline);
        Opacity = new SliderSettingViewModel(
            Card, "Tools.Opacity", Limits.MinimumOpacity, 100,
            () => Settings.Opacity, v => Change(s => s with { Opacity = v }));
        Monitor = MonitorChoice.Create(
            Card, screens, () => Settings.Monitor, m => Change(s => s with { Monitor = m }));
        OffsetX = new NumberSettingViewModel(
            Card, "Tools.OffsetX", -Limits.MaximumOffset, Limits.MaximumOffset,
            () => Settings.OffsetX, v => Change(s => s with { OffsetX = v }));
        OffsetY = new NumberSettingViewModel(
            Card, "Tools.OffsetY", -Limits.MaximumOffset, Limits.MaximumOffset,
            () => Settings.OffsetY, v => Change(s => s with { OffsetY = v }));
    }

    public event EventHandler? Changed;

    public Limits Settings => _context.Settings.Current.Crosshair;

    public bool IsOn => Settings.Enabled;

    /// <summary>The picture itself, as it goes on the screen.</summary>
    public PixelImage Preview => _preview ??= CrosshairRenderer.Render(Settings);

    public ChoiceSettingViewModel Shape { get; }

    public ColorSettingViewModel Color { get; }

    public SliderSettingViewModel Size { get; }

    public SliderSettingViewModel Thickness { get; }

    public SliderSettingViewModel Gap { get; }

    public ToggleSettingViewModel Outline { get; }

    public SliderSettingViewModel OutlineThickness { get; }

    public SliderSettingViewModel Opacity { get; }

    public ChoiceSettingViewModel Monitor { get; }

    public NumberSettingViewModel OffsetX { get; }

    public NumberSettingViewModel OffsetY { get; }

    public IReadOnlyList<ShortcutRowViewModel> Shortcuts { get; }

    public void SetOn(bool on) => Change(s => s with { Enabled = on });

    public void Toggle() => SetOn(!IsOn);

    public void Refresh()
    {
        _preview = null;
        SettingRowViewModel[] rows =
        [
            Shape, Color, Size, Thickness, Gap, Outline, OutlineThickness, Opacity, Monitor, OffsetX, OffsetY,
        ];
        foreach (var row in rows)
        {
            row.Refresh();
        }

        OnPropertyChanged(string.Empty);
    }

    private void Change(Func<Limits, Limits> change)
    {
        _context.Settings.Update(s => s with { Crosshair = change(s.Crosshair) });
        Refresh();
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
