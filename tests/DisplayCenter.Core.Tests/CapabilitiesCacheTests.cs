using DisplayCenter.Core.Capabilities;

namespace DisplayCenter.Core.Tests;

public sealed class CapabilitiesCacheTests : IDisposable
{
    private const string Raw = "(vcp(10 12))";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "dc-cache-" + Guid.NewGuid().ToString("N"));
    private readonly CapabilitiesCache _cache;

    public CapabilitiesCacheTests() => _cache = new CapabilitiesCache(_directory);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void A_saved_string_is_loaded_again_and_can_be_replaced()
    {
        Assert.Null(_cache.TryLoad("AUS27EA"));

        Assert.True(_cache.Save("AUS27EA", Raw));
        Assert.True(_cache.Save("AUS27EA", "(vcp(10))"));

        Assert.Equal("(vcp(10))", _cache.TryLoad("AUS27EA"));
        Assert.Equal(["AUS27EA.txt"], Directory.GetFiles(_directory).Select(Path.GetFileName));
    }

    [Fact]
    public void Corrupt_oversized_or_useless_content_is_ignored()
    {
        Directory.CreateDirectory(_directory);
        string file = Path.Combine(_directory, "AUS27EA.txt");

        File.WriteAllBytes(file, [0, 1, 2, 0xFF]);
        Assert.Null(_cache.TryLoad("AUS27EA"));

        File.WriteAllText(file, Raw + new string(' ', 70_000));
        Assert.Null(_cache.TryLoad("AUS27EA"));

        Assert.False(_cache.Save("AUS27EA", "garbage"));
    }

    [Fact]
    public void Failures_are_reported_and_not_thrown()
    {
        // The directory to use is a file.
        File.WriteAllText(_directory, "");
        try
        {
            Assert.False(_cache.Save("AUS27EA", Raw));
            Assert.Null(_cache.TryLoad("AUS27EA"));
        }
        finally
        {
            File.Delete(_directory);
        }
    }

    [Theory]
    [InlineData("AUS27EA", "AUS27EA.txt")]
    [InlineData(@"..\..\evil", "______evil.txt")]
    [InlineData("a/b:c*?", "a_b_c__.txt")]
    [InlineData("con", "_con.txt")]
    [InlineData("COM1", "_COM1.txt")]
    [InlineData("", null)]
    public void File_names_are_sanitized(string model, string? expected) =>
        Assert.Equal(expected, CapabilitiesCache.FileName(model));
}
