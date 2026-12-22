using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using DisplayCenter.Core.Frames;
using DisplayCenter.Core.Native;

namespace DisplayCenter.Core.Tests;

public sealed class PresentDecoderTests
{
    private const uint Test = 0x1;

    [Theory]
    [InlineData(4)]
    [InlineData(8)]
    public void A_present_is_read_for_both_pointer_sizes(int pointerSize)
    {
        ulong swapChain = pointerSize == 8 ? 0x1234_5678_9ABC_DEF0UL : 0x9ABC_DEF0UL;

        Assert.True(Decode(PresentDecoder.DxgiProvider, 42, pointerSize, swapChain, 0, out var present));
        Assert.Equal(new FramePresent(5, swapChain, FrameApi.Dxgi, 123), present);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(8)]
    public void The_overlay_present_and_Direct3D_9_are_presents_too(int pointerSize)
    {
        Assert.True(Decode(PresentDecoder.DxgiProvider, 55, pointerSize, 1, 0, out var overlay));
        Assert.Equal(FrameApi.Dxgi, overlay.Api);
        Assert.True(Decode(PresentDecoder.Direct3D9Provider, 1, pointerSize, 2, 0, out var direct3D9));
        Assert.Equal((FrameApi.Direct3D9, 2ul), (direct3D9.Api, direct3D9.SwapChain));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(8)]
    public void A_DXGI_test_present_is_ignored(int pointerSize)
    {
        Assert.False(Decode(PresentDecoder.DxgiProvider, 42, pointerSize, 1, Test, out _));
        Assert.False(Decode(PresentDecoder.DxgiProvider, 55, pointerSize, 1, Test | 0x8, out _));

        // For Direct3D 9 the same bit is "do not wait".
        Assert.True(Decode(PresentDecoder.Direct3D9Provider, 1, pointerSize, 1, Test, out _));
    }

    [Fact]
    public void Other_events_are_ignored()
    {
        Assert.False(Decode(PresentDecoder.DxgiProvider, 43, 8, 1, 0, out _));
        Assert.False(Decode(PresentDecoder.DxgiProvider, 1, 8, 1, 0, out _));
        Assert.False(Decode(PresentDecoder.Direct3D9Provider, 42, 8, 1, 0, out _));
        Assert.False(Decode(Guid.NewGuid(), 42, 8, 1, 0, out _));
    }

    [Fact]
    public void A_short_payload_is_ignored()
    {
        var e = new EtwEvent
        {
            Provider = PresentDecoder.DxgiProvider,
            Id = 42,
            ProcessId = 5,
            Timestamp = 1,
            PointerSize = 8,
            Payload = new byte[11],
        };

        Assert.False(PresentDecoder.TryDecode(e, out _));
    }

    /// <summary>The sizes and offsets the trace API expects of a 64-bit process.</summary>
    [Fact]
    public void Native_structures_have_the_Windows_layout()
    {
        Assert.Equal(120, Unsafe.SizeOf<EventTraceProperties>());
        Assert.Equal(16, Unsafe.SizeOf<EventFilterDescriptor>());
        Assert.Equal(48, Unsafe.SizeOf<EnableTraceParameters>());
        Assert.Equal(32, Marshal.OffsetOf<EnableTraceParameters>(nameof(EnableTraceParameters.Filters)));
        Assert.Equal(448, Unsafe.SizeOf<EventTraceLogFile>());
        Assert.Equal(112, Unsafe.SizeOf<EventRecord>());
        Assert.Equal(116, Marshal.OffsetOf<EventTraceProperties>(nameof(EventTraceProperties.LoggerNameOffset)));
    }

    private static bool Decode(Guid provider, ushort id, int pointerSize, ulong swapChain, uint flags, out FramePresent present)
    {
        // Pointer, Flags, then the fields that are not read.
        var payload = new byte[pointerSize + 16];
        if (pointerSize == 8)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(payload, swapChain);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(payload, (uint)swapChain);
        }

        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(pointerSize), flags);
        var e = new EtwEvent
        {
            Provider = provider,
            Id = id,
            ProcessId = 5,
            Timestamp = 123,
            PointerSize = pointerSize,
            Payload = payload,
        };
        return PresentDecoder.TryDecode(e, out present);
    }
}
