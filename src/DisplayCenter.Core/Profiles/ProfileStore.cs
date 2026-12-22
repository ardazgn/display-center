using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DisplayCenter.Core.Sessions;

namespace DisplayCenter.Core.Profiles;

public enum ProfileLoadStatus
{
    Loaded,

    /// <summary>There was no file yet.</summary>
    Missing,

    /// <summary>
    /// The file, or part of it, could not be understood. A copy of it was kept next to it with a ".bak" name.
    /// </summary>
    Recovered,

    /// <summary>
    /// The file exists but cannot be opened or backed up right now. Nothing is written over it; changes retry
    /// the load first and fail if it still cannot be read.
    /// </summary>
    Unreadable,
}

/// <summary>
/// The user's profiles in one JSON file. Every change is saved at once; if saving fails the change is not made
/// and the exception reaches the caller. Names are unique, ignoring case. Thread safe.
/// </summary>
public sealed class ProfileStore
{
    private const int CurrentVersion = 1;
    private const long MaximumLength = 4 * 1024 * 1024;

    private readonly object _gate = new();
    private readonly string _path;
    private List<Profile> _profiles = [];
    private ProfileLoadStatus _status;

    public ProfileStore(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = path;
        Load();
    }

    public ProfileLoadStatus LoadStatus
    {
        get
        {
            lock (_gate)
            {
                return _status;
            }
        }
    }

    /// <summary>Snapshot, in the user's order.</summary>
    public IReadOnlyList<Profile> Profiles
    {
        get
        {
            lock (_gate)
            {
                return [.. _profiles];
            }
        }
    }

    /// <summary>
    /// Appends a profile. A taken name gets a number, a taken id is replaced; the stored profile is returned.
    /// </summary>
    public Profile Add(Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentException.ThrowIfNullOrWhiteSpace(profile.Name);
        lock (_gate)
        {
            EnsureLoaded();
            var added = Clean(profile, _profiles);
            Commit([.. _profiles, added]);
            return added;
        }
    }

    /// <summary>Replaces the contents of the profile with the same id. False if there is none.</summary>
    /// <exception cref="ArgumentException">The new name is empty or belongs to another profile.</exception>
    public bool Update(Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentException.ThrowIfNullOrWhiteSpace(profile.Name);
        lock (_gate)
        {
            EnsureLoaded();
            int index = IndexOf(profile.Id);
            if (index < 0)
            {
                return false;
            }

            if (IsTaken(profile.Name.Trim(), _profiles, profile.Id))
            {
                throw new ArgumentException("Another profile has this name.", nameof(profile));
            }

            var next = _profiles.ToList();
            next[index] = Clean(profile, [.. _profiles.Where(p => p.Id != profile.Id)]);
            Commit(next);
            return true;
        }
    }

    /// <summary>False if the profile does not exist, the name is empty, or another profile has it.</summary>
    public bool Rename(string id, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        lock (_gate)
        {
            EnsureLoaded();
            int index = IndexOf(id);
            string trimmed = name.Trim();
            if (index < 0 || trimmed.Length == 0 || IsTaken(trimmed, _profiles, id))
            {
                return false;
            }

            var next = _profiles.ToList();
            next[index] = next[index] with { Name = trimmed };
            Commit(next);
            return true;
        }
    }

    /// <summary>Moves a profile to a position, clamped to the list. False if it does not exist.</summary>
    public bool Move(string id, int newIndex)
    {
        lock (_gate)
        {
            EnsureLoaded();
            int index = IndexOf(id);
            if (index < 0)
            {
                return false;
            }

            var next = _profiles.ToList();
            var moved = next[index];
            next.RemoveAt(index);
            next.Insert(Math.Clamp(newIndex, 0, next.Count), moved);
            Commit(next);
            return true;
        }
    }

    public bool Delete(string id)
    {
        lock (_gate)
        {
            EnsureLoaded();
            int index = IndexOf(id);
            if (index < 0)
            {
                return false;
            }

            var next = _profiles.ToList();
            next.RemoveAt(index);
            Commit(next);
            return true;
        }
    }

    private int IndexOf(string id) => _profiles.FindIndex(p => p.Id == id);

