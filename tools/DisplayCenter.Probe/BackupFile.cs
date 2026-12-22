using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DisplayCenter.Core.Sessions;

namespace DisplayCenter.Probe;

public sealed record BackupSetting(byte Code, uint Value, uint Maximum);

/// <param name="Model">EDID model.</param>
/// <param name="Key">Hash of the monitor's identity, so that no serial number ends up in the file.</param>
public sealed record BackupMonitor(string Model, string Key, IReadOnlyList<BackupSetting> Settings)
{
    public static string KeyOf(MonitorId id)
    {
        ArgumentNullException.ThrowIfNull(id);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(id.Model + "\n" + id.Instance));
        return Convert.ToHexString(hash, 0, 8);
    }
}

public sealed record BackupFile(IReadOnlyList<BackupMonitor> Monitors)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, Json));

    /// <exception cref="InvalidDataException">The file is not a backup.</exception>
    public static BackupFile Load(string path)
    {
        try
        {
            var file = JsonSerializer.Deserialize<BackupFile>(File.ReadAllText(path), Json);
            return file?.Monitors is { } monitors && monitors.All(m => m?.Settings is not null)
                ? file
                : throw new InvalidDataException("The file is not a backup.");
        }
        catch (JsonException e)
        {
            throw new InvalidDataException("The file is not a backup.", e);
        }
    }
}
