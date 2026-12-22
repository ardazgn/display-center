using DisplayCenter.Core.Sessions;

namespace DisplayCenter.Core.Profiles;

public enum SettingResult
{
    /// <summary>Written, and still in place when everything had been applied.</summary>
    Applied,

    /// <summary>The monitor was already set like this; nothing was written.</summary>
    AlreadySet,

    /// <summary>The monitor did not take the value, or could not be read.</summary>
    Failed,

    /// <summary>Unavailable in the monitor's current mode.</summary>
    Locked,

    /// <summary>The monitor does not have the setting or does not offer the value.</summary>
    NotSupported,

    MonitorAbsent,

    /// <summary>Not written: an unverified feature, and the session does not allow those.</summary>
    Unverified,

    /// <summary>
    /// Not written because a picture mode could not be set: the monitor keeps settings per mode, so writing
    /// would have changed the settings of the wrong one.
    /// </summary>
    Skipped,

    /// <summary>Another profile was applied, or the caller gave up, before this setting was reached.</summary>
    Cancelled,

    /// <summary>Dry run: recorded only.</summary>
    DryRun,
}

public sealed record SettingReport(string FeatureId, uint Requested, SettingResult Result);

public sealed record MonitorReport(MonitorId Id, string Name, IReadOnlyList<SettingReport> Settings);

/// <summary>What happened to every setting of an applied profile.</summary>
public sealed record ProfileReport(string ProfileId, IReadOnlyList<MonitorReport> Monitors)
{
    /// <summary>Everything on the connected monitors is as the profile says.</summary>
    public bool Succeeded => Monitors.SelectMany(m => m.Settings).All(s => s.Result
        is SettingResult.Applied or SettingResult.AlreadySet or SettingResult.DryRun or SettingResult.MonitorAbsent);
}
