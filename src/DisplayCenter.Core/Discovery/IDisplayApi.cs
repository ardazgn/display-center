using DisplayCenter.Core.Ddc;

namespace DisplayCenter.Core.Discovery;

/// <summary>
/// The operating system calls discovery needs. Implementations report a monitor that disappeared as an empty
/// or partial result, not as an exception.
/// </summary>
internal interface IDisplayApi
{
    IReadOnlyList<DisplayScreen> QueryScreens();

    IReadOnlyList<DisplayTarget> QueryTargets();

    /// <summary>Opens every physical monitor of a screen. The caller owns, and must dispose, all of them.</summary>
    IReadOnlyList<IDdcChannel> OpenPhysicalMonitors(DisplayScreen screen);
}
