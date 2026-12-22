using DisplayCenter.Core.Ddc;
using DisplayCenter.Core.Safety;
using DisplayCenter.Core.Timing;

namespace DisplayCenter.Core.Sessions;

public sealed record ResilienceOptions
{
    /// <summary>Minimum pause between the end of one call and the start of the next.</summary>
    public TimeSpan MinimumSpacing { get; init; } = TimeSpan.FromMilliseconds(40);

    /// <summary>Retries after the first attempt, per handle.</summary>
    public int MaxRetries { get; init; } = 3;
}

/// <summary>
/// Paces calls, retries transient failures, and replaces a stale handle once per operation. Every channel obtained
/// from the factory is wrapped in a <see cref="GuardedChannel"/>, so writes cannot bypass the policy.
/// Not thread safe: use it from one thread (the monitor's <see cref="DdcWorker"/>).
/// </summary>
public sealed class ResilientChannel : IDdcChannel
{
    private readonly Func<IDdcChannel?> _connect;
    private readonly bool _asusMonitor;
    private readonly ResilienceOptions _options;
    private readonly WriteGuardOptions _guard;
    private readonly IClock _clock;
    private GuardedChannel? _channel;
    private long? _lastCallEnd;
    private bool _disposed;

    /// <param name="connect">Opens a fresh handle, or returns null if the monitor cannot be found.</param>
    public ResilientChannel(
        Func<IDdcChannel?> connect,
        bool asusMonitor = false,
        ResilienceOptions? options = null,
        WriteGuardOptions? guard = null,
        IClock? clock = null)
    {
        ArgumentNullException.ThrowIfNull(connect);
        _connect = connect;
        _asusMonitor = asusMonitor;
        _options = options ?? new ResilienceOptions();
        _guard = guard ?? new WriteGuardOptions();
        _clock = clock ?? SystemClock.Instance;
    }

    public VcpReply Get(byte code) => Execute(c => c.Get(code));

    public string GetCapabilities() => Execute(c => c.GetCapabilities());

    /// <summary>
    /// One attempt and no retries, for a monitor that may well not answer and must not hold up other work. A
    /// handle that failed is dropped, so that the next call opens a fresh one.
    /// </summary>
    /// <exception cref="DdcException">The attempt failed.</exception>
    public VcpReply GetOnce(byte code)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Exception? failure = null;
        _channel ??= TryConnect(ref failure);
        if (_channel is null)
        {
            throw new DdcException("The monitor did not respond.", failure);
        }

        WaitForSpacing();
        try
        {
            return _channel.Get(code);
        }
        catch (DdcException e) when (e is not VcpNotSupportedException)
        {
            CloseChannel();
            throw;
        }
        finally
        {
            _lastCallEnd = _clock.GetTimestamp();
        }
    }

    void IDdcChannel.Set(byte code, uint value) => Set(code, value);

    /// <exception cref="WriteRefusedException">The policy does not allow this write. Never retried.</exception>
    /// <exception cref="VcpNotSupportedException">The monitor does not have the code. Never retried.</exception>
    /// <exception cref="DdcException">All attempts failed.</exception>
    public WriteOutcome Set(byte code, uint value, bool confirmed = false) =>
        Execute(c => c.Set(code, value, confirmed));

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        CloseChannel();
    }

    private T Execute<T>(Func<GuardedChannel, T> call)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Exception? last = null;
        _channel ??= TryConnect(ref last);

        for (bool reconnected = false; ; reconnected = true)
        {
            for (int attempt = 0; _channel is not null && attempt <= _options.MaxRetries; attempt++)
            {
                WaitForSpacing();
                try
                {
                    return call(_channel);
                }
                catch (VcpNotSupportedException)
                {
                    // A definitive answer from a working handle: neither retrying nor reconnecting helps.
                    throw;
                }
                catch (DdcException e)
                {
                    last = e;
                }
                finally
                {
                    _lastCallEnd = _clock.GetTimestamp();
                }
            }

            if (reconnected)
            {
                break;
            }

            var fresh = TryConnect(ref last);
            if (fresh is null)
            {
                break;
            }

            CloseChannel();
            _channel = fresh;
        }

        throw new DdcException("The monitor did not respond.", last);
    }

    private GuardedChannel? TryConnect(ref Exception? failure)
    {
        try
        {
            var raw = _connect();
            return raw is null ? null : GuardedChannel.Wrap(raw, _asusMonitor, _guard);
        }
        catch (Exception e)
        {
            // The factory talks to the operating system; whatever it throws, the monitor is just unreachable.
            failure = e;
            return null;
        }
    }

    private void WaitForSpacing()
    {
        if (_lastCallEnd is { } end)
        {
            var remaining = _options.MinimumSpacing - _clock.GetElapsedTime(end);
            if (remaining > TimeSpan.Zero)
            {
                _clock.Delay(remaining);
            }
        }
    }

    private void CloseChannel()
    {
        try
        {
            _channel?.Dispose();
        }
        catch (DdcException)
        {
            // Releasing a stale handle may fail; there is nothing left to do with it.
        }

        _channel = null;
    }
}