    private static bool IsTaken(string name, List<Profile> profiles, string? exceptId) =>
        profiles.Any(p => p.Id != exceptId && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Enforces the rules of a stored profile against the others already there.</summary>
    private static Profile Clean(Profile profile, List<Profile> others)
    {
        string wanted = profile.Name.Trim();
        string name = wanted;
        for (int number = 2; IsTaken(name, others, null); number++)
        {
            name = $"{wanted} ({number})";
        }

        bool newId = string.IsNullOrWhiteSpace(profile.Id) || others.Any(p => p.Id == profile.Id);
        return profile with
        {
            Id = newId ? Profile.NewId() : profile.Id,
            Name = name,
            Monitors = [.. profile.Monitors
                .Select(m => m with { Settings = Allowed(m.Settings) })
                .Where(m => m.Settings.Count > 0)],
            AllMonitors = Allowed(profile.AllMonitors),
        };
    }

    // Always a copy, so that a caller cannot change what is stored.
    private static Dictionary<string, uint> Allowed(IReadOnlyDictionary<string, uint> settings) =>
        settings.Where(s => Profile.CanContain(s.Key)).ToDictionary(s => s.Key, s => s.Value);

    private void EnsureLoaded()
    {
        if (_status == ProfileLoadStatus.Unreadable)
        {
            Load();
            if (_status == ProfileLoadStatus.Unreadable)
            {
                throw new IOException($"The profile file cannot be read, so it is left untouched: {_path}");
            }
        }
    }

    private void Load()
    {
        _profiles = [];
        try
        {
            var info = new FileInfo(_path);
            if (!info.Exists)
            {
                _status = ProfileLoadStatus.Missing;
                return;
            }

            if (info.Length > MaximumLength || Parse(File.ReadAllBytes(_path)) is not { } file)
            {
                File.Move(_path, BackupPath());
                _status = ProfileLoadStatus.Recovered;
                return;
            }

            bool lossy = false;
            foreach (var stored in file.Profiles!)
            {
                if (ToProfile(stored, ref lossy) is { } profile)
                {
                    _profiles.Add(Clean(profile, _profiles));
                }
            }

            if (lossy)
            {
                File.Copy(_path, BackupPath());
            }

            _status = lossy ? ProfileLoadStatus.Recovered : ProfileLoadStatus.Loaded;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Not the same as corrupt: the content may be fine, so it must survive.
            _profiles = [];
            _status = ProfileLoadStatus.Unreadable;
        }
    }

    /// <summary>Null if this is not a profile file of a version this build understands.</summary>
    private static ProfileFile? Parse(byte[] content)
    {
        try
        {
            ReadOnlySpan<byte> json = content;
            if (json.StartsWith(Encoding.UTF8.Preamble))
            {
                json = json[Encoding.UTF8.Preamble.Length..];
            }

            var file = JsonSerializer.Deserialize(json, ProfileJson.Default.ProfileFile);
            return file is { Version: CurrentVersion, Profiles: not null } ? file : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static Profile? ToProfile(StoredProfile? stored, ref bool lossy)
    {
        if (stored is null || string.IsNullOrWhiteSpace(stored.Name))
        {
            lossy = true;
            return null;
        }

        var monitors = new List<MonitorProfile>();
        foreach (var monitor in stored.Monitors ?? [])
        {
            if (monitor is { Model: { Length: > 0 } model, Instance: { Length: > 0 } instance, Settings: { } settings })
            {
                monitors.Add(new MonitorProfile(new MonitorId(model, instance), monitor.Name ?? model, settings));
            }
            else
            {
                lossy = true;
            }
        }

        return new Profile
        {
            Id = stored.Id ?? "",
            Name = stored.Name,
            Monitors = monitors,
            AllMonitors = stored.AllMonitors ?? [],
        };
    }

    private string BackupPath()
    {
        string path = _path + ".bak";
        for (int number = 2; File.Exists(path); number++)
        {
            path = $"{_path}.{number}.bak";
        }

        return path;
    }

    private void Commit(List<Profile> profiles)
    {
        var file = new ProfileFile(
            CurrentVersion,
            [.. profiles.Select(p => new StoredProfile(
                p.Id,
                p.Name,
                [.. p.Monitors.Select(m => new StoredMonitor(
                    m.Id.Model, m.Id.Instance, m.Name, m.Settings.ToDictionary()))],
                p.AllMonitors.ToDictionary()))]);

        // Write beside the target and rename over it, so that a crash never leaves half a file.
        string temporary = $"{_path}.{Guid.NewGuid():N}.tmp";
        try
        {
            if (Path.GetDirectoryName(_path) is { Length: > 0 } directory)
            {
                Directory.CreateDirectory(directory);
            }

            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                JsonSerializer.Serialize(stream, file, ProfileJson.Default.ProfileFile);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporary, _path, overwrite: true);
        }
        finally
        {
            // Gone already if the rename succeeded.
            File.Delete(temporary);
        }

        _profiles = profiles;
        _status = ProfileLoadStatus.Loaded;
    }
}

internal sealed record ProfileFile(int Version, List<StoredProfile?>? Profiles);

internal sealed record StoredProfile(
    string? Id, string? Name, List<StoredMonitor?>? Monitors, Dictionary<string, uint>? AllMonitors);

internal sealed record StoredMonitor(string? Model, string? Instance, string? Name, Dictionary<string, uint>? Settings);

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ProfileFile))]
internal sealed partial class ProfileJson : JsonSerializerContext;
