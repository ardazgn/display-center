using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using DisplayCenter.App.Localization;
using DisplayCenter.App.Services;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Safety;
using DisplayCenter.Core.Sessions;

namespace DisplayCenter.App.ViewModels;

/// <summary>
/// One setting of one monitor. <see cref="Update"/> takes what the session knows and never writes; writes
/// happen only in the SetFromUser methods of the subclasses, which the views call for user input alone.
/// </summary>
internal abstract class FeatureViewModel : ObservableObject
{
    private readonly ViewModelContext _context;
    private bool _writeOutstanding;
    private string? _outcomeKey;

    protected FeatureViewModel(ViewModelContext context, MonitorViewModel monitor, FeatureValue value)
    {
        _context = context;
        Monitor = monitor;
        Snapshot = value;
    }

    public MonitorViewModel Monitor { get; }

    public FeatureValue Snapshot { get; private set; }

    public FeatureDefinition Definition => Snapshot.Definition;

    public string Id => Snapshot.Id;

    protected static Localizer Text => ViewModelContext.Text;

    protected int BrightnessStep => _context.Settings.Current.BrightnessStep;

    public string Name => Text.FeatureName(Definition);

    public string AccessibleName => $"{Monitor.Name}, {Name}";

    public bool IsExperimental => !Snapshot.IsVerified;

    /// <summary>A setting the monitor never answered for is not shown.</summary>
    public bool IsVisible => Snapshot.State != FeatureState.Unknown;

    public virtual bool IsEnabled => Snapshot.State is FeatureState.Confirmed or FeatureState.Pending or FeatureState.Failed;

    public virtual string? Message => Snapshot.State switch
    {
        FeatureState.Locked => Text["State.Locked"],
        FeatureState.Failed => Text[_writeOutstanding ? "State.WriteFailed" : "State.ReadFailed"],
        _ => _outcomeKey is null ? null : Text[_outcomeKey],
    };

    public bool HasMessage => Message is not null;

    public bool IsError => Snapshot.State == FeatureState.Failed;

    public void Update(FeatureValue value)
    {
        Snapshot = value;
        if (value.State == FeatureState.Confirmed)
        {
            _writeOutstanding = false;
        }

        Apply(value);
        OnPropertyChanged(string.Empty);
    }

    /// <summary>Re-reads every localized property.</summary>
    public virtual void Retranslate() => OnPropertyChanged(string.Empty);

    protected abstract void Apply(FeatureValue value);

    /// <summary>Sends a value the user chose. The caller has already shown it.</summary>
    protected void Write(uint value, bool confirmed = false)
    {
        _writeOutstanding = true;
        _outcomeKey = null;
        _ = WriteAsync(value, confirmed);
    }

    private async Task WriteAsync(uint value, bool confirmed)
    {
        var session = Monitor.Managed.Session;
        SetOutcome outcome;
        try
        {
            outcome = await session.SetAsync(Id, value, confirmed).ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            return;
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception e)
        {
            _context.Log.Error($"Writing {Id} on {Monitor.Managed.Id.Model} failed", e);
            outcome = SetOutcome.Failed;
        }

        if (outcome is SetOutcome.Applied or SetOutcome.Sent)
        {
            return;
        }

        if (outcome != SetOutcome.DryRun)
        {
            _context.Log.Warning($"Writing {Id} = {value} on {Monitor.Managed.Id.Model}: {outcome}");
        }

        _context.Ui.Post(() =>
        {
            _outcomeKey = outcome switch
            {
                SetOutcome.DryRun => "State.DryRun",
                SetOutcome.Refused or SetOutcome.Unverified or SetOutcome.NotSupported => "State.Refused",
                _ => null,
            };

            // Put back what the monitor really has.
            if (session.GetFeature(Id) is { } current)
            {
                Update(current);
            }
        });
    }
}

internal sealed class RangeFeatureViewModel : FeatureViewModel
{
    /// <summary>Frozen, like every list of ticks: view models are not tied to one thread.</summary>
    private static readonly DoubleCollection NoTicks = Frozen([]);

    private uint? _value;

    public RangeFeatureViewModel(ViewModelContext context, MonitorViewModel monitor, FeatureValue value)
        : base(context, monitor, value) => Apply(value);

    /// <summary>Called after the user changed this value, before it reaches the monitor.</summary>
    public Action<RangeFeatureViewModel>? UserChanged { get; set; }

    public uint? Value => _value;

