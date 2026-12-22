namespace DisplayCenter.Core.Timing;

/// <summary>Time as seen by the DDC threads; replaced by a virtual clock in tests.</summary>
public interface IClock
{
    long GetTimestamp();

    TimeSpan GetElapsedTime(long startingTimestamp);

    /// <summary>Blocks the calling thread. Returns false if cancelled before the time passed.</summary>
    bool Delay(TimeSpan duration, CancellationToken cancellationToken = default);
}

public sealed class SystemClock : IClock
{
    public static SystemClock Instance { get; } = new();

    public long GetTimestamp() => TimeProvider.System.GetTimestamp();

    public TimeSpan GetElapsedTime(long startingTimestamp) => TimeProvider.System.GetElapsedTime(startingTimestamp);

    public bool Delay(TimeSpan duration, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return false;
        }

        if (duration <= TimeSpan.Zero)
        {
            return true;
        }

        if (cancellationToken.CanBeCanceled)
        {
            return !cancellationToken.WaitHandle.WaitOne(duration);
        }

        Thread.Sleep(duration);
        return true;
    }
}
