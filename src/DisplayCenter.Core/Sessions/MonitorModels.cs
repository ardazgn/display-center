using DisplayCenter.Core.Features;
using DisplayCenter.Core.Safety;
using DisplayCenter.Core.Timing;

namespace DisplayCenter.Core.Sessions;

/// <summary>Stable identity of a monitor.</summary>
/// <param name="Model">EDID manufacturer and product code, for example "AUS27EA".</param>
/// <param name="Instance">Distinguishes monitors of the same model (serial number or device path).</param>
public sealed record MonitorId(string Model, string Instance)
{
    public bool IsAsus => Model.StartsWith("AUS", StringComparison.OrdinalIgnoreCase);
}

public enum FeatureState
{
    /// <summary>Never read successfully.</summary>
    Unknown,

    /// <summary>Matches the monitor as far as it can be known.</summary>
    Confirmed,

    /// <summary>Requested by the user, not yet verified.</summary>
    Pending,

    /// <summary>The last read or write failed; the value is the last confirmed one.</summary>
    Failed,

    /// <summary>Unavailable in the monitor's current mode.</summary>
    Locked,
}

/// <summary>Immutable snapshot of one setting.</summary>
/// <param name="Value">For byte-field features this is the low byte only. Null if never confirmed.</param>
/// <param name="Maximum">
/// Meaningful for range features: the highest writable value, which can be below what the monitor reports
/// (see <see cref="AllowedValues"/>). <paramref name="Value"/> can exceed it, as some monitors report that.
/// </param>
/// <param name="IsVerified">
/// False for a manufacturer-specific feature nobody has checked on this model. Show it only as experimental.
/// </param>
public sealed record FeatureValue(
    FeatureDefinition Definition,
    IReadOnlyList<EnumOption> Options,
    FeatureState State,
    uint? Value,
    uint? Maximum,
    bool IsVerified)
{
    public string Id => Definition.Id;

    /// <summary>
    /// For range features on monitors that accept only certain values: those values, ascending. Empty when
    /// every value from 0 to <see cref="Maximum"/> is accepted.
    /// </summary>
    public IReadOnlyList<uint> AllowedValues { get; init; } = [];

    /// <summary>
    /// What <see cref="MonitorSession.SetAsync"/> would write for a requested value: clamped and snapped for
    /// range features, unchanged otherwise.
    /// </summary>
    public uint Coerce(uint requested) =>
        Definition.Kind == FeatureKind.Range && Maximum is { } maximum and > 0
            ? RangeValues.Coerce(requested, maximum, AllowedValues)
            : requested;
}

public enum SetOutcome
{
    /// <summary>Written and confirmed by reading it back.</summary>
    Applied,

    /// <summary>Written; this setting cannot be verified (input source).</summary>
    Sent,

    /// <summary>Recorded only, because of dry run.</summary>
    DryRun,

    /// <summary>The write or its verification failed.</summary>
    Failed,

    /// <summary>The setting is locked in the current mode.</summary>
    Locked,

    /// <summary>Nothing was written: call again with confirmation.</summary>
    NeedsConfirmation,

    /// <summary>Nothing was written: the value is not one the feature accepts, or the policy forbids it.</summary>
    Refused,

    /// <summary>Nothing was written: the monitor does not offer the feature, or it has not been read yet.</summary>
    NotSupported,

    /// <summary>
    /// Nothing was written: the feature is not verified on this model and
    /// <see cref="MonitorSessionOptions.AllowUnverified"/> is off.
    /// </summary>
    Unverified,
}

public sealed class FeatureValueChangedEventArgs(string featureId) : EventArgs
{
    /// <summary>Read the latest snapshot with <see cref="MonitorSession.GetFeature"/>.</summary>
    public string FeatureId { get; } = featureId;
}

public sealed record MonitorSessionOptions
{
    public ResilienceOptions Resilience { get; init; } = new();

    public WriteGuardOptions Guard { get; init; } = new();

    public IClock Clock { get; init; } = SystemClock.Instance;

    /// <summary>A previously saved capabilities string; skips the slow and fragile read.</summary>
    public string? CachedCapabilities { get; init; }

    /// <summary>
    /// Read the capabilities string from the monitor even though one is cached; the cached one is used only if
    /// that fails. For a scan the user asked for.
    /// </summary>
    public bool RereadCapabilities { get; init; }

    public TimeSpan VerifyDelay { get; init; } = TimeSpan.FromMilliseconds(100);

    public int VerifyAttempts { get; init; } = 2;

    public TimeSpan ModeVerifyDelay { get; init; } = TimeSpan.FromMilliseconds(500);

    public int ModeVerifyAttempts { get; init; } = 5;

    public TimeSpan ShutdownTimeout { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>Allow writing manufacturer-specific features nobody has verified on the model ("experimental").</summary>
    public bool AllowUnverified { get; init; }

    /// <summary>Offer no manufacturer-specific features at all, whatever the model claims to be.</summary>
    public bool StandardFeaturesOnly { get; init; }
}
