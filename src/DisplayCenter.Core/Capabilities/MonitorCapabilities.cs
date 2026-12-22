namespace DisplayCenter.Core.Capabilities;

/// <summary>What a monitor says about itself in its MCCS capabilities string.</summary>
public sealed record MonitorCapabilities
{
    public string? Model { get; init; }

    public string? MccsVersion { get; init; }

    /// <summary>Advertised VCP codes and their listed values; the list is empty when none are listed.</summary>
    public required IReadOnlyDictionary<byte, IReadOnlyList<ushort>> Codes { get; init; }

    /// <summary>The string exactly as received, suitable for caching.</summary>
    public required string Raw { get; init; }
}