    public uint Maximum => Snapshot.Maximum is { } m && m > 0 ? m : 100;

    /// <summary>The slider cannot show more than the maximum; <see cref="ValueText"/> can.</summary>
    public double SliderValue => Math.Min(_value ?? 0, Maximum);

    public double SliderMaximum => Maximum;

    /// <summary>Above 0 only for a monitor that lists the values it takes and starts them higher.</summary>
    public double SliderMinimum => Snapshot.AllowedValues is { Count: > 0 } allowed ? allowed[0] : 0;

    /// <summary>The values the slider stops at; empty for every whole number.</summary>
    public DoubleCollection Ticks { get; private set; } = NoTicks;

    /// <summary>How far a wheel notch or Page Up / Page Down moves.</summary>
    public double Step => Id == FeatureCatalog.Ids.Brightness ? BrightnessStep : 5;

    public string ValueText => _value is { } v ? ValueLabel(Monitor.Managed.Id.Model, Id, v) : "–";

    /// <summary>Room for <see cref="ValueText"/>; fixed per setting, so the slider does not move under the mouse.</summary>
    public double ValueWidth => ModelFacts.HasValueNames(Monitor.Managed.Id.Model, Id) ? 64 : 44;

    /// <summary>The number, or the name the value has on this model.</summary>
    internal static string ValueLabel(string model, string featureId, uint value) =>
        ModelFacts.ValueName(model, featureId, value) is { } key
            ? Text["Value." + key]
            : value.ToString(CultureInfo.InvariantCulture);

    /// <summary>The value as a percentage of the maximum, or null if unknown.</summary>
    public int? Percent => _value is { } v && Snapshot.Maximum is > 0
        ? (int)Math.Round(Math.Min(v, Maximum) * 100.0 / Maximum, MidpointRounding.AwayFromZero)
        : null;

    public override bool IsEnabled => base.IsEnabled && _value is not null && Snapshot.Maximum is > 0;

    public override string? Message => base.Message
        ?? (_value > Snapshot.Maximum && Snapshot.Maximum is > 0
            ? Text.Format("State.OverMaximum", _value!, Snapshot.Maximum!)
            : null);

    public void SetFromUser(double value)
    {
        if (!IsEnabled)
        {
            return;
        }

        uint requested = Snapshot.Coerce((uint)Math.Clamp(Math.Round(value), 0, Maximum));
        if (requested == (uint)SliderValue)
        {
            return;
        }

        _value = requested;
        UserChanged?.Invoke(this);
        OnPropertyChanged(string.Empty);
        Write(requested);
    }

    protected override void Apply(FeatureValue value)
    {
        _value = value.Value;
        var ticks = value.AllowedValues.Select(v => (double)v).ToList();
        if (!ticks.SequenceEqual(Ticks ?? NoTicks))
        {
            Ticks = Frozen(ticks);
        }
    }

    private static DoubleCollection Frozen(IEnumerable<double> values)
    {
        var ticks = new DoubleCollection(values);
        ticks.Freeze();
        return ticks;
    }
}

internal sealed class OptionItem : ObservableObject
{
    private string _label = "";

    public OptionItem(uint value) => Value = value;

    public uint Value { get; }

    public string Label
    {
        get => _label;
        set => SetProperty(ref _label, value);
    }

    public override string ToString() => Label;
}

internal sealed class ChoiceFeatureViewModel : FeatureViewModel
{
    private OptionItem? _selected;
    private uint? _thisPc;
    private bool _thisPcKnown;

    public ChoiceFeatureViewModel(ViewModelContext context, MonitorViewModel monitor, FeatureValue value)
        : base(context, monitor, value) => Apply(value);

    public ObservableCollection<OptionItem> Options { get; } = [];

    public OptionItem? Selected
    {
        get => _selected;
        private set => SetProperty(ref _selected, value);
    }

    /// <summary>Says that the monitor went back by itself after an input switch. Not an error.</summary>
    public string? Note => Snapshot is { ReturnedFrom: { } asked, Value: { } now }
        ? Text.Format("Input.Returned", NameOf(now), NameOf(asked))
        : null;

    public bool HasNote => Note is not null;

    public override string? Message => base.Message ?? Note;

    /// <summary>The input this PC is probably connected to; null if unclear.</summary>
    public uint? ThisPcValue => _thisPc;

