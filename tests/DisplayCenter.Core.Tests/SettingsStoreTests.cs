using DisplayCenter.Core.Hotkeys;
using DisplayCenter.Core.Settings;

namespace DisplayCenter.Core.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "dc-settings-" + Guid.NewGuid().ToString("N"));

    private string File_ => Path.Combine(_directory, "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private SettingsStore Store(string? json = null)
    {
        if (json is not null)
        {
            Directory.CreateDirectory(_directory);
            File.WriteAllText(File_, json);
        }

        return new SettingsStore(File_);
    }

    [Fact]
    public void Missing_file_gives_defaults_and_creates_nothing()
    {
        var settings = Store().Load();

        Assert.Equal(LanguageChoice.Auto, settings.Language);
        Assert.Equal(ThemeChoice.Auto, settings.Theme);
        Assert.False(settings.LinkedBrightness);
        Assert.Equal(10, settings.BrightnessStep);
        Assert.False(settings.ShowExperimental);
        Assert.Empty(settings.BrightnessOffsets);
        Assert.False(Directory.Exists(_directory));
    }

    [Fact]
    public void Saved_settings_load_again_and_no_temporary_file_remains()
    {
        var store = Store();
        var saved = new AppSettings
        {
            Language = LanguageChoice.Tr,
            Theme = ThemeChoice.Dark,
            LinkedBrightness = true,
            BrightnessOffsets = new Dictionary<string, int> { ["AUS2420|x"] = -10 },
            BrightnessStep = 5,
            ShowExperimental = true,
            ShowHud = false,
            StartupProfile = "night",
            SelectedProfile = "day",
            Hotkeys = [new HotkeyEntry("brightness-up", "Ctrl+Alt+F9"), new HotkeyEntry("next-profile", null)],
        };

        Assert.True(store.Save(saved));
        var loaded = store.Load();

        Assert.Equal(saved with { BrightnessOffsets = loaded.BrightnessOffsets, Hotkeys = loaded.Hotkeys }, loaded);
        Assert.Equal(saved.Hotkeys, loaded.Hotkeys);
        Assert.Equal(-10, loaded.BrightnessOffsets["AUS2420|x"]);
        Assert.Equal([File_], Directory.GetFiles(_directory));
        Assert.Contains("\"language\": \"tr\"", File.ReadAllText(File_), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{ "startupProfile": "" }""")]
    [InlineData("""{ "startupProfile": "  " }""")]
    [InlineData("""{ "language": "tr" }""")]
    public void No_or_a_blank_startup_profile_means_none(string content) =>
        Assert.Null(Store(content).Load().StartupProfile);

    [Theory]
    [InlineData("""{ "selectedProfile": "" }""")]
    [InlineData("""{ "selectedProfile": "  " }""")]
    [InlineData("""{ "startupProfile": "night" }""")]
    public void No_or_a_blank_selected_profile_means_none(string content) =>
        Assert.Null(Store(content).Load().SelectedProfile);

    [Theory]
    [InlineData("{ not json")]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("""{ "brightnessStep": "ten" }""")]
    public void Corrupt_file_is_kept_as_backup_and_defaults_are_used(string content)
    {
        var store = Store(content);

        var settings = store.Load();

        Assert.Equal(10, settings.BrightnessStep);
        Assert.False(File.Exists(File_));
        Assert.Equal(content, File.ReadAllText(store.BackupPath));
    }

    [Fact]
    public void Unknown_and_missing_properties_and_unknown_names_are_tolerated()
    {
        var store = Store("""{ "theme": "sepia", "language": 7, "linkedBrightness": true, "future": [1] }""");

        var settings = store.Load();

        Assert.Equal(ThemeChoice.Auto, settings.Theme);
        Assert.Equal(LanguageChoice.Auto, settings.Language);
        Assert.True(settings.LinkedBrightness);
        Assert.True(File.Exists(File_));
    }

    [Fact]
    public void Values_out_of_range_are_clamped()
    {
        var settings = Store("""{ "brightnessStep": 0, "brightnessOffsets": { "a": 500 } }""").Load();

        Assert.Equal(1, settings.BrightnessStep);
        Assert.Equal(100, settings.BrightnessOffsets["a"]);
    }

    [Fact]
    public void Null_offsets_become_empty()
    {
        Assert.Empty(Store("""{ "brightnessOffsets": null }""").Load().BrightnessOffsets);
    }
}
