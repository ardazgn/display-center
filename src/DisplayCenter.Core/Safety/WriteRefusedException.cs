namespace DisplayCenter.Core.Safety;

/// <summary>
/// The write policy blocked a write before it reached the monitor. Deliberately not a
/// <see cref="Ddc.DdcException"/>, so that it is never retried.
/// </summary>
public sealed class WriteRefusedException : InvalidOperationException
{
    public WriteRefusedException()
    {
    }

    public WriteRefusedException(string message)
        : base(message)
    {
    }

    public WriteRefusedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public WriteRefusedException(byte code, uint value, WriteDecision decision)
        : base(decision == WriteDecision.NeedsConfirmation
            ? $"Writing 0x{value:X} to VCP 0x{code:X2} needs explicit confirmation."
            : $"Writing 0x{value:X} to VCP 0x{code:X2} is forbidden.")
    {
        Code = code;
        Value = value;
        Decision = decision;
    }

    public byte Code { get; }

    public uint Value { get; }

    public WriteDecision Decision { get; }
}
