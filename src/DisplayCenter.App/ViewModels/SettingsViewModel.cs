using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using DisplayCenter.App.Localization;
using DisplayCenter.App.Services;
using DisplayCenter.Core.Settings;

namespace DisplayCenter.App.ViewModels;

internal sealed class SettingsViewModel : ObservableObject
{
    private static readonly string[] LanguageKeys =
        ["Settings.LanguageAuto", "Settings.LanguageEn", "Settings.LanguageTr"];

    private static readonly string[] ThemeKeys =
        ["Settings.ThemeAuto", "Settings.ThemeLight", "Settings.ThemeDark"];

    private readonly ViewModelContext _context;

    private readonly StartupService _startup;

    public SettingsViewModel(ViewModelContext context, StartupService startup, ShortcutsViewModel shortcuts)
    {
        _context = context;
        _startup = startup;
        Shortcuts = shortcuts;
        Languages = [.. Enum.GetValues<LanguageChoice>().Select(v => new OptionItem((uint)v))];
        Themes = [.. Enum.GetValues<ThemeChoice>().Select(v => new OptionItem((uint)v))];
        Localizer.Instance.LanguageChanged += (_, _) => Label();
        Label();
    }

    public ShortcutsViewModel Shortcuts { get; }

    private AppSettings Current => _context.Settings.Current;

    public ObservableCollection<OptionItem> Languages { get; }

    public ObservableCollection<OptionItem> Themes { get; }

    public OptionItem Language => Languages[(int)Current.Language];

    public OptionItem Theme => Themes[(int)Current.Theme];

    public double BrightnessStep => Current.BrightnessStep;

    public string BrightnessStepText => Current.BrightnessStep.ToString(CultureInfo.InvariantCulture);

    public bool ShowExperimental => Current.ShowExperimental;

    public bool ShowHud => Current.ShowHud;

    /// <summary>What the registry says, not what was last clicked here.</summary>
    public bool StartWithWindows => _startup.State == StartupState.On;

    public bool CanChangeStartup => _startup.State is StartupState.On or StartupState.Off;

    public string? StartupMessage => _startup.State switch
    {
        StartupState.DisabledByWindows => Localizer.Instance["Settings.StartupDisabledByWindows"],
        StartupState.Unavailable => Localizer.Instance["Settings.StartupUnavailable"],
        _ => null,
    };

    public bool HasStartupMessage => StartupMessage is not null;

    public void SetStartWithWindows(bool start)
    {
        _startup.SetEnabled(start);
        RefreshStartup();
    }

    /// <summary>Task Manager may have changed it since the last look.</summary>
    public void RefreshStartup()
    {
        OnPropertyChanged(nameof(StartWithWindows));
        OnPropertyChanged(nameof(CanChangeStartup));
        OnPropertyChanged(nameof(StartupMessage));
        OnPropertyChanged(nameof(HasStartupMessage));
    }

    public void SetShowHud(bool show) => Change(s => s with { ShowHud = show });

#pragma warning disable CA1822 // Bound from XAML.
    public string VersionText => Localizer.Instance.Format(
        "Settings.Version", typeof(SettingsViewModel).Assembly.GetName().Version?.ToString(3) ?? "");
#pragma warning restore CA1822

    public void SetLanguage(OptionItem item) => Change(s => s with { Language = (LanguageChoice)item.Value });

    public void SetTheme(OptionItem item) => Change(s => s with { Theme = (ThemeChoice)item.Value });

    public void SetBrightnessStep(double step) => Change(s => s with { BrightnessStep = (int)Math.Round(step) });

    /// <summary>Sessions are reopened: whether unverified features may be written is fixed per session.</summary>
    public Task SetShowExperimentalAsync(bool show)
    {
        if (show == Current.ShowExperimental)
        {
            return Task.CompletedTask;
        }

        Change(s => s with { ShowExperimental = show });
        return _context.Monitors.RescanAsync(reopen: true);
    }

    private void Change(Func<AppSettings, AppSettings> change)
    {
        _context.Settings.Update(change);
        OnPropertyChanged(string.Empty);
    }

    private void Label()
    {
        for (int i = 0; i < Languages.Count; i++)
        {
            Languages[i].Label = Localizer.Instance[LanguageKeys[i]];
        }

        for (int i = 0; i < Themes.Count; i++)
        {
            Themes[i].Label = Localizer.Instance[ThemeKeys[i]];
        }

        OnPropertyChanged(string.Empty);
    }
}
