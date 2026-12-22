using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DisplayCenter.App.Localization;
using DisplayCenter.App.Services;
using DisplayCenter.Core.Discovery;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Sessions;

namespace DisplayCenter.App.ViewModels;

internal enum SectionKind
{
    Picture,
    Color,
    Input,
    Sound,
    Asus,
}

/// <summary>One card of a monitor page.</summary>
internal sealed class SectionViewModel(SectionKind kind) : ObservableObject
{
    public SectionKind Kind { get; } = kind;

    public string Title => ViewModelContext.Text["Section." + Kind];

    public ObservableCollection<FeatureViewModel> Rows { get; } = [];

    /// <summary>Rows kept behind the "Advanced" expander.</summary>
    public ObservableCollection<FeatureViewModel> AdvancedRows { get; } = [];

    public bool HasAdvanced => AdvancedRows.Any(r => r.IsVisible);

    public bool IsVisible => Rows.Concat(AdvancedRows).Any(r => r.IsVisible);

    public void Refresh() => OnPropertyChanged(string.Empty);
}

internal sealed record AboutItem(string Label, string Value);

internal sealed class MonitorViewModel : ObservableObject
{
    private static readonly string[] AdvancedIds =
        [FeatureCatalog.Ids.RedGain, FeatureCatalog.Ids.GreenGain, FeatureCatalog.Ids.BlueGain];

    private readonly ViewModelContext _context;
    private readonly Dictionary<string, FeatureViewModel> _features = [];
    private bool _copied;

    public MonitorViewModel(ViewModelContext context, ManagedMonitor managed)
    {
        _context = context;
        Managed = managed;
        CopyCapabilitiesCommand = new RelayCommand(CopyCapabilities);
        Sync();
    }

    public ManagedMonitor Managed { get; }

    public string Name
    {
        get
        {
            string name = Managed.Info.FriendlyName.Length > 0 ? Managed.Info.FriendlyName : Managed.Id.Model;
            return Managed.Id.IsAsus && !name.StartsWith("ASUS", StringComparison.OrdinalIgnoreCase)
                ? "ASUS " + name
                : name;
        }
    }

    private static Localizer Text => ViewModelContext.Text;

    public string ConnectionName => Text["Connection." + Managed.Info.Connection];

    public bool IsLoading => Managed.Status == MonitorStatus.Loading;

    public bool IsReady => Managed.Status == MonitorStatus.Ready;

    public bool IsNotResponding => Managed.Status == MonitorStatus.NotResponding;

    /// <summary>The line under the name in the navigation.</summary>
    public string StatusText => Managed.Status switch
    {
        MonitorStatus.Loading => Text["Monitor.Loading"],
        MonitorStatus.NotResponding => Text["Monitor.NotRespondingShort"],
        _ => ConnectionName,
    };

    public ObservableCollection<SectionViewModel> Sections { get; } = [];

    public RangeFeatureViewModel? Brightness => Find<RangeFeatureViewModel>(FeatureCatalog.Ids.Brightness);

    public ChoiceFeatureViewModel? Input => Find<ChoiceFeatureViewModel>(FeatureCatalog.Ids.Input);

    public bool HasBrightness => IsReady && Brightness is { IsVisible: true };

    public bool HasInput => IsReady && Input is { IsVisible: true };

    public IReadOnlyList<AboutItem> About => BuildAbout();

    public string? Capabilities => Managed.Session.Capabilities?.Raw;

    public bool HasCapabilities => Capabilities is not null;

    public IRelayCommand CopyCapabilitiesCommand { get; }

    public string CopyLabel => Text[_copied ? "Common.Copied" : "Common.Copy"];

    public FeatureViewModel? Feature(string id) => _features.GetValueOrDefault(id);

    private T? Find<T>(string id)
        where T : FeatureViewModel => Feature(id) as T;

