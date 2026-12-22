using DisplayCenter.Core.Capabilities;
using DisplayCenter.Core.Ddc;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Sessions;

namespace DisplayCenter.Probe;

public enum ReadStatus
{
    Ok,
    Unsupported,
    Error,
}

/// <summary>The outcome of reading one VCP code.</summary>
public sealed record CodeReading(byte Code, ReadStatus Status, uint Current = 0, uint Maximum = 0, string? Error = null)
{
    /// <summary>Every advertised code plus every code the catalog knows, in order.</summary>
    public static IReadOnlyList<byte> CodesToRead(MonitorCapabilities? capabilities) =>
    [
        .. FeatureCatalog.All.Select(f => f.Code)
            .Concat(capabilities?.Codes.Keys ?? [])
            .Distinct()
            .Order(),
    ];

    public static CodeReading Read(ResilientChannel channel, byte code)
    {
        ArgumentNullException.ThrowIfNull(channel);
        try
        {
            var reply = channel.Get(code);
            return new CodeReading(code, ReadStatus.Ok, reply.Current, reply.Maximum);
        }
        catch (VcpNotSupportedException)
        {
            return new CodeReading(code, ReadStatus.Unsupported);
        }
        catch (DdcException e)
        {
            // The outer message only says that all attempts failed; the cause carries the error code.
            return new CodeReading(code, ReadStatus.Error, Error: (e.InnerException ?? e).Message);
        }
    }

    /// <summary>A name for a code: the catalog id, the MCCS name, or nothing.</summary>
    public static string Name(byte code, MonitorId monitor)
    {
        ArgumentNullException.ThrowIfNull(monitor);
        var definition = FeatureCatalog.All.FirstOrDefault(f => f.Code == code && (!f.IsAsus || monitor.IsAsus));
        if (definition is null)
        {
            return Vcp.StandardName(code) ?? "";
        }

        return VerifiedFeatures.IsVerified(monitor.Model, definition) ? definition.Id : definition.Id + " (unverified)";
    }
}
