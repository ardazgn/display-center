using System.Buffers.Binary;

namespace DisplayCenter.Core.Frames;

/// <summary>The parts of an EVENT_RECORD that matter here.</summary>
internal readonly ref struct EtwEvent
{
    public required Guid Provider { get; init; }

    public required ushort Id { get; init; }

    public required int ProcessId { get; init; }

    public required long Timestamp { get; init; }

    /// <summary>4 or 8: the pointer size of the process that wrote the event.</summary>
    public required int PointerSize { get; init; }

    public required ReadOnlySpan<byte> Payload { get; init; }
}

/// <summary>
/// Turns DXGI and Direct3D 9 events into presents. Read from the providers registered on Windows 11
/// build 26300 (Get-WinEvent -ListProvider; wevtutil gp name /ge /gm:true):
///
/// Microsoft-Windows-DXGI {CA11C036-0102-4A2D-A6AD-F03CFED5D3C9}, keywords Objects 0x1, Events 0x2,
/// JournalEntries 0x4. Both events below are version 0, level 0, opcode Start, keywords
/// 0x8000000000000002 (the top bit is the Analytic channel):
///   42 Present: Pointer pIDXGISwapChain, UInt32 Flags, UInt32 SyncInterval, UInt32 DirtyRects,
///      UInt32 ScrollRects
///   55 PresentMultiplaneOverlay: Pointer pIDXGISwapChain, UInt32 Flags, UInt32 SyncInterval,
///      UInt32 NumPlanes, UInt32 LayerMask
/// (Events 178, 854 and 882 are API traces on the Logging channel, with another keyword; not used.)
///
/// Microsoft-Windows-D3D9 {783ACA0A-790E-4D7F-8451-AA850511C6B9}, keyword Events 0x2:
///   1 Present, opcode Start, keywords 0x8000000000000002: Pointer pSwapchain, UInt32 Flags
/// </summary>
internal static class PresentDecoder
{
    public static readonly Guid DxgiProvider = new("ca11c036-0102-4a2d-a6ad-f03cfed5d3c9");
    public static readonly Guid Direct3D9Provider = new("783aca0a-790e-4d7f-8451-aa850511c6b9");

    public const ulong Keywords = 0x8000000000000002;
    public const ushort DxgiPresent = 42;
    public const ushort DxgiPresentMultiplaneOverlay = 55;
    public const ushort Direct3D9Present = 1;

    /// <summary>DXGI_PRESENT_TEST: the call asks whether presenting would work and shows nothing.</summary>
    private const uint PresentTest = 0x1;

    public static bool TryDecode(in EtwEvent e, out FramePresent present)
    {
        present = default;
        FrameApi api;
        if (e.Provider == DxgiProvider && e.Id is DxgiPresent or DxgiPresentMultiplaneOverlay)
        {
            api = FrameApi.Dxgi;
        }
        else if (e.Provider == Direct3D9Provider && e.Id == Direct3D9Present)
        {
            api = FrameApi.Direct3D9;
        }
        else
        {
            return false;
        }

        if (e.PointerSize is not (4 or 8) || e.Payload.Length < e.PointerSize + sizeof(uint))
        {
            return false;
        }

        ulong swapChain = e.PointerSize == 8
            ? BinaryPrimitives.ReadUInt64LittleEndian(e.Payload)
            : BinaryPrimitives.ReadUInt32LittleEndian(e.Payload);
        uint flags = BinaryPrimitives.ReadUInt32LittleEndian(e.Payload[e.PointerSize..]);

        // The same bit means something else to Direct3D 9 (D3DPRESENT_DONOTWAIT).
        if (api == FrameApi.Dxgi && (flags & PresentTest) != 0)
        {
            return false;
        }

        present = new FramePresent(e.ProcessId, swapChain, api, e.Timestamp);
        return true;
    }
}