    /// <summary>Takes over one changed setting. Writes nothing.</summary>
    public void Update(string featureId)
    {
        if (Managed.Session.GetFeature(featureId) is not { } value || !IsShown(value))
        {
            return;
        }

        if (_features.TryGetValue(featureId, out var feature))
        {
            bool wasVisible = feature.IsVisible;
            feature.Update(value);
            if (wasVisible != feature.IsVisible)
            {
                RefreshLayout();
            }
        }
        else
        {
            Sync();
        }
    }

    /// <summary>Takes over everything the session knows. Writes nothing.</summary>
    public void Sync()
    {
        var values = Managed.Session.Features.Where(IsShown).ToList();
        foreach (var value in values)
        {
            if (_features.TryGetValue(value.Id, out var feature))
            {
                feature.Update(value);
            }
            else
            {
                Add(value);
            }
        }

        var present = values.Select(v => v.Id).ToHashSet();
        foreach (var id in _features.Keys.Where(id => !present.Contains(id)).ToList())
        {
            foreach (var section in Sections)
            {
                section.Rows.Remove(_features[id]);
                section.AdvancedRows.Remove(_features[id]);
            }

            _features.Remove(id);
        }

        RefreshLayout();
    }

    public void Retranslate()
    {
        foreach (var feature in _features.Values)
        {
            feature.Retranslate();
        }

        RefreshLayout();
    }

    private bool IsShown(FeatureValue value) => value.IsVerified || _context.Settings.Current.ShowExperimental;

    private void RefreshLayout()
    {
        foreach (var section in Sections)
        {
            section.Refresh();
        }

        OnPropertyChanged(string.Empty);
    }

    private void Add(FeatureValue value)
    {
        FeatureViewModel feature = value.Definition.Kind switch
        {
            FeatureKind.Range => new RangeFeatureViewModel(_context, this, value),
            FeatureKind.Switch => new SwitchFeatureViewModel(_context, this, value),
            _ => new ChoiceFeatureViewModel(_context, this, value),
        };
        _features.Add(value.Id, feature);

        var kind = SectionFor(value.Definition);
        var section = Sections.FirstOrDefault(s => s.Kind == kind);
        if (section is null)
        {
            section = new SectionViewModel(kind);
            int at = Sections.Count(s => s.Kind < kind);
            Sections.Insert(at, section);
        }

        var rows = AdvancedIds.Contains(value.Id) ? section.AdvancedRows : section.Rows;
        rows.Add(feature);
    }

    private static SectionKind SectionFor(FeatureDefinition definition) => definition.Id switch
    {
        _ when definition.IsAsus => SectionKind.Asus,
        FeatureCatalog.Ids.ColorPreset or FeatureCatalog.Ids.RedGain or FeatureCatalog.Ids.GreenGain
            or FeatureCatalog.Ids.BlueGain => SectionKind.Color,
        FeatureCatalog.Ids.Input => SectionKind.Input,
        FeatureCatalog.Ids.Volume or FeatureCatalog.Ids.Mute => SectionKind.Sound,
        _ => SectionKind.Picture,
    };

    private List<AboutItem> BuildAbout()
    {
        var info = Managed.Info;
        var items = new List<AboutItem>
        {
            new(Text["About.Model"], info.FriendlyName.Length > 0 ? $"{info.FriendlyName} ({info.Id.Model})" : info.Id.Model),
            new(Text["About.Connection"], ConnectionName),
        };
        if (info.RefreshRate > 0)
        {
            items.Add(new(Text["About.RefreshRate"], Text.Format("About.RefreshValue", Math.Round(info.RefreshRate))));
        }

        if (Managed.Resolution is { } r)
        {
            items.Add(new(Text["About.Resolution"], $"{r.Width} × {r.Height}"));
        }

        if (Managed.Session.Capabilities?.MccsVersion is { } version)
        {
            items.Add(new(Text["About.Mccs"], version));
        }

        return items;
    }

    private void CopyCapabilities()
    {
        if (Capabilities is { } raw && _context.Clipboard.SetText(raw))
        {
            _copied = true;
            OnPropertyChanged(nameof(CopyLabel));
        }
    }
}
