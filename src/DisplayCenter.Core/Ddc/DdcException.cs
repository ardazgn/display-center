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
}
