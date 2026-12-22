using System.Diagnostics.CodeAnalysis;

namespace DisplayCenter.Core.Ddc;

/// <summary>Reply to a VCP read.</summary>
public readonly record struct VcpReply(uint Current, uint Maximum);

/// <summary>
/// A connection to one monitor. Implementations are not required to be thread safe; calls for a monitor
/// are serialized by its worker. Failures are reported as <see cref="DdcException"/>.
/// </summary>
[SuppressMessage("Naming", "CA1716", Justification = "Get and Set are the DDC/CI terms; C# is the only consumer.")]
public interface IDdcChannel : IDisposable
{
    VcpReply Get(byte code);

    void Set(byte code, uint value);

    string GetCapabilities();
}
