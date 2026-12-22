namespace DisplayCenter.Core.Discovery;

/// <summary>What Windows calls the monitor behind a display, such as "\\.\DISPLAY1".</summary>
/// <param name="DevicePath">Names the monitor and the connector it is on.</param>
public sealed record DisplayName(string GdiName, string DevicePath, string FriendlyName)
{
    /// <summary>The active displays. Reads only.</summary>
    public static IReadOnlyList<DisplayName> ReadAll() =>
        [.. new WindowsDisplayApi().QueryTargets()
            .Select(t => new DisplayName(t.GdiName, t.DevicePath, t.FriendlyName ?? ""))];
}
