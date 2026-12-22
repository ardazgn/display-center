namespace DisplayCenter.App.ViewModels;

/// <summary>What a panel with a line of text shows. Equal looks need no redrawing.</summary>
/// <param name="Widest">If given, the panel is at least as wide as this, so that it keeps its size.</param>
internal sealed record PanelLook(
    string Text, string Color, int BackgroundOpacity, int TextSize, string? Widest = null);