    public bool NeedsConfirmation(uint value) =>
        WritePolicy.Evaluate(Definition.Code, value, asusMonitor: true) == WriteDecision.NeedsConfirmation;

    /// <summary>True if the choice is a change that may be written.</summary>
    public bool IsChange(OptionItem item) => IsEnabled && item.Value != Snapshot.Value;

    public void SetFromUser(OptionItem item, bool confirmed = false)
    {
        if (!IsChange(item) || (NeedsConfirmation(item.Value) && !confirmed))
        {
            Revert();
            return;
        }

        Selected = item;
        Write(item.Value, confirmed);
    }

    /// <summary>Makes the picker show the monitor's value again.</summary>
    public void Revert()
    {
        var current = Options.FirstOrDefault(o => o.Value == Snapshot.Value);
        _selected = null;
        OnPropertyChanged(nameof(Selected));
        Selected = current;
    }

    public override void Retranslate()
    {
        Label();
        base.Retranslate();
    }

    protected override void Apply(FeatureValue value)
    {
        InferThisPc(value);
        var wanted = value.Options.Select(o => (uint)o.Value).ToList();

        // A value the monitor reports but does not list still has to be shown.
        if (value.Value is { } current && !wanted.Contains(current))
        {
            wanted.Add(current);
        }

        if (!wanted.SequenceEqual(Options.Select(o => o.Value)))
        {
            Options.Clear();
            foreach (uint option in wanted)
            {
                Options.Add(new OptionItem(option));
            }

            _selected = null;
        }

        Label();
        _selected = Options.FirstOrDefault(o => o.Value == value.Value);
    }

    private void Label()
    {
        foreach (var item in Options)
        {
            string name = NameOf(item.Value);
            item.Label = item.Value == _thisPc ? Text.Format("Input.ThisPc", name) : name;
        }
    }

    private string NameOf(uint value)
    {
        var known = Snapshot.Options.FirstOrDefault(o => o.Value == value)
            ?? Definition.KnownOptions.FirstOrDefault(o => o.Value == value);
        return known is null ? Text.Unknown(value) : Text.OptionName(known);
    }

    /// <summary>
    /// The input whose type matches the connection Windows sees. With two such inputs, the one selected when
    /// first read (we are being shown on it, unless the monitor was left on a source with no signal).
    /// </summary>
    private void InferThisPc(FeatureValue value)
    {
        if (_thisPcKnown || Id != FeatureCatalog.Ids.Input || value.State != FeatureState.Confirmed)
        {
            return;
        }

        _thisPcKnown = true;
        var family = InputsFor(Monitor.Managed.Info.Connection);
        var candidates = value.Options.Select(o => (uint)o.Value).Where(family.Contains).ToList();
        _thisPc = candidates.Count == 1 ? candidates[0]
            : value.Value is { } current && candidates.Contains(current) ? current
            : null;
    }

    private static uint[] InputsFor(Core.Discovery.ConnectionKind connection) => connection switch
    {
        Core.Discovery.ConnectionKind.DisplayPort => [0x0F, 0x10],
        Core.Discovery.ConnectionKind.Hdmi => [0x11, 0x12],
        Core.Discovery.ConnectionKind.Dvi => [0x03, 0x04],
        Core.Discovery.ConnectionKind.Vga => [0x01, 0x02],
        _ => [],
    };
}

internal sealed class SwitchFeatureViewModel : FeatureViewModel
{
    private bool _isOn;

    public SwitchFeatureViewModel(ViewModelContext context, MonitorViewModel monitor, FeatureValue value)
        : base(context, monitor, value) => Apply(value);

    public bool IsOn => _isOn;

    /// <summary>ELMB says what else it may do; a locked or failed state comes first.</summary>
    public override string? Message => base.Message
        ?? (Id == FeatureCatalog.Ids.Elmb ? Text["Elmb.Help"] : null);

    public void SetFromUser(bool on)
    {
        if (!IsEnabled || on == _isOn || ValueFor(on) is not { } value)
        {
            OnPropertyChanged(nameof(IsOn));
            return;
        }

        _isOn = on;
        OnPropertyChanged(nameof(IsOn));
        Write(value);
    }

    protected override void Apply(FeatureValue value) => _isOn = value.Value is { } v && v == ValueFor(true);

    private uint? ValueFor(bool on) =>
        Definition.KnownOptions.FirstOrDefault(o => o.Key.EndsWith(on ? ".on" : ".off", StringComparison.Ordinal))?.Value;
}
