using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DisplayCenter.Core.Overlay;

namespace DisplayCenter.App.ViewModels;

// The rows the screen tools are made of. Each reads and writes a setting through delegates, so that another
// overlay can use them for its own settings.

/// <summary>One labelled setting of a card.</summary>
internal abstract class SettingRowViewModel(string cardKey, string labelKey) : ObservableObject
{
    private readonly Func<bool>? _enabled;

    protected SettingRowViewModel(string cardKey, string labelKey, Func<bool>? enabled)
        : this(cardKey, labelKey) => _enabled = enabled;

    public string Label => ViewModelContext.Text[labelKey];

    /// <summary>The same label is on several cards, so a screen reader hears the card too.</summary>
    public string AccessibleName => $"{ViewModelContext.Text[cardKey]}, {Label}";

    public bool IsEnabled => _enabled?.Invoke() ?? true;

    public virtual void Refresh() => OnPropertyChanged(string.Empty);
}

internal sealed class SliderSettingViewModel(
    string cardKey,
    string labelKey,
    int minimum,
    int maximum,
    Func<int> get,
    Action<int> set,
    Func<bool>? enabled = null) : SettingRowViewModel(cardKey, labelKey, enabled)
{
    public double Minimum => minimum;

    public double Maximum => maximum;

    public double Value => get();

    public string ValueText => get().ToString(ViewModelContext.Text.Culture);

    public void SetFromUser(double value)
    {
        set((int)Math.Round(value));
        Refresh();
    }
}

internal sealed class NumberSettingViewModel(
    string cardKey, string labelKey, int minimum, int maximum, Func<int> get, Action<int> set)
    : SettingRowViewModel(cardKey, labelKey)
{
    public int Minimum => minimum;

    public int Maximum => maximum;

    public int Value => get();

    public void SetFromUser(int value)
    {
        set(value);
        Refresh();
    }
}

internal sealed class ToggleSettingViewModel(
    string cardKey, string labelKey, Func<bool> get, Action<bool> set, Func<bool>? enabled = null)
    : SettingRowViewModel(cardKey, labelKey, enabled)
{
    public bool IsOn => get();

    public void SetFromUser(bool on)
    {
        set(on);
        Refresh();
    }
}

/// <summary>A dropdown; the items are numbered from zero.</summary>
internal sealed class ChoiceSettingViewModel : SettingRowViewModel
{
    private readonly Func<IReadOnlyList<string>> _labels;
    private readonly Func<int> _get;
    private readonly Action<int> _set;

    public ChoiceSettingViewModel(
        string cardKey, string labelKey, Func<IReadOnlyList<string>> labels, Func<int> get, Action<int> set)
        : base(cardKey, labelKey)
    {
        _labels = labels;
        _get = get;
        _set = set;
        Refresh();
    }

    public ObservableCollection<OptionItem> Options { get; } = [];

    public OptionItem? Selected => _get() is var i && i >= 0 && i < Options.Count ? Options[i] : null;

    public void PickFromUser(OptionItem item)
    {
        _set((int)item.Value);
        Refresh();
    }

    public override void Refresh()
    {
        var labels = _labels();
        while (Options.Count > labels.Count)
        {
            Options.RemoveAt(Options.Count - 1);
        }

        for (int i = 0; i < labels.Count; i++)
        {
            if (i == Options.Count)
            {
                Options.Add(new OptionItem((uint)i) { Label = labels[i] });
            }
            else
            {
                Options[i].Label = labels[i];
            }
        }

        base.Refresh();
    }
}

internal sealed class ColorSwatchViewModel : ObservableObject
{
    private readonly ColorSettingViewModel _owner;
    private readonly string _key;

    public ColorSwatchViewModel(ColorSettingViewModel owner, string key, OverlayColor color)
    {
        _owner = owner;
        _key = key;
        Hex = color.ToString();
        PickCommand = new RelayCommand(() => owner.Pick(Hex));
    }

    public string Hex { get; }

    public string Name => ViewModelContext.Text["Tools.Color." + _key];

    public bool IsSelected => _owner.Hex == Hex;

    public IRelayCommand PickCommand { get; }

    public void Refresh() => OnPropertyChanged(string.Empty);
}

/// <summary>Preset colours and a box for any other as #RRGGBB.</summary>
internal sealed class ColorSettingViewModel : SettingRowViewModel
{
    private readonly Func<string> _get;
    private readonly Action<string> _set;

