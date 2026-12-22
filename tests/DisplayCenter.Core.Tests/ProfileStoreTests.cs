using System.Text;
using DisplayCenter.Core.Profiles;
using Ids = DisplayCenter.Core.Features.FeatureCatalog.Ids;

namespace DisplayCenter.Core.Tests;

public sealed class ProfileStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"dc-profiles-{Guid.NewGuid():N}");

    private string FilePath => Path.Combine(_directory, "profiles.json");

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void Profiles_survive_a_reload_with_their_order_and_unknown_features()
    {
        var store = new ProfileStore(FilePath);
        Assert.Equal(ProfileLoadStatus.Missing, store.LoadStatus);
        var monitor = new MonitorProfile(
            new("AUS27EA", @"\\?\DISPLAY#x"), "VG27VQM", Values((Ids.Brightness, 30), ("from-the-future", 7)));

        store.Add(New("Day") with { Monitors = [monitor] });
        store.Add(New("Night") with { AllMonitors = Values((Ids.Contrast, 40)) });
        var reloaded = new ProfileStore(FilePath);

        Assert.Equal(ProfileLoadStatus.Loaded, reloaded.LoadStatus);
        Assert.Equal(["Day", "Night"], reloaded.Profiles.Select(p => p.Name));
        Assert.Equal(store.Profiles.Select(p => p.Id), reloaded.Profiles.Select(p => p.Id));
        var stored = Assert.Single(reloaded.Profiles[0].Monitors);
        Assert.Equal((monitor.Id, monitor.Name), (stored.Id, stored.Name));
        Assert.Equal(monitor.Settings, stored.Settings);
        Assert.Equal(40u, reloaded.Profiles[1].AllMonitors[Ids.Contrast]);
        Assert.Contains("\"version\": 1", File.ReadAllText(FilePath));
        Assert.Equal([FilePath], Directory.GetFiles(_directory)); // no temporary files left
    }

    [Fact]
    public void The_input_source_is_never_stored_or_loaded()
    {
        var store = new ProfileStore(FilePath);
        var added = store.Add(New("p") with { AllMonitors = Values((Ids.Input, 0x11), (Ids.Volume, 1)) });

        Assert.Equal([Ids.Volume], added.AllMonitors.Keys);
        Assert.DoesNotContain("input", File.ReadAllText(FilePath));

        Write("""{"version":1,"profiles":[{"id":"a","name":"A","allMonitors":{"input":17,"volume":2}}]}""");
        Assert.Equal([Ids.Volume], Assert.Single(new ProfileStore(FilePath).Profiles).AllMonitors.Keys);
    }

    [Fact]
    public void Names_stay_unique_and_profiles_can_be_edited()
    {
        var store = new ProfileStore(FilePath);
        var first = store.Add(New("Game"));
        var second = store.Add(New(" game "));
        var third = store.Add(New("Film") with { Id = first.Id });

        Assert.Equal(["Game", "game (2)", "Film"], store.Profiles.Select(p => p.Name));
        Assert.Equal(3, store.Profiles.Select(p => p.Id).Distinct().Count());
        Assert.False(store.Rename(second.Id, "GAME"));
        Assert.False(store.Rename(second.Id, "  "));
        Assert.True(store.Rename(first.Id, "game"));
        Assert.True(store.Move(third.Id, -5));
        Assert.True(store.Delete(second.Id));
        Assert.False(store.Delete(second.Id));
        Assert.True(store.Update(third with { AllMonitors = Values((Ids.Volume, 3)) }));
        Assert.Throws<ArgumentException>(() => store.Update(third with { Name = "Game" }));

        var reloaded = new ProfileStore(FilePath).Profiles;
        Assert.Equal(["Film", "game"], reloaded.Select(p => p.Name));
        Assert.Equal(3u, reloaded[0].AllMonitors[Ids.Volume]);
    }

    [Fact]
    public void A_stored_profile_cannot_be_changed_from_outside()
    {
        var store = new ProfileStore(FilePath);
        var values = Values((Ids.Volume, 1));
        store.Add(New("p") with { AllMonitors = values });

        values[Ids.Volume] = 99;

        Assert.Equal(1u, store.Profiles[0].AllMonitors[Ids.Volume]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ not json")]
    [InlineData("null")]
    [InlineData("""{"version":2,"profiles":[]}""")]
    [InlineData("""{"version":1}""")]
    [InlineData("""{"version":1,"profiles":[{"name":"p","allMonitors":{"volume":-1}}]}""")]
    public void A_file_that_cannot_be_understood_is_kept_as_a_backup(string content)
    {
        Write("first bad file");
        _ = new ProfileStore(FilePath);
        Write(content);

        var store = new ProfileStore(FilePath);

        Assert.Equal(ProfileLoadStatus.Recovered, store.LoadStatus);
        Assert.Empty(store.Profiles);
        Assert.Equal("first bad file", File.ReadAllText(FilePath + ".bak"));
        Assert.Equal(content, File.ReadAllText(FilePath + ".2.bak"));
    }

    [Fact]
    public void Broken_entries_are_dropped_after_a_backup_and_the_rest_is_kept()
    {
        Write("""{"version":1,"profiles":[null,{"name":"Ok","monitors":[{"model":"X"}]},{"id":"b"}]}""");

        var store = new ProfileStore(FilePath);

        Assert.Equal(ProfileLoadStatus.Recovered, store.LoadStatus);
        Assert.Equal("Ok", Assert.Single(store.Profiles).Name);
        Assert.True(File.Exists(FilePath + ".bak"));
    }

    [Fact]
    public void A_file_that_is_temporarily_locked_is_never_overwritten()
    {
        new ProfileStore(FilePath).Add(New("Precious"));
        ProfileStore store;
        using (new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            store = new ProfileStore(FilePath);
            Assert.Equal(ProfileLoadStatus.Unreadable, store.LoadStatus);
            Assert.Throws<IOException>(() => store.Add(New("Other")));
        }

        store.Add(New("Other"));

        Assert.Equal(["Precious", "Other"], new ProfileStore(FilePath).Profiles.Select(p => p.Name));
    }

    [Fact]
    public void A_change_that_cannot_be_saved_is_not_made()
    {
        var store = new ProfileStore(FilePath);
        store.Add(New("p"));
        File.SetAttributes(FilePath, FileAttributes.ReadOnly);
        try
        {
            Assert.ThrowsAny<Exception>(() => store.Add(New("q")));
            Assert.Single(store.Profiles);
        }
        finally
        {
            File.SetAttributes(FilePath, FileAttributes.Normal);
        }
    }

    private void Write(string content)
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(FilePath, content, new UTF8Encoding(true));
    }

    private static Profile New(string name) => new() { Id = "", Name = name };

    private static Dictionary<string, uint> Values(params (string Id, uint Value)[] values) =>
        values.ToDictionary(v => v.Id, v => v.Value);
}
