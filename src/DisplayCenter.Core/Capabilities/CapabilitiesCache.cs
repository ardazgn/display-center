using System.Security;
using System.Text;

namespace DisplayCenter.Core.Capabilities;

/// <summary>
/// Keeps the capabilities string of each monitor model on disk, because reading it is the slowest and most
/// fragile DDC/CI operation. A cache: every failure just means "not cached".
/// </summary>
public sealed class CapabilitiesCache
{
    private const int MaximumLength = 64 * 1024;
    private const int MaximumNameLength = 64;

    private readonly string _directory;

    public CapabilitiesCache(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        _directory = directory;
    }

    /// <summary>The cached string, or null if there is none or it is unusable.</summary>
    public string? TryLoad(string model)
    {
        if (FilePath(model) is not { } path)
        {
            return null;
        }

        try
        {
            var file = new FileInfo(path);
            if (!file.Exists || file.Length > MaximumLength)
            {
                return null;
            }

            string raw = File.ReadAllText(path, Encoding.UTF8);
            return IsUsable(raw) ? raw : null;
        }
        catch (Exception e) when (IsFileError(e))
        {
            return null;
        }
    }

    /// <summary>Returns false if the string was not saved. A string without any VCP code is not worth keeping.</summary>
    public bool Save(string model, string raw)
    {
        ArgumentNullException.ThrowIfNull(raw);
        if (FilePath(model) is not { } path || raw.Length > MaximumLength || !IsUsable(raw))
        {
            return false;
        }

        // Write beside the target and rename over it, so that a reader never sees half a file.
        string temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            Directory.CreateDirectory(_directory);
            File.WriteAllText(temporary, raw, new UTF8Encoding(false));
            File.Move(temporary, path, overwrite: true);
            return true;
        }
        catch (Exception e) when (IsFileError(e))
        {
            TryDelete(temporary);
            return false;
        }
    }

    /// <summary>Model names come from the hardware, so only harmless characters reach the file system.</summary>
    internal static string? FileName(string? model)
    {
        if (string.IsNullOrWhiteSpace(model))
        {
            return null;
        }

        var name = new string([.. model.Take(MaximumNameLength).Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '_')]);
        bool reserved = name.ToUpperInvariant() is "CON" or "PRN" or "AUX" or "NUL"
            || (name.Length == 4 && char.IsAsciiDigit(name[3])
                && name[..3].ToUpperInvariant() is "COM" or "LPT");
        return (reserved ? "_" : "") + name + ".txt";
    }

    private string? FilePath(string model) =>
        FileName(model) is { } name ? Path.Combine(_directory, name) : null;

    private static bool IsUsable(string raw) => CapabilitiesParser.Parse(raw).Codes.Count > 0;

    private static bool IsFileError(Exception e) =>
        e is IOException or UnauthorizedAccessException or SecurityException or NotSupportedException or ArgumentException;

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
}