    public ColorSettingViewModel(
        string cardKey,
        string labelKey,
        Func<string> get,
        Action<string> set,
        IReadOnlyList<(string Key, OverlayColor Color)>? presets = null)
        : base(cardKey, labelKey)
    {
        _get = get;
        _set = set;
        Swatches = [.. (presets ?? OverlayColor.Presets).Select(p => new ColorSwatchViewModel(this, p.Key, p.Color))];
    }

    public IReadOnlyList<ColorSwatchViewModel> Swatches { get; }

    public string Hex => _get();

    public string HexName => $"{AccessibleName}, {ViewModelContext.Text["Tools.Hex"]}";

    /// <summary>What was typed. Anything that is not a colour leaves the setting as it was.</summary>
    public void Pick(string text)
    {
        if (OverlayColor.TryParse(text, out var color))
        {
            _set(color.ToString());
        }

        Refresh();
    }

    public override void Refresh()
    {
        base.Refresh();
        foreach (var swatch in Swatches ?? [])
        {
            swatch.Refresh();
        }
    }
}

/// <summary>A choice ahead of the monitors that means none of them in particular.</summary>
internal sealed record ExtraMonitorChoice(string LabelKey, Func<bool> IsChosen, Action<bool> Choose);

/// <summary>Which monitor: the primary one, or a named one.</summary>
internal static class MonitorChoice
{
    public static ChoiceSettingViewModel Create(
        string cardKey,
        Func<IReadOnlyList<OverlayScreen>> screens,
        Func<string?> get,
        Action<string?> set,
        ExtraMonitorChoice? extra = null)
    {
        int skip = extra is null ? 0 : 1;

        // The stored monitor gets an entry of its own while it is not connected.
        bool Absent() => get() is { } key && screens().All(s => s.Key != key);

        IReadOnlyList<string> Labels()
        {
            var text = ViewModelContext.Text;
            var labels = new List<string>();
            if (extra is not null)
            {
                labels.Add(text[extra.LabelKey]);
            }

            labels.Add(text["Tools.PrimaryMonitor"]);
            var all = screens();
            for (int i = 0; i < all.Count; i++)
            {
                var s = all[i];
                labels.Add($"{i + 1}. {s.Name} ({s.Bounds.Width} × {s.Bounds.Height})");
            }

            if (Absent())
            {
                labels.Add(text["Tools.MonitorAbsent"]);
            }

            return labels;
        }

        int Index()
        {
            if (extra?.IsChosen() == true)
            {
                return 0;
            }

            if (get() is not { } key)
            {
                return skip;
            }

            var all = screens();
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].Key == key)
                {
                    return skip + i + 1;
                }
            }

            return skip + all.Count + 1;
        }

        void Pick(int index)
        {
            if (extra is not null)
            {
                extra.Choose(index == 0);
                if (index == 0)
                {
                    return;
                }
            }

            var all = screens();
            int chosen = index - skip;
            if (chosen <= all.Count)
            {
                set(chosen == 0 ? null : all[chosen - 1].Key);
            }
        }

        return new ChoiceSettingViewModel(cardKey, "Tools.Monitor", Labels, Index, Pick);
    }
}

/// <summary>Where a panel goes: one of nine places, moved by pixels, on a monitor.</summary>
internal sealed class PlacementViewModel
{
    public PlacementViewModel(
        string cardKey,
        Func<IReadOnlyList<OverlayScreen>> screens,
        Func<OverlayPlacement> get,
        Action<OverlayPlacement> set,
        ExtraMonitorChoice? extra = null)
    {
        Monitor = MonitorChoice.Create(
            cardKey, screens, () => get().Monitor, m => set(get() with { Monitor = m }), extra);
        Anchor = new ChoiceSettingViewModel(
            cardKey,
            "Tools.Position",
            () => [.. Enum.GetValues<OverlayAnchor>().Select(a => ViewModelContext.Text[$"Tools.Anchor.{a}"])],
            () => (int)get().Anchor,
            i => set(get() with { Anchor = (OverlayAnchor)i }));
        const int Most = OverlayPlacement.MaximumOffset;
        X = new NumberSettingViewModel(
            cardKey, "Tools.OffsetX", -Most, Most, () => get().OffsetX, v => set(get() with { OffsetX = v }));
        Y = new NumberSettingViewModel(
            cardKey, "Tools.OffsetY", -Most, Most, () => get().OffsetY, v => set(get() with { OffsetY = v }));
    }

    public ChoiceSettingViewModel Monitor { get; }

    public ChoiceSettingViewModel Anchor { get; }

    public NumberSettingViewModel X { get; }

    public NumberSettingViewModel Y { get; }

    public void Refresh()
    {
        Monitor.Refresh();
        Anchor.Refresh();
        X.Refresh();
        Y.Refresh();
    }
}
