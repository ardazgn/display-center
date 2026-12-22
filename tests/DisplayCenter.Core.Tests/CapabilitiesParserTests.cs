using DisplayCenter.Core.Capabilities;
using DisplayCenter.Core.Features;

namespace DisplayCenter.Core.Tests;

public class CapabilitiesParserTests
{
    [Fact]
    public void Parses_the_PG32UCWM_string()
    {
        var caps = CapabilitiesParser.Parse(Samples.Pg32Ucwm);

        Assert.Equal("PG32UCWM", caps.Model);
        Assert.Equal("2.2", caps.MccsVersion);
        Assert.Equal(Samples.Pg32Ucwm, caps.Raw);
        Assert.Equal([0x0F, 0x11, 0x12, 0x1A], Values(caps, Vcp.InputSource));
        Assert.Equal([0x5000, 0x6400, 0x7800, 0x8C00, 0xA000], Values(caps, Vcp.Gamma));
        Assert.Equal([0x089F], Values(caps, Vcp.AsusToggles1));
        Assert.Empty(caps.Codes[Vcp.Brightness]);
        Assert.Contains((byte)0xFF, caps.Codes.Keys);
        // cmds() lists commands, not VCP codes.
        Assert.DoesNotContain((byte)0x03, caps.Codes.Keys);
    }

    [Fact]
    public void Parses_an_office_monitor_string()
    {
        var caps = CapabilitiesParser.Parse(Samples.Office);

        Assert.Equal("P2419H", caps.Model);
        Assert.Equal("2.1", caps.MccsVersion);
        Assert.Equal([0x05, 0x06, 0x08, 0x0B], Values(caps, Vcp.ColorPreset));
        Assert.Equal([0x0F, 0x11], Values(caps, Vcp.InputSource));
        Assert.DoesNotContain(Vcp.AudioVolume, caps.Codes.Keys);
    }

    [Theory]
    [InlineData("(vcp(10 12 60(0F 11)")]                          // closing parens missing
    [InlineData("vcp(101260(0F11))")]                             // no spaces, no outer parens
    [InlineData("(VCP(10 12 60(0f 11))MCCS_VER(2.0))")]           // case
    [InlineData("(vcp(10 12 60(0F 11)))\0\0\0")]                  // NUL padding
    [InlineData("))) ((vcp(10 zz 12 @@ 60(0F 11 qq(5))) junk(((")] // junk and stray parens
    [InlineData("(prot(monitor)type(lcd)model(X vcp(10 12 60(0F 11))")] // ')' missing in the middle
    [InlineData("(vcp(10 12 60(0F)60(11)))")]                     // repeated code
    public void Tolerates_malformed_strings(string raw)
    {
        var caps = CapabilitiesParser.Parse(raw);

        Assert.Equal([Vcp.Brightness, Vcp.Contrast, Vcp.InputSource], caps.Codes.Keys.Order());
        Assert.Equal([0x0F, 0x11], Values(caps, Vcp.InputSource));
    }

    [Fact]
    public void Keeps_two_byte_values_together()
    {
        var caps = CapabilitiesParser.Parse("vcp(ED(0500 0A00 01) 14(0506))");

        Assert.Equal([0x0500, 0x0A00, 0x01], Values(caps, 0xED));
        Assert.Equal([0x05, 0x06], Values(caps, Vcp.ColorPreset)); // known single-byte code
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("garbage")]
    [InlineData("()()((")]
    [InlineData("vcp")]
    public void Yields_nothing_for_useless_input(string? raw)
    {
        var caps = CapabilitiesParser.Parse(raw);

        Assert.Empty(caps.Codes);
        Assert.Null(caps.Model);
    }

    [Fact]
    public void Survives_very_deep_nesting()
    {
        var caps = CapabilitiesParser.Parse(new string('(', 200_000) + "vcp(10)");

        Assert.Contains(Vcp.Brightness, caps.Codes.Keys);
    }

    [Fact]
    public void Never_throws_on_random_input()
    {
        const string Alphabet = "()()  0123456789ABCDEFvcpmodel_\0x";
        var random = new Random(1234);
        for (int i = 0; i < 5000; i++)
        {
            var chars = Enumerable.Range(0, random.Next(80)).Select(_ => Alphabet[random.Next(Alphabet.Length)]);
            CapabilitiesParser.Parse("vcp(" + string.Concat(chars));
        }
    }

    private static IEnumerable<int> Values(MonitorCapabilities caps, byte code) => caps.Codes[code].Select(v => (int)v);
}
