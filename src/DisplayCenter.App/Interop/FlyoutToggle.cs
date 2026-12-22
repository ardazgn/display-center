namespace DisplayCenter.App.Interop;

/// <summary>
/// Makes a click on the tray icon close an open panel instead of reopening it. Pressing on the taskbar already
/// takes the focus away and closes the panel, so what counts is whether it was open just before the press.
/// </summary>
internal sealed class FlyoutToggle(Func<long> milliseconds)
{
    private const int JustClosedMilliseconds = 250;

    private long? _closedAt;
    private bool _wasOpen;

    public void Pressed(bool isOpen) =>
        _wasOpen = isOpen || (_closedAt is { } at && milliseconds() - at < JustClosedMilliseconds);

    public void Closed() => _closedAt = milliseconds();

    /// <summary>True if this click should open the panel.</summary>
    public bool Released()
    {
        bool open = !_wasOpen;
        _wasOpen = false;
        return open;
    }
}
