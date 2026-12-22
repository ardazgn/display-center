using System.Globalization;
using System.IO;
using System.Text;

namespace DisplayCenter.App.Services;

/// <summary>
/// A small size-capped text log. Callers never pass monitor serial numbers or device paths: monitors are
/// named by model. Logging must never make anything else fail.
/// </summary>
internal sealed class Log
{
    private const long MaximumBytes = 256 * 1024;

    private readonly object _gate = new();
    private readonly string? _path;

    public Log(string? path) => _path = path;

    /// <summary>Discards everything; for tests.</summary>
    public static Log None { get; } = new(null);

    public void Info(string message) => Write("INFO ", message);

    public void Warning(string message) => Write("WARN ", message);

    public void Error(string message, Exception exception) => Write("ERROR", $"{message}: {exception}");

    private void Write(string level, string message)
    {
        if (_path is null)
        {
            return;
        }

        string line = string.Create(
            CultureInfo.InvariantCulture,
            $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {level} {message}{Environment.NewLine}");
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                var file = new FileInfo(_path);
                if (file.Exists && file.Length > MaximumBytes)
                {
                    File.Move(_path, _path + ".old", overwrite: true);
                }

                File.AppendAllText(_path, line, Encoding.UTF8);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Nowhere left to report this.
            }
        }
    }
}
