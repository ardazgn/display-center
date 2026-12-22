using System.Security;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using DisplayCenter.Core.Settings;
using Microsoft.Win32;

namespace DisplayCenter.App.Services;

/// <summary>Swaps the colour dictionary; everything refers to it with DynamicResource.</summary>
internal sealed class ThemeManager : IDisposable
{
    private readonly ResourceDictionary _resources;
    private readonly Dispatcher _dispatcher;
    private ThemeChoice _choice = ThemeChoice.Auto;
    private ResourceDictionary? _current;
    private string? _name;

    public ThemeManager(Application application)
    {
        _resources = application.Resources;
        _dispatcher = application.Dispatcher;
        SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
    }

    public event EventHandler? Changed;

    public bool IsDark { get; private set; }

    public Color Background => (Color)((SolidColorBrush)_resources["BgBrush"]).GetValue(SolidColorBrush.ColorProperty);

    public void Apply(ThemeChoice choice)
    {
        _choice = choice;
        bool dark = choice == ThemeChoice.Dark || (choice == ThemeChoice.Auto && SystemUsesDark());
        string name = SystemParameters.HighContrast ? "HighContrast" : dark ? "Dark" : "Light";
        if (name == _name)
        {
            return;
        }

        var dictionary = new ResourceDictionary
        {
            Source = new Uri($"/DisplayCenter;component/Themes/{name}.xaml", UriKind.Relative),
        };
        if (_current is not null)
        {
            _resources.MergedDictionaries.Remove(_current);
        }

        _resources.MergedDictionaries.Insert(0, dictionary);
        _current = dictionary;
        _name = name;
        IsDark = SystemParameters.HighContrast ? IsDarkColor(SystemColors.WindowColor) : dark;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose() => SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;

    private static bool IsDarkColor(Color c) => (0.299 * c.R) + (0.587 * c.G) + (0.114 * c.B) < 128;

    private static bool SystemUsesDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int value && value == 0;
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or System.IO.IOException)
        {
            return false;
        }
    }

    private void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e) =>
        _dispatcher.BeginInvoke(() => Apply(_choice));
}
