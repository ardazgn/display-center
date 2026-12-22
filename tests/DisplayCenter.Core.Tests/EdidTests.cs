using System.Text;
using DisplayCenter.Core.Discovery;

namespace DisplayCenter.Core.Tests;

/// <summary>All EDID blocks here are synthetic.</summary>
public class EdidTests
{
    [Fact]
    public void Model_name_and_text_serial_are_read()
    {
        var edid = Edid.Parse(Block(serialNumber: 77, serialText: "TEST-0001", name: "VG27VQM"))!;

        Assert.Equal("AUS27EA", edid.Model);
        Assert.Equal("VG27VQM", edid.Name);
        Assert.Equal("TEST-0001", edid.Serial); // preferred over the numeric one
        Assert.Equal(77u, edid.NumericSerial);
    }

    [Fact]
    public void The_numeric_serial_is_used_without_a_text_one() =>
        Assert.Equal("77", Edid.Parse(Block(serialNumber: 77))!.Serial);

    [Fact]
    public void A_zero_serial_and_a_blank_descriptor_mean_none() =>
        Assert.Null(Edid.Parse(Block(serialNumber: 0, serialText: "   "))!.Serial);

    [Fact]
    public void A_text_of_full_length_needs_no_terminator() =>
        Assert.Equal("ABCDEFGHIJKLM", Edid.Parse(Block(serialText: "ABCDEFGHIJKLM"))!.Serial);

    [Fact]
    public void Junk_is_rejected()
    {
        Assert.Null(Edid.Parse([]));
        Assert.Null(Edid.Parse(new byte[128]));
        Assert.Null(Edid.Parse(Block().AsSpan(0, 127)));

        var badLetters = Block();
        badLetters[8] = badLetters[9] = 0;
        Assert.Null(Edid.Parse(badLetters));
    }

    [Theory]
    [InlineData(@"\\?\DISPLAY#AUS27EA#5&1&0&UID1#{e6f07b5f-0000}", @"SYSTEM\CurrentControlSet\Enum\DISPLAY\AUS27EA\5&1&0&UID1\Device Parameters")]
    [InlineData(@"\\?\DISPLAY#AUS27EA", null)]
    [InlineData(@"\\?\USB#A#B#{g}", null)]
    [InlineData(@"\\?\DISPLAY#..\..\x#B#{g}", null)]
    [InlineData("", null)]
    public void The_registry_key_follows_from_the_device_path(string devicePath, string? expected) =>
        Assert.Equal(expected, WindowsDisplayApi.EdidRegistryKey(devicePath));

    /// <summary>A minimal block for an "AUS" product 0x27EA.</summary>
    internal static byte[] Block(uint serialNumber = 0, string? serialText = null, string? name = null)
    {
        var data = new byte[128];
        new byte[] { 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0x06, 0xB3, 0xEA, 0x27 }.CopyTo(data, 0);
        BitConverter.TryWriteBytes(data.AsSpan(12), serialNumber);
        data[54] = 1; // a detailed timing, not a descriptor
        Descriptor(data, 72, 0xFF, serialText);
        Descriptor(data, 90, 0xFC, name);
        return data;
    }

    private static void Descriptor(byte[] data, int offset, byte tag, string? text)
    {
        if (text is null)
        {
            return;
        }

        data[offset + 3] = tag;
        var body = data.AsSpan(offset + 5, 13);
        body.Fill((byte)' ');
        int length = Encoding.ASCII.GetBytes(text, body);
        if (length < 13)
        {
            body[length] = 0x0A;
        }
    }
}
