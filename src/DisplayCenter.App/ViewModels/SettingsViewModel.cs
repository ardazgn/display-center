using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using DisplayCenter.App.Localization;
using DisplayCenter.App.Services;
using DisplayCenter.Core.Settings;

namespace DisplayCenter.App.ViewModels;

/// <summary>One entry of the "Profile at start" list; a null id is "None".</summary>
internal sealed class ProfileChoice(string? id) : ObservableObject
{
    private string _label = "";

    public string? Id { get; } = id;

    public string Label
    {
        get => _label;
        set => SetProperty(ref _label, value);
    }

    public override string ToString() => Label;
}

internal sealed class SettingsViewModel : ObservableObject
{
    private static readonly string[] LanguageKeys =
        ["Settings.LanguageAuto", "Settings.LanguageEn", "Settings.LanguageTr"];

    private static readonly string[] ThemeKeys =
        ["Settings.ThemeAuto", "Settings.ThemeLight", "Settings.ThemeDark"];

    private readonly ViewModelContext _context;

    private readonly StartupService _startup;

    private readonly ProfileService _profiles;

    public SettingsViewModel(
        ViewModelContext context, StartupService startup, ProfileService profiles, ShortcutsViewModel shortcuts)
    {
        _context = context;
        _startup = startup;
        _profiles = profiles;
        Shortcuts = shortcuts;
        Languages = [.. Enum.GetValues<LanguageChoice>().Select(v => new OptionItem((uint)v))];
        Themes = [.. Enum.GetValues<ThemeChoice>().Select(v => new OptionItem((uint)v))];
        Localizer.Instance.LanguageChanged += (_, _) => Label();
        profiles.Changed += (_, _) => ListProfiles();
        Label();
    }

    public ShortcutsViewModel Shortcuts { get; }

    private AppSettings Current => _context.Settings.Current;

    public ObservableCollection<OptionItem> Languages { get; }

    public ObservableCollection<OptionItem> Themes { get; }

    public OptionItem Language => Languages[(int)Current.Language];

    public OptionItem Theme => Themes[(int)Current.Theme];

    /// <summary>"None", then the profiles in their order.</summary>
    public ObservableCollection<ProfileChoice> StartupProfiles { get; } = [new ProfileChoice(null)];

    /// <summary>"None" also for a profile that is not there.</summary>
    public ProfileChoice StartupProfile =>
        StartupProfiles.FirstOrDefault(c => c.Id == Current.StartupProfile) ?? StartupProfiles[0];

    public bool HasProfiles => _profiles.Profiles.Count > 0;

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

    /// <summary>Only remembered: it is applied from the next start on.</summary>
    public void SetStartupProfile(ProfileChoice choice) => Change(s => s with { StartupProfile = choice.Id });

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

        ListProfiles();
    }

    /// <summary>Brings the list up to date without touching what is stored.</summary>
    private void ListProfiles()
    {
        var choices = _profiles.Profiles
            .Select(p => StartupProfiles.FirstOrDefault(c => c.Id == p.Id) ?? new ProfileChoice(p.Id))
            .Prepend(StartupProfiles[0])
            .ToList();
        if (!choices.SequenceEqual(StartupProfiles))
        {
            // "None" stays in place, so the picker always has something to show.
            while (StartupProfiles.Count > 1)
            {
                StartupProfiles.RemoveAt(StartupProfiles.Count - 1);
            }

            foreach (var choice in choices.Skip(1))
            {
                StartupProfiles.Add(choice);
            }
        }

        StartupProfiles[0].Label = Localizer.Instance["Settings.StartupProfileNone"];
        for (int i = 0; i < _profiles.Profiles.Count; i++)
        {
            StartupProfiles[i + 1].Label = _profiles.Profiles[i].Name;
        }

        OnPropertyChanged(string.Empty);
    }
}
