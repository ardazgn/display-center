namespace DisplayCenter.Core.Ddc;

/// <summary>A DDC/CI transaction failed. These are often transient and may be retried.</summary>
public class DdcException : Exception
{
    public DdcException()
    {
    }

    public DdcException(string message)
        : base(message)
    {
    }

    public DdcException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }

    public DdcException(string message, int nativeErrorCode)
        : base(nativeErrorCode == 0 ? message : $"{message} (error 0x{nativeErrorCode:X8})")
    {
        NativeErrorCode = nativeErrorCode;
    }

    /// <summary>The Win32 error code, or 0 if the failure did not come from Windows.</summary>
    public int NativeErrorCode { get; }
}
