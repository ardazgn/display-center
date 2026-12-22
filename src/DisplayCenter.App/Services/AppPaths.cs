using System.IO;

namespace DisplayCenter.App.Services;

/// <summary>Where the application keeps its files.</summary>
internal sealed record AppPaths(string Root)
{
    public string Settings => Path.Combine(Root, "settings.json");

    public string Profiles => Path.Combine(Root, "profiles.json");

    public string Schedule => Path.Combine(Root, "schedule.json");

    public string Capabilities => Path.Combine(Root, "caps");

    public string Log => Path.Combine(Root, "log.txt");

    public static AppPaths Real() =>
        new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DisplayCenter"));

    /// <summary>Demo mode never touches the real settings, cache or log.</summary>
    public static AppPaths Demo() => new(Path.Combine(Path.GetTempPath(), "DisplayCenter-demo"));
}
