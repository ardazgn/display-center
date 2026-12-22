using DisplayCenter.Core.Capabilities;
using DisplayCenter.Core.Features;
using Ids = DisplayCenter.Core.Features.FeatureCatalog.Ids;

namespace DisplayCenter.Core.Tests;

public class FeatureCatalogTests
{
    [Fact]
    public void Ids_are_unique_and_all_present()
    {
        var ids = FeatureCatalog.All.Select(f => f.Id).ToList();

        Assert.Equal(20, ids.Count);
        Assert.Equal(ids.Count, ids.Distinct().Count());
    }

    [Fact]
    public void ASUS_features_need_an_ASUS_monitor()
    {
        var caps = CapabilitiesParser.Parse(Samples.Pg32Ucwm);

        var asus = FeatureCatalog.Discover(caps, isAsus: true);
        var other = FeatureCatalog.Discover(caps, isAsus: false);

        Assert.Contains(asus, f => f.Definition.Id == Ids.GameVisual);
        Assert.DoesNotContain(other, f => f.Definition.IsAsus);
        Assert.Equal(asus.Count(f => !f.Definition.IsAsus), other.Count);
    }

    [Fact]
    public void Features_exist_only_if_advertised()
    {
        var office = FeatureCatalog.Discover(CapabilitiesParser.Parse(Samples.Office), isAsus: false);

        Assert.DoesNotContain(office, f => f.Definition.Id is Ids.Volume or Ids.Mute or Ids.Gamma);
        Assert.Contains(office, f => f.Definition.Id == Ids.ColorPreset);
    }

    [Fact]
    public void Unknown_advertised_values_are_still_offered()
    {
        var input = Options("vcp(60(0F 1B))", Ids.Input);

        Assert.Equal([new(0x0F, "input.displayport1"), new(0x1B, "input.unknown")], input);
    }

    [Fact]
    public void An_enum_without_listed_values_offers_nothing() => Assert.Empty(Options("vcp(60)", Ids.Input));

    [Fact]
    public void GameVisual_offers_only_low_byte_modes()
    {
        var modes = Options(Samples.Pg32Ucwm, Ids.GameVisual);

        Assert.Equal([1, 2, 4, 5, 6, 7, 8, 9, 10], modes.Select(o => (int)o.Value));
    }

    [Theory]
    [InlineData(Ids.Brightness)]
    [InlineData(Ids.Volume)]
    [InlineData(Ids.BlueLight)]
    [InlineData(Ids.Elmb)]
    [InlineData(Ids.Crosshair)]
    public void Maximum_zero_locks_ranges_and_ASUS_levels(string id)
    {
        var definition = FeatureCatalog.Get(id);

        Assert.Equal(FeatureAvailability.Locked, FeatureCatalog.Evaluate(definition, 0, 0));
        Assert.Equal(FeatureAvailability.Available, FeatureCatalog.Evaluate(definition, 0, 1));
    }

    [Theory]
    [InlineData(Ids.Input)]
    [InlineData(Ids.ColorPreset)]
    [InlineData(Ids.Mute)]
    [InlineData(Ids.GameVisual)]
    public void Maximum_zero_means_nothing_for_enums_and_switches(string id) =>
        Assert.Equal(FeatureAvailability.Available, FeatureCatalog.Evaluate(FeatureCatalog.Get(id), 1, 0));

    [Fact]
    public void The_0xFE_value_locks_ASUS_features_only()
    {
        Assert.Equal(FeatureAvailability.Locked, FeatureCatalog.Evaluate(FeatureCatalog.Get(Ids.ShadowBoost), 0xFE, 4));
        Assert.Equal(FeatureAvailability.Available, FeatureCatalog.Evaluate(FeatureCatalog.Get(Ids.Brightness), 0xFE, 255));
    }

    [Theory]
    [InlineData("vcp(10(00 64))", 0)] // ends of a range
    [InlineData("vcp(10(32))", 0)]
    [InlineData("vcp(10(00 01))", 2)]
    [InlineData("vcp(10(00 32 64))", 3)]
    public void Only_a_real_set_of_values_restricts_a_range(string capabilities, int allowed)
    {
        var brightness = Assert.Single(
            FeatureCatalog.Discover(CapabilitiesParser.Parse(capabilities), isAsus: false));

        Assert.Equal(allowed, brightness.AllowedValues.Count);
    }

    private static IReadOnlyList<EnumOption> Options(string capabilities, string id) =>
        FeatureCatalog.Discover(CapabilitiesParser.Parse(capabilities), isAsus: true)
            .Single(f => f.Definition.Id == id).Options;
}
