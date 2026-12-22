using System.Collections;
using System.Globalization;
using System.Text.RegularExpressions;
using DisplayCenter.App.Localization;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Settings;

namespace DisplayCenter.App.Tests;

public sealed partial class LocalizationTests
{
    private static Dictionary<string, string> Strings(string culture)
    {
        var set = Localizer.Resources.GetResourceSet(
            culture.Length == 0 ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(culture),
            createIfNotExists: true,
            tryParents: false);
        Assert.NotNull(set);
        return set.Cast<DictionaryEntry>().ToDictionary(e => (string)e.Key, e => (string)e.Value!);
    }

    [Fact]
    public void English_and_Turkish_have_the_same_keys_and_placeholders()
    {
        var english = Strings("");
        var turkish = Strings("tr");

        Assert.Equal(english.Keys.Order(), turkish.Keys.Order());
        foreach (var (key, value) in english)
        {
            Assert.False(string.IsNullOrWhiteSpace(turkish[key]), key);
            Assert.Equal(Placeholders(value), Placeholders(turkish[key]));
        }
    }

    [Fact]
    public void Every_feature_and_option_of_the_catalog_has_a_string()
    {
        var english = Strings("");

        var missing = FeatureCatalog.All
            .SelectMany(f => f.KnownOptions.Select(o => "Option." + o.Key).Prepend("Feature." + f.Id))
            .Where(key => !english.ContainsKey(key))
            .ToList();

        Assert.Empty(missing);
    }

    [Theory]
    [InlineData("tr-TR", "tr-TR")]
    [InlineData("en-GB", "en-US")]
    [InlineData("de-DE", "en-US")]
    public void Automatic_language_is_Turkish_only_on_a_Turkish_system(string system, string expected) =>
        Assert.Equal(expected, Localizer.CultureFor(LanguageChoice.Auto, CultureInfo.GetCultureInfo(system)).Name);

    private static string Placeholders(string value) =>
        string.Join(",", Placeholder().Matches(value).Select(m => m.Value).Order());

    [GeneratedRegex(@"\{\d+\}")]
    private static partial Regex Placeholder();
}
