namespace DisplayCenter.Core.Ddc;

/// <summary>
/// The monitor answered and said it does not have this VCP code. Unlike other failures this is definitive:
/// it is never retried and does not mean the monitor is unreachable.
/// </summary>
public sealed class VcpNotSupportedException : DdcException
{
    public VcpNotSupportedException()
    {
    }

    public VcpNotSupportedException(string message)
        : base(message)
    {
    }

    public VcpNotSupportedException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }

    public VcpNotSupportedException(byte code, int nativeErrorCode = 0)
        : base($"VCP 0x{code:X2} is not supported by the monitor.", nativeErrorCode) => Code = code;

    public byte Code { get; }
}
