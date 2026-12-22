namespace DisplayCenter.Core.Safety;

public enum WriteOutcome
{
    Written,

    /// <summary>Dry run: the write passed the policy and was recorded, but not sent.</summary>
    DryRun,
}

public sealed record DryRunWrite(byte Code, uint Value);

public sealed record WriteGuardOptions
{
    /// <summary>Environment variable that turns dry run on when set to 1.</summary>
    public const string DryRunVariable = "DISPLAYCENTER_DRY_RUN";

    public bool DryRun { get; init; }

    /// <summary>Called for every write suppressed by dry run.</summary>
    public Action<DryRunWrite>? DryRunLog { get; init; }

    public static WriteGuardOptions FromEnvironment(Action<DryRunWrite>? log = null) => new()
    {
        DryRun = Environment.GetEnvironmentVariable(DryRunVariable) == "1",
        DryRunLog = log,
    };
}
