using DisplayCenter.Core.Capabilities;
using DisplayCenter.Core.Ddc;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Safety;

namespace DisplayCenter.Core.Sessions;

/// <summary>
/// Everything known about one monitor, and the only way the UI changes it. All DDC traffic runs on this
/// session's worker thread. Public members are thread safe.
/// </summary>
/// <remarks>
/// <see cref="ValueChanged"/> is raised on the caller's thread for the optimistic "Pending" change made by
/// <see cref="SetAsync"/>, and on the worker thread for everything else. Handlers must marshal to the UI
/// thread themselves without blocking (post, do not send), and should read the current snapshot with
/// <see cref="GetFeature"/>, since notifications from the two threads can arrive in either order.
/// </remarks>
public sealed class MonitorSession : IDisposable
{
    private const string RefreshKey = "refresh";
    private const string RefreshOthersKey = "refresh-others";

    private readonly object _gate = new();
    private readonly List<Entry> _entries = [];
    private readonly MonitorSessionOptions _options;
    private readonly ResilientChannel _channel;
    private readonly DdcWorker _worker;
    private MonitorCapabilities? _capabilities;
    private bool _disposed;

    // The reads after an input switch: what stops them, and whether they are still going on.
    private CancellationTokenSource? _followUp;
    private bool _followingInput;

    /// <summary>Unreachable features in a row after which a refresh gives up on the rest.</summary>
    private const int FailuresBeforeGivingUp = 2;

    /// <param name="id">Identity of the monitor.</param>
    /// <param name="connect">
    /// Opens a raw handle to this monitor, or returns null if it is gone. The session guards every handle.
    /// </param>
    /// <param name="options">Timing, dry run and caching; defaults suit real hardware.</param>
    public MonitorSession(MonitorId id, Func<IDdcChannel?> connect, MonitorSessionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(id);
        Id = id;
        _options = options ?? new MonitorSessionOptions();
        _channel = new ResilientChannel(connect, IsAsus, _options.Resilience, _options.Guard, _options.Clock);
        _worker = new DdcWorker($"DDC {id.Model}", _options.ShutdownTimeout, _channel.Dispose);
    }

    public event EventHandler<FeatureValueChangedEventArgs>? ValueChanged;

    public MonitorId Id { get; }

    private bool IsAsus => Id.IsAsus && !_options.StandardFeaturesOnly;

    /// <summary>Null until read, or if the monitor's capabilities could not be read.</summary>
    public MonitorCapabilities? Capabilities
    {
        get
        {
            lock (_gate)
            {
                return _capabilities;
            }
        }
    }

    /// <summary>Snapshot of the offered features; empty before the first <see cref="RefreshAsync"/>.</summary>
    public IReadOnlyList<FeatureValue> Features
    {
        get
        {
            lock (_gate)
            {
                return [.. _entries.Where(e => e.IsOffered).Select(e => e.Snapshot())];
            }
        }
    }

    public FeatureValue? GetFeature(string featureId)
    {
        lock (_gate)
        {
            return Find(featureId)?.Snapshot();
        }
    }

