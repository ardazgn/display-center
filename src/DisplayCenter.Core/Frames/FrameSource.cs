namespace DisplayCenter.Core.Frames;

/// <summary>The graphics runtime a present went through.</summary>
public enum FrameApi
{
    Dxgi,
    Direct3D9,
}

/// <summary>One frame handed to Windows by a program.</summary>
/// <param name="ProcessId">The presenting process.</param>
/// <param name="SwapChain">Address of the swap chain inside that process; only an identifier.</param>
/// <param name="Api">The runtime that reported it.</param>
/// <param name="Timestamp">When Present was called, in performance counter ticks.</param>
public readonly record struct FramePresent(int ProcessId, ulong SwapChain, FrameApi Api, long Timestamp);

public enum FrameSourceState
{
    Stopped,
    Running,

    /// <summary>The account may not start a trace session; see <see cref="FrameAccess"/>.</summary>
    NoPermission,

    /// <summary>Anything else went wrong; see <see cref="FrameSourceStatus.ErrorCode"/>.</summary>
    Failed,
}

/// <param name="State">What the source is doing.</param>
/// <param name="ErrorCode">
/// The Win32 error for <see cref="FrameSourceState.NoPermission"/> and <see cref="FrameSourceState.Failed"/>, else 0.
/// 183 (already exists) means another instance on this PC is measuring.
/// </param>
public readonly record struct FrameSourceStatus(FrameSourceState State, int ErrorCode = 0);

/// <summary>Reports the frames programs present. Events arrive on the source's own thread.</summary>
public interface IFrameSource : IDisposable
{
    FrameSourceStatus Status { get; }

    /// <summary>Raised for every present of every process, late by up to the flush interval.</summary>
    event Action<FramePresent>? Presented;

    /// <summary>Raised when <see cref="Status"/> changes, possibly on the source's thread.</summary>
    event Action<FrameSourceStatus>? StatusChanged;

    FrameSourceStatus Start();

    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Naming", "CA1716", Justification = "Only used from C#, where Stop is the natural partner of Start.")]
    void Stop();
}
