using System.Security;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DisplayCenter.Core.Overlay;

namespace DisplayCenter.Core.Settings;

/// <summary>
/// Keeps <see cref="AppSettings"/> in a JSON file. Loading never fails: a missing or unreadable file gives the
/// defaults, and a corrupt one is first set aside as ".bak".
/// </summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters =
        {
            new LenientEnumConverter<LanguageChoice>(), new LenientEnumConverter<ThemeChoice>(),
            new LenientEnumConverter<CrosshairShape>(), new LenientEnumConverter<OverlayAnchor>(),
        },
    };

    private readonly string _path;

    public SettingsStore(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = path;
    }

    public string BackupPath => _path + ".bak";

    public AppSettings Load()
    {
        string json;
        try
        {
            if (!File.Exists(_path))
            {
                return new AppSettings();
            }

            json = File.ReadAllText(_path, Encoding.UTF8);
        }
        catch (Exception e) when (IsFileError(e))
        {
            return new AppSettings();
        }

        try
        {
            if (JsonSerializer.Deserialize<AppSettings>(json, Options) is { } settings)
            {
                return settings.Normalized();
            }
        }
        catch (JsonException)
        {
            // Set aside below.
        }

        KeepBadFile();
        return new AppSettings();
    }

    /// <summary>Replaces the file as a whole. Returns false if it could not be written.</summary>
    public bool Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        string temporary = $"{_path}.{Guid.NewGuid():N}.tmp";
        try
        {
            if (Path.GetDirectoryName(Path.GetFullPath(_path)) is { } directory)
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(temporary, JsonSerializer.Serialize(settings.Normalized(), Options), new UTF8Encoding(false));
            File.Move(temporary, _path, overwrite: true);
            return true;
        }
        catch (Exception e) when (IsFileError(e))
        {
            TryDelete(temporary);
            return false;
        }
    }

    private void KeepBadFile()
    {
        try
        {
            File.Move(_path, BackupPath, overwrite: true);
        }
        catch (Exception e) when (IsFileError(e))
        {
            // Defaults are used either way.
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (IsFileError(e))
        {
            // A leftover temporary file is harmless.
        }
    }

    private static bool IsFileError(Exception e) =>
        e is IOException or UnauthorizedAccessException or SecurityException or NotSupportedException or ArgumentException;

    /// <summary>A name this version does not know falls back to the default instead of spoiling the file.</summary>
    private sealed class LenientEnumConverter<T> : JsonConverter<T>
        where T : struct, Enum
    {
        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String)
            {
                return Enum.TryParse(reader.GetString(), ignoreCase: true, out T value) && Enum.IsDefined(value)
                    ? value
                    : default;
            }

            reader.Skip();
            return default;
        }

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.ToString().ToLowerInvariant());
    }
}
