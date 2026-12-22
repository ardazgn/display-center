using DisplayCenter.Core.Ddc;

namespace DisplayCenter.Core.Safety;

/// <summary>
/// The lowest layer the application owns: wraps a hardware channel and applies <see cref="WritePolicy"/> to
/// every write. Confirmation is an argument of the individual write, never stored state. The inherited
/// <see cref="IDdcChannel.Set"/> is always unconfirmed.
/// </summary>
public sealed class GuardedChannel : IDdcChannel
{
    private readonly IDdcChannel _inner;
    private readonly bool _asusMonitor;
    private readonly WriteGuardOptions _options;

    private GuardedChannel(IDdcChannel inner, bool asusMonitor, WriteGuardOptions options)
    {
        _inner = inner;
        _asusMonitor = asusMonitor;
        _options = options;
    }

    /// <summary>
    /// Guards a channel. Wrapping an already guarded channel keeps the stricter of both settings instead of
    /// stacking two guards.
    /// </summary>
    public static GuardedChannel Wrap(IDdcChannel inner, bool asusMonitor = false, WriteGuardOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(inner);
        options ??= new WriteGuardOptions();
        if (inner is GuardedChannel guarded)
        {
            return new GuardedChannel(
                guarded._inner,
                asusMonitor && guarded._asusMonitor,
                new WriteGuardOptions
                {
                    DryRun = options.DryRun || guarded._options.DryRun,
                    DryRunLog = options.DryRunLog ?? guarded._options.DryRunLog,
                });
        }

        return new GuardedChannel(inner, asusMonitor, options);
    }

    public VcpReply Get(byte code) => _inner.Get(code);

    public string GetCapabilities() => _inner.GetCapabilities();

    void IDdcChannel.Set(byte code, uint value) => Set(code, value, confirmed: false);

    /// <exception cref="WriteRefusedException">The policy does not allow this write.</exception>
    public WriteOutcome Set(byte code, uint value, bool confirmed)
    {
        var decision = WritePolicy.Evaluate(code, value, _asusMonitor);
        if (decision == WriteDecision.Forbidden || (decision == WriteDecision.NeedsConfirmation && !confirmed))
        {
            throw new WriteRefusedException(code, value, decision);
        }

        if (_options.DryRun)
        {
            _options.DryRunLog?.Invoke(new DryRunWrite(code, value));
            return WriteOutcome.DryRun;
        }

        _inner.Set(code, value);
        return WriteOutcome.Written;
    }

    public void Dispose() => _inner.Dispose();
}