    /// <summary>Discovers features (first time) and reads them all.</summary>
    /// <returns>False if not a single setting could be read, for example because DDC/CI is off.</returns>
    public Task<bool> RefreshAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _worker.RunAsync(Refresh, RefreshKey).WaitAsync(cancellationToken);
    }

    /// <summary>Whether unverified manufacturer features may be written on this session.</summary>
    public bool AllowsUnverified => _options.AllowUnverified;

    /// <summary>
    /// Reads only the given features again, for callers about to compare them with wanted values. Does a full
    /// <see cref="RefreshAsync"/> if nothing has been discovered yet. Unknown ids are ignored.
    /// </summary>
    public Task RefreshFeaturesAsync(
        IReadOnlyCollection<string> featureIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(featureIds);
        ObjectDisposedException.ThrowIf(_disposed, this);
        string[] ids = [.. featureIds];
        return _worker.RunAsync(
            token =>
            {
                bool discovered;
                lock (_gate)
                {
                    discovered = _entries.Count > 0;
                }

                return discovered ? RefreshEntries(id => ids.Contains(id), token) : Refresh(token);
            }).WaitAsync(cancellationToken);
    }

    /// <summary>Completes when the work queued so far, including follow-up re-reads, has run.</summary>
    public async Task FlushAsync()
    {
        // Two passes: the first lets running work queue its follow-up before the second marker goes in.
        await _worker.RunAsync(_ => true).ConfigureAwait(false);
        await _worker.RunAsync(_ => true).ConfigureAwait(false);
    }

    /// <summary>
    /// Shows the value immediately as Pending, then writes and verifies it. Calls for one feature coalesce:
    /// only the newest value waiting is written, and superseded calls complete with its outcome.
    /// Range values are clamped to the maximum and snapped to the nearest value the monitor lists.
    /// </summary>
    /// <param name="featureId">A <see cref="FeatureCatalog.Ids"/> value.</param>
    /// <param name="value">The value to set.</param>
    /// <param name="confirmed">The user explicitly confirmed this particular write (input source).</param>
    public Task<SetOutcome> SetAsync(string featureId, uint value, bool confirmed = false)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Entry? entry;
        lock (_gate)
        {
            entry = Find(featureId);
            if (entry is null)
            {
                return Task.FromResult(SetOutcome.NotSupported);
            }

            if (Reject(entry, ref value, confirmed) is { } rejection)
            {
                return Task.FromResult(rejection);
            }

            entry.Latest = (value, ++entry.Version, confirmed);
            entry.State = FeatureState.Pending;
            entry.Value = value;
            entry.ReturnedFrom = null;
        }

        // Raised before queuing so that it normally precedes the worker's notifications.
        Raise(featureId);

        lock (_gate)
        {
            // Queue whatever is newest: if another call overtook this one, the older value must not win.
            var latest = entry.Latest;
            return _worker.RunAsync(
                token => Write(entry, latest.Value, latest.Version, latest.Confirmed, token),
                "set:" + featureId);
        }
    }

    /// <summary>Lets queued writes finish within the shutdown timeout, then closes the handle.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _followUp?.Cancel();
            _followingInput = false;
        }

        _worker.Dispose();
    }

    private Entry? Find(string featureId) => _entries.Find(e => e.Definition.Id == featureId && e.IsOffered);

    private SetOutcome? Reject(Entry entry, ref uint value, bool confirmed)
    {
        var definition = entry.Definition;
        if (!entry.IsVerified && !_options.AllowUnverified)
        {
            return SetOutcome.Unverified;
        }

        if (entry.State == FeatureState.Locked || entry.IsHeld)
        {
            return SetOutcome.Locked;
        }

        uint requested = value;
        if (definition.Kind == FeatureKind.Range)
        {
            // Without a maximum from the monitor there is no safe range to write into.
            if (entry.Maximum is not { } maximum || maximum == 0)
            {
                return SetOutcome.NotSupported;
            }

            value = RangeValues.Coerce(value, maximum, entry.AllowedValues);
        }
        else if (!entry.Options.Any(o => o.Value == requested))
        {
            return SetOutcome.Refused;
        }

        return WritePolicy.Evaluate(definition.Code, value, IsAsus) switch
        {
            WriteDecision.Forbidden => SetOutcome.Refused,
            WriteDecision.NeedsConfirmation when !confirmed => SetOutcome.NeedsConfirmation,
            _ => null,
        };
    }

    private SetOutcome Write(Entry entry, uint value, long version, bool confirmed, CancellationToken token)
    {
        var definition = entry.Definition;
        bool sent = false;
        // The mode may have changed while this write was waiting its turn.
        bool held;
        lock (_gate)
        {
            held = entry.IsHeld;
        }

        if (held)
        {
            Resolve(entry, version, FeatureState.Confirmed, null, null);
            return SetOutcome.Locked;
        }

        try
        {
            uint raw = value;
            if (definition.Kind == FeatureKind.ByteField)
            {
                // Read-modify-write: the high byte holds a different setting.
                var before = _channel.Get(definition.Code);
                if (FeatureCatalog.Evaluate(definition, before.Current, before.Maximum) == FeatureAvailability.Locked)
                {
                    Resolve(entry, version, FeatureState.Locked, null, null);
                    return SetOutcome.Locked;
                }

                raw = (before.Current & 0xFF00) | value;
            }

            // Set before writing: a write that reports failure may still have changed the mode.
            sent = true;
            if (_channel.Set(definition.Code, raw, confirmed) == WriteOutcome.DryRun)
            {
                sent = false;
                Resolve(entry, version, FeatureState.Confirmed, value, null);
                return SetOutcome.DryRun;
            }

            if (!definition.VerifyByReadBack)
            {
                uint? before;
                lock (_gate)
                {
                    before = entry.Reported;
                }

                Resolve(entry, version, FeatureState.Confirmed, value, null);
                StartFollowUp(entry, version, value, before);
                return SetOutcome.Sent;
            }

            return Verify(entry, value, version, token);
        }
        catch (DdcException)
        {
            Resolve(entry, version, FeatureState.Failed, null, null);
            return SetOutcome.Failed;
        }
        catch (WriteRefusedException)
        {
            sent = false;
            Resolve(entry, version, FeatureState.Failed, null, null);
            return SetOutcome.Refused;
        }
        catch (Exception)
        {
            // Unexpected: report it to the caller, but never leave the value stuck in Pending.
            Resolve(entry, version, FeatureState.Failed, null, null);
            throw;
        }
        finally
        {
            if (sent && definition.IsModeLike && !token.IsCancellationRequested)
            {
                _ = _worker.RunAsync(t => RefreshEntries(id => id != definition.Id, t), RefreshOthersKey);
            }
        }
    }

    private SetOutcome Verify(Entry entry, uint value, long version, CancellationToken token)
    {
        var definition = entry.Definition;
        var delay = definition.IsModeLike ? _options.ModeVerifyDelay : _options.VerifyDelay;
        int attempts = definition.IsModeLike ? _options.ModeVerifyAttempts : _options.VerifyAttempts;
        VcpReply? last = null;

        for (int attempt = 0; attempt < attempts; attempt++)
        {
            if (!_options.Clock.Delay(delay, token))
            {
                // Shutting down: the write went out, there is nobody left to tell more.
                return SetOutcome.Sent;
            }

            try
            {
                last = _channel.Get(definition.Code);
            }
            catch (DdcException)
            {
                last = null;
            }

            if (last is { } reply)
            {
                if (FeatureCatalog.Evaluate(definition, reply.Current, reply.Maximum) == FeatureAvailability.Locked)
                {
                    Resolve(entry, version, FeatureState.Locked, null, reply.Maximum);
                    return SetOutcome.Locked;
                }

                if ((reply.Current & definition.ValueMask) == value)
                {
                    Resolve(entry, version, FeatureState.Confirmed, value, reply.Maximum);
                    return SetOutcome.Applied;
                }
            }

            lock (_gate)
            {
                // A newer value is waiting; no point insisting on this one.
                if (entry.Version != version)
                {
                    break;
                }
            }
        }

        // What the monitor reports instead is the newest confirmed value; if unreadable, keep the previous one.
        Resolve(entry, version, FeatureState.Failed, last?.Current & definition.ValueMask, last?.Maximum);
        return SetOutcome.Failed;
    }

    /// <summary>
    /// Reads the input again at the times in <see cref="InputFollowUpOptions"/>. A newer switch replaces the
    /// reads of an older one, and disposing the session ends them.
    /// </summary>
    private void StartFollowUp(Entry entry, long version, uint requested, uint? before)
    {
        CancellationToken stop;
        CancellationTokenSource source;
        lock (_gate)
        {
            if (_disposed || entry.Version != version)
            {
                return;
            }

            _followUp?.Cancel();
            _followUp = source = new CancellationTokenSource();
            _followingInput = true;
            stop = source.Token;
        }

        // Its own thread: it spends its time waiting, and the waits must not be on the worker's queue.
        _ = Task.Factory.StartNew(
            () => FollowInput(entry, version, requested, before, source, stop),
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
    }

    private void FollowInput(
        Entry entry, long version, uint requested, uint? before, CancellationTokenSource source, CancellationToken stop)
    {
        var options = _options.InputFollowUp;
        var clock = options.Clock ?? _options.Clock;
        long start = clock.GetTimestamp();
        try
        {
            foreach (var at in options.ReadAt)
            {
                if (!clock.Delay(at - clock.GetElapsedTime(start), stop))
                {
                    return;
                }

                _worker.RunAsync(_ => ReadInputAgain(entry, version, requested, before)).GetAwaiter().GetResult();
            }

            lock (_gate)
            {
                if (_followUp != source)
                {
                    return;
                }

                _followingInput = false;
                if (entry.ReturnedFrom is null)
                {
                    return;
                }
            }

            if (!clock.Delay(options.NoteDuration, stop))
            {
                return;
            }

            lock (_gate)
            {
                if (entry.Version != version)
                {
                    return;
                }

                entry.ReturnedFrom = null;
            }

            Raise(entry.Definition.Id);
        }
        catch (Exception e) when (e is ObjectDisposedException or OperationCanceledException)
        {
            // The session was closed meanwhile.
        }
    }

    /// <summary>One quiet read: a monitor that is on another input and does not answer changes nothing.</summary>
    private bool ReadInputAgain(Entry entry, long version, uint requested, uint? before)
    {
        if (VersionOf(entry) != version)
        {
            return false;
        }

        VcpReply reply;
        try
        {
            reply = _channel.GetOnce(entry.Definition.Code);
        }
        catch (DdcException)
        {
            return false;
        }

        // 0 is no input; a monitor in the middle of switching can answer with it.
        uint value = reply.Current & entry.Definition.ValueMask;
        if (value == 0)
        {
            return false;
        }

        Record(entry, version, reply);
        lock (_gate)
        {
            uint? returnedFrom = value == before && value != requested ? requested : null;
            if (entry.Version != version || entry.ReturnedFrom == returnedFrom)
            {
                return true;
            }

            entry.ReturnedFrom = returnedFrom;
        }

        Raise(entry.Definition.Id);
        return true;
    }

    /// <summary>
    /// Records what is now known. The visible state changes only if no newer value has been requested since.
    /// </summary>
    private void Resolve(Entry entry, long version, FeatureState state, uint? confirmed, uint? maximum)
    {
        lock (_gate)
        {
            entry.ReadFailed &= confirmed is null;
            entry.ConfirmedValue = confirmed ?? entry.ConfirmedValue;
            entry.Maximum = maximum ?? entry.Maximum;
            if (entry.Version != version)
            {
                return;
            }

            entry.State = state;
            entry.Value = entry.ConfirmedValue;
        }

        Raise(entry.Definition.Id);
        RaiseHeldChanges();
    }

    /// <summary>Tells about settings that another setting's new value has just locked or unlocked.</summary>
    private void RaiseHeldChanges()
    {
        List<string> changed = [];
        lock (_gate)
        {
            foreach (var entry in _entries)
            {
                if (entry.Announced && entry.IsHeld != entry.WasHeld)
                {
                    entry.WasHeld = entry.IsHeld;
                    changed.Add(entry.Definition.Id);
                }
            }
        }

        changed.ForEach(Raise);
    }

    private bool Refresh(CancellationToken token)
    {
        if (token.IsCancellationRequested)
        {
            return false;
        }

        Discover();
        bool anyRead = RefreshEntries(_ => true, token);
        lock (_gate)
        {
            // A monitor just switched to another input may be silent; that is not "not answering".
            anyRead |= _followingInput && _entries.Exists(e => e.ConfirmedValue is not null);

            // Without a capabilities string a feature exists only if its probe was answered.
            if (_capabilities is null)
            {
                _entries.RemoveAll(e => e.State == FeatureState.Unknown);
            }
        }

        return anyRead;
    }

    private void Discover()
    {
        lock (_gate)
        {
            if (_capabilities is not null)
            {
                return;
            }
        }

        var cached = Usable(_options.CachedCapabilities);
        var capabilities = _options.RereadCapabilities ? ReadCapabilities() ?? cached : cached ?? ReadCapabilities();

        var supported = capabilities is null ? FeatureCatalog.Fallback : FeatureCatalog.Discover(capabilities, IsAsus, Id.Model);

        lock (_gate)
        {
            _capabilities = capabilities;
            var previous = _entries.ToDictionary(e => e.Definition.Id);
            _entries.Clear();
            foreach (var feature in supported)
            {
                if (previous.TryGetValue(feature.Definition.Id, out var entry))
                {
                    entry.Options = feature.Options;
                    entry.AllowedValues = feature.AllowedValues;
                }
                else
                {
                    entry = new Entry(feature.Definition, feature.Options, feature.IsVerified)
                    {
                        AllowedValues = feature.AllowedValues,
                    };
                }

                entry.OnlyIfAnswered = feature.OnlyIfAnswered;
                _entries.Add(entry);
            }

            foreach (var entry in _entries)
            {
                entry.HeldBy = ModelFacts.LockedWhile(Id.Model, entry.Definition.Id) is var (source, value)
                    && Find(source) is { } other
                    ? (other, value)
                    : null;
            }
        }
    }

    private MonitorCapabilities? ReadCapabilities()
    {
        try
        {
            return Usable(_channel.GetCapabilities());
        }
        catch (DdcException)
        {
            // Fall back to the cache or to probing; the next refresh tries the string again.
            return null;
        }
    }

    private static MonitorCapabilities? Usable(string? raw)
    {
        var parsed = CapabilitiesParser.Parse(raw);
        return parsed.Codes.Count > 0 ? parsed : null;
    }

    private bool RefreshEntries(Func<string, bool> include, CancellationToken token)
    {
        Entry[] entries;
        lock (_gate)
        {
            entries = [.. _entries];
        }

        // Whether a setting is locked by another is decided on a fresh look at that one.
        var sources = entries
            .Where(e => include(e.Definition.Id))
            .Select(e => e.HeldBy?.Source)
            .ToHashSet();
        bool anyRead = false;
        int failures = 0;
        foreach (var entry in entries)
        {
            if (token.IsCancellationRequested)
            {
                break;
            }

            if (!include(entry.Definition.Id) && !sources.Contains(entry))
            {
                continue;
            }

            // An unreachable monitor costs every feature a full round of retries, so stop asking.
            if (failures >= FailuresBeforeGivingUp)
            {
                Record(entry, VersionOf(entry), null);
                continue;
            }

            switch (ReadEntry(entry))
            {
                case ReadResult.Answered:
                    anyRead = true;
                    failures = 0;
                    break;
                case ReadResult.NotSupported:
                    // The monitor did answer, so it is reachable.
                    failures = 0;
                    break;
                default:
                    failures++;
                    break;
            }
        }

        return anyRead;
    }

    private ReadResult ReadEntry(Entry entry)
    {
        long version = VersionOf(entry);
        VcpReply? reply = null;
        var result = ReadResult.Answered;
        try
        {
            reply = _channel.Get(entry.Definition.Code);
        }
        catch (VcpNotSupportedException)
        {
            result = ReadResult.NotSupported;
        }
        catch (DdcException)
        {
            // Reported through the feature state.
            result = ReadResult.Failed;
        }

        Record(entry, version, reply);
        return result;
    }

    private long VersionOf(Entry entry)
    {
        lock (_gate)
        {
            return entry.Version;
        }
    }

    /// <summary>Stores the result of a read; null means the value could not be read.</summary>
    private void Record(Entry entry, long version, VcpReply? reply)
    {
        bool changed = true;
        lock (_gate)
        {
            // A read must never overwrite a value the user has since requested.
            if (entry.Version != version || entry.State == FeatureState.Pending)
            {
                return;
            }

            var before = entry.Snapshot();
            entry.ReadFailed = reply is null && !_followingInput;
            if (reply is not { } r)
            {
                // Expected while the monitor is on another input: keep what is shown.
                if (_followingInput)
                {
                    return;
                }

                entry.State = entry.ConfirmedValue is null ? FeatureState.Unknown : FeatureState.Failed;
            }
            else if (FeatureCatalog.Evaluate(entry.Definition, r.Current, r.Maximum) == FeatureAvailability.Locked)
            {
                entry.HasAnswered = true;
                entry.State = FeatureState.Locked;
                entry.Maximum = r.Maximum;
            }
            else
            {
                uint value = r.Current & entry.Definition.ValueMask;
                if (value != entry.ConfirmedValue)
                {
                    entry.ReturnedFrom = null;
                }

                entry.HasAnswered = true;
                entry.State = FeatureState.Confirmed;
                entry.ConfirmedValue = value;
                entry.Reported = value;
                entry.Maximum = r.Maximum;
            }

            entry.Value = entry.ConfirmedValue;

            // Announce newly discovered features even if unreadable, but not a probe nobody answered.
            bool deadProbe = !entry.IsOffered || (_capabilities is null && entry.State == FeatureState.Unknown);
            if (!deadProbe && (!entry.Announced || entry.Snapshot() != before))
            {
                entry.Announced = true;
                entry.WasHeld = entry.IsHeld;
            }
            else
            {
                changed = false;
            }
        }

        if (changed)
        {
            Raise(entry.Definition.Id);
        }

        RaiseHeldChanges();
    }

    private void Raise(string featureId)
    {
        if (ValueChanged is not { } handlers)
        {
            return;
        }

        var args = new FeatureValueChangedEventArgs(featureId);
        foreach (var handler in handlers.GetInvocationList().Cast<EventHandler<FeatureValueChangedEventArgs>>())
        {
            try
            {
                handler(this, args);
            }
            catch (Exception)
            {
                // A faulty subscriber must not abort a write halfway or stop the others from hearing it.
            }
        }
    }

    private enum ReadResult
    {
        Answered,
        NotSupported,
        Failed,
    }

    private sealed class Entry(FeatureDefinition definition, IReadOnlyList<EnumOption> options, bool isVerified)
    {
        public FeatureDefinition Definition { get; } = definition;

        public bool IsVerified { get; } = isVerified;

        /// <summary>A setting the monitor does not list does not exist until it has answered a read.</summary>
        public bool OnlyIfAnswered { get; set; }

        public bool HasAnswered { get; set; }

        public bool IsOffered => !OnlyIfAnswered || HasAnswered;

        public IReadOnlyList<EnumOption> Options { get; set; } = options;

        public FeatureState State { get; set; }

        public uint? Value { get; set; }

        public uint? ConfirmedValue { get; set; }

        public uint? Maximum { get; set; }

        /// <summary>The value last read; unlike <see cref="ConfirmedValue"/>, a write alone does not change it.</summary>
        public uint? Reported { get; set; }

        public uint? ReturnedFrom { get; set; }

        /// <summary>The other setting, and its value, that fixes this one on this model.</summary>
        public (Entry Source, uint Value)? HeldBy { get; set; }

        /// <summary>The newest read got no answer.</summary>
        public bool ReadFailed { get; set; }

        /// <summary><see cref="IsHeld"/> as last announced.</summary>
        public bool WasHeld { get; set; }

        /// <summary>
        /// Locked by the other setting. Not while that one is unread or its read failed: a guess must not lock.
        /// </summary>
        public bool IsHeld => State != FeatureState.Unknown
            && HeldBy is var (source, value)
            && !source.ReadFailed
            && source.State is not (FeatureState.Unknown or FeatureState.Locked)
            && source.ConfirmedValue == value;

        /// <summary>Incremented by every accepted write request.</summary>
        public long Version { get; set; }

        /// <summary>The newest accepted write request.</summary>
        public (uint Value, long Version, bool Confirmed) Latest { get; set; }

        public bool Announced { get; set; }

        /// <summary>As listed by the monitor, before the reported maximum is applied.</summary>
        public IReadOnlyList<uint> AllowedValues
        {
            get;
            set
            {
                field = value;
                _usable = null;
            }
        } = [];

        // Kept so that two snapshots of an unchanged entry compare equal.
        private (uint Maximum, IReadOnlyList<uint> Values)? _usable;

        public FeatureValue Snapshot()
        {
            var state = IsHeld ? FeatureState.Locked : State;
            if (Maximum is not { } maximum)
            {
                return new(Definition, Options, state, Value, null, IsVerified)
                {
                    AllowedValues = AllowedValues,
                    ReturnedFrom = ReturnedFrom,
                };
            }

            if (_usable is not { } usable || usable.Maximum != maximum)
            {
                _usable = usable = (maximum, RangeValues.Usable(AllowedValues, maximum));
            }

            uint effective = usable.Values is { Count: > 0 } values ? values[^1] : maximum;
            return new(Definition, Options, state, Value, effective, IsVerified)
            {
                AllowedValues = usable.Values,
                ReturnedFrom = ReturnedFrom,
            };
        }
    }
}
