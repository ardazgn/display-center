using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace DisplayCenter.Core.Discovery;

/// <summary>The identifying parts of a monitor's EDID block.</summary>
/// <param name="Model">Three-letter manufacturer code and hexadecimal product code, for example "AUS27EA".</param>
/// <param name="TextSerial">Serial number descriptor (tag 0xFF), if present.</param>
/// <param name="NumericSerial">Serial number field of the header; 0 means none.</param>
/// <param name="Name">Monitor name descriptor (tag 0xFC), if present.</param>
public sealed record Edid(string Model, string? TextSerial, uint NumericSerial, string? Name)
{
    private const int BlockLength = 128;
    private const byte SerialTag = 0xFF;
    private const byte NameTag = 0xFC;

    private static ReadOnlySpan<byte> Header => [0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00];

    /// <summary>The serial number to identify the unit by, or null if the EDID carries none.</summary>
    public string? Serial =>
        TextSerial ?? (NumericSerial != 0 ? NumericSerial.ToString(CultureInfo.InvariantCulture) : null);

    /// <summary>Returns null if the data is not an EDID block. The checksum is not enforced.</summary>
    public static Edid? Parse(ReadOnlySpan<byte> data)
    {
        if (data.Length < BlockLength || !data.StartsWith(Header))
        {
            return null;
        }

        ushort manufacturer = BinaryPrimitives.ReadUInt16BigEndian(data[8..]);
        ushort product = BinaryPrimitives.ReadUInt16LittleEndian(data[10..]);
        if (ModelName(manufacturer, product) is not { } model)
        {
            return null;
        }

        string? serial = null;
        string? name = null;
        for (int offset = 54; offset <= 108; offset += 18)
        {
            var descriptor = data.Slice(offset, 18);

            // A display descriptor starts with three zero bytes; anything else is a timing.
            if (descriptor[0] != 0 || descriptor[1] != 0 || descriptor[2] != 0)
            {
                continue;
            }

            if (descriptor[3] == SerialTag)
            {
                serial ??= Text(descriptor[5..]);
            }
            else if (descriptor[3] == NameTag)
            {
                name ??= Text(descriptor[5..]);
            }
        }

        return new Edid(model, serial, BinaryPrimitives.ReadUInt32LittleEndian(data[12..]), name);
    }

    /// <summary>Decodes the manufacturer id (in EDID byte order) and product code.</summary>
    internal static string? ModelName(ushort manufacturer, ushort product)
    {
        Span<char> letters = stackalloc char[3];
        for (int i = 0; i < 3; i++)
        {
            int letter = (manufacturer >> (10 - (5 * i))) & 0x1F;
            if (letter is < 1 or > 26)
            {
                return null;
            }

            letters[i] = (char)('A' + letter - 1);
        }

        return string.Create(CultureInfo.InvariantCulture, $"{letters}{product:X4}");
    }

    private static string? Text(ReadOnlySpan<byte> bytes)
    {
        int end = bytes.IndexOfAny((byte)0x0A, (byte)0x00);
        string text = Encoding.ASCII.GetString(end < 0 ? bytes : bytes[..end]).Trim();
        return text.Length == 0 ? null : text;
    }
}
