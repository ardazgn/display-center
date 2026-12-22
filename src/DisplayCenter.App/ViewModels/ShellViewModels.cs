using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DisplayCenter.App.Localization;

namespace DisplayCenter.App.ViewModels;

/// <summary>The in-window question asked before the monitor leaves this PC.</summary>
internal sealed class ConfirmationViewModel : ObservableObject
{
    private readonly Func<string> _title;
    private readonly Func<string> _body;

    public ConfirmationViewModel(Func<string> title, Func<string> body, Action confirm, Action cancel)
    {
        _title = title;
        _body = body;
        ConfirmCommand = new RelayCommand(confirm);
        CancelCommand = new RelayCommand(cancel);
    }

    public string Title => _title();

    public string Body => _body();

    public IRelayCommand ConfirmCommand { get; }

    public IRelayCommand CancelCommand { get; }

    public void Retranslate() => OnPropertyChanged(string.Empty);
}

/// <summary>A window: the monitors plus its own confirmation overlay.</summary>
internal abstract class ShellViewModel : ObservableObject
{
    private ConfirmationViewModel? _confirmation;

    protected ShellViewModel(MonitorsViewModel monitors)
    {
        Monitors = monitors;
        Localizer.Instance.LanguageChanged += (_, _) => Confirmation?.Retranslate();
    }

    public MonitorsViewModel Monitors { get; }

    public ConfirmationViewModel? Confirmation
    {
        get => _confirmation;
        private set
        {
            if (SetProperty(ref _confirmation, value))
            {
                OnPropertyChanged(nameof(IsConfirming));
            }
        }
    }

    public bool IsConfirming => Confirmation is not null;

    /// <summary>The user picked a value. Asks first where the write policy demands it.</summary>
    public void Choose(ChoiceFeatureViewModel feature, OptionItem item)
    {
        if (!feature.IsChange(item) || !feature.NeedsConfirmation(item.Value))
        {
            feature.SetFromUser(item);
            return;
        }

        CancelConfirmation();
        var text = Localizer.Instance;
        bool leavesThisPc = item.Value != feature.ThisPcValue;
        Confirmation = new ConfirmationViewModel(
            () => text.Format("Input.ConfirmTitle", feature.Monitor.Name, item.Label),
            () => text[leavesThisPc ? "Input.ConfirmBody" : "Input.ConfirmBodyOther"],
            confirm: () =>
            {
                Confirmation = null;
                feature.SetFromUser(item, confirmed: true);
            },
            cancel: () =>
            {
                Confirmation = null;
                feature.Revert();
            });
    }

    public void CancelConfirmation() => Confirmation?.CancelCommand.Execute(null);
}

internal sealed class FlyoutViewModel(MonitorsViewModel monitors) : ShellViewModel(monitors);

internal sealed class MainViewModel : ShellViewModel
{
    private object? _page;
    private string? _pageKey;

    public MainViewModel(MonitorsViewModel monitors, SettingsViewModel settings)
        : base(monitors)
    {
        Settings = settings;
        monitors.Items.CollectionChanged += (_, _) => KeepSelection();
        KeepSelection();
    }

    public SettingsViewModel Settings { get; }

    /// <summary>A <see cref="MonitorViewModel"/> or the <see cref="SettingsViewModel"/>.</summary>
    public object? Page
    {
        get => _page;
        set
        {
            // The navigation list reports null while its items are rebuilt.
            if (value is null)
            {
                return;
            }

            CancelConfirmation();
            _pageKey = (value as MonitorViewModel)?.Managed.Key;
            if (SetProperty(ref _page, value))
            {
                OnPropertyChanged(nameof(SelectedMonitor));
                OnPropertyChanged(nameof(IsSettings));
            }
        }
    }

    public MonitorViewModel? SelectedMonitor
    {
        get => Page as MonitorViewModel;
        set => Page = value;
    }

    public bool IsSettings => Page is SettingsViewModel;

    public void ShowSettings() => Page = Settings;

    private void KeepSelection()
    {
        // A rescan rebuilds the list in steps; wait until it has items again.
        if (IsSettings)
        {
            return;
        }

        var next = Monitors.Items.FirstOrDefault(m => m.Managed.Key == _pageKey) ?? Monitors.Items.FirstOrDefault();
        if (next is not null)
        {
            _page = next;
            _pageKey ??= next.Managed.Key;
        }
        else if (Monitors.Items.Count == 0)
        {
            _page = null;
        }

        OnPropertyChanged(nameof(Page));
        OnPropertyChanged(nameof(SelectedMonitor));
    }
}
