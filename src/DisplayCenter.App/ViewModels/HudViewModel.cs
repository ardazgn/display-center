namespace DisplayCenter.App.ViewModels;

/// <summary>A monitor's brightness on the on-screen confirmation.</summary>
internal sealed record HudLine(string Name, int Percent);

/// <summary>What the on-screen confirmation says after a hotkey.</summary>
internal sealed record HudViewModel(string Title, IReadOnlyList<HudLine> Lines, string? Detail = null)
{
    public bool HasDetail => Detail is not null;
}

internal interface IHud
{
    void Show(HudViewModel content);
}
