namespace DisplayCenter.App.Services;

internal enum RescanReason
{
    DisplayChange,
    DeviceChange,
    Resume,
    Unlock,
}

/// <summary>
/// Turns bursts of system notifications into one rescan, a moment after the last of them. After sleep or
/// unlocking, monitors answer late, so silent ones are asked again for about half a minute before they count
/// as not answering. Rescanning only reads. Thread safe.
/// </summary>
internal sealed class RescanScheduler : IDisposable
{
    public static readonly TimeSpan Debounce = TimeSpan.FromSeconds(2);

    public static readonly IReadOnlyList<TimeSpan> BackOff =
        [.. new[] { 2, 4, 8, 16 }.Select(s => TimeSpan.FromSeconds(s))];

    private readonly Func<bool, Task<int>> _rescan;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly Log _log;
    private readonly object _gate = new();
    private CancellationTokenSource? _pending;
    private bool _patient;
    private bool _disposed;

    /// <param name="rescan">
    /// Rescans; the argument says whether more attempts will follow. Returns how many monitors are still
    /// silent or missing.
    /// </param>
    /// <param name="log">For failures.</param>
    /// <param name="delay">Waiting, replaceable in tests.</param>
    public RescanScheduler(
        Func<bool, Task<int>> rescan, Log log, Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _rescan = rescan;
        _log = log;
        _delay = delay ?? Task.Delay;
    }

    /// <summary>A run finished without a newer notification taking over. Raised on any thread.</summary>
    public event Action? Settled;

    /// <summary>The newest scheduled run, for tests.</summary>
    public Task Running { get; private set; } = Task.CompletedTask;

    public void Notify(RescanReason reason)
    {
        CancellationToken token;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _patient |= reason is RescanReason.Resume or RescanReason.Unlock;
            _pending?.Cancel();
            _pending = new CancellationTokenSource();
            token = _pending.Token;
        }

        Running = RunAsync(token);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _pending?.Cancel();
        }
    }

    private async Task RunAsync(CancellationToken token)
    {
        try
        {
            await _delay(Debounce, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            bool patient;
            lock (_gate)
            {
                patient = _patient;
            }

            int silent = await _rescan(patient).ConfigureAwait(false);
            for (int attempt = 0; patient && silent > 0 && attempt < BackOff.Count; attempt++)
            {
                await _delay(BackOff[attempt], token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                silent = await _rescan(attempt < BackOff.Count - 1).ConfigureAwait(false);
            }

            lock (_gate)
            {
                if (token.IsCancellationRequested)
                {
                    return;
                }

                _patient = false;
            }

            Settled?.Invoke();
        }
        catch (OperationCanceledException)
        {
            // A newer notification took over.
        }
        catch (Exception e)
        {
            _log.Error("Rescanning failed", e);
        }
    }
}
