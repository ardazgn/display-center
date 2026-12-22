using System.ComponentModel;
using System.Globalization;
using System.Resources;
using System.Windows.Data;
using System.Windows.Markup;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Settings;

namespace DisplayCenter.App.Localization;

/// <summary>
/// All user-visible text. XAML binds to the indexer through <see cref="LocExtension"/>, so that a language
/// change updates open windows at once.
/// </summary>
internal sealed class Localizer : INotifyPropertyChanged
{
    private static readonly CultureInfo SystemLanguage = CultureInfo.CurrentUICulture;

    internal static ResourceManager Resources { get; } =
        new("DisplayCenter.App.Localization.Strings", typeof(Localizer).Assembly);

    public static Localizer Instance { get; } = new();

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised after the language changed, for text built in code.</summary>
    public event EventHandler? LanguageChanged;

    public CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("en-US");

    public string this[string key] => Resources.GetString(key, Culture) ?? key;

    public string Format(string key, params object[] args) => string.Format(Culture, this[key], args);

    public static CultureInfo CultureFor(LanguageChoice choice, CultureInfo system)
    {
        bool turkish = choice == LanguageChoice.Tr
            || (choice == LanguageChoice.Auto && system.TwoLetterISOLanguageName == "tr");
        return CultureInfo.GetCultureInfo(turkish ? "tr-TR" : "en-US");
    }

    public void Apply(LanguageChoice choice)
    {
        var culture = CultureFor(choice, SystemLanguage);
        if (culture.Name == Culture.Name)
        {
            return;
        }

        Culture = culture;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(Binding.IndexerName));
        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    public string FeatureName(FeatureDefinition definition) => this["Feature." + definition.Id];

    /// <summary>The name of a value; values nobody has named show their number.</summary>
    public string OptionName(EnumOption option) =>
        option.Key.EndsWith(".unknown", StringComparison.Ordinal)
            ? Unknown(option.Value)
            : this["Option." + option.Key];

    public string Unknown(uint value) =>
        Format("Common.Unknown", "0x" + value.ToString(value > 0xFF ? "X4" : "X2", CultureInfo.InvariantCulture));
}

/// <summary>{l:Loc Some.Key}: localized text that follows the current language.</summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class LocExtension : MarkupExtension
{
    public LocExtension()
    {
    }

    public LocExtension(string key) => Key = key;

    [ConstructorArgument("key")]
    public string Key { get; set; } = "";

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding($"[{Key}]") { Source = Localizer.Instance, Mode = BindingMode.OneWay }
            .ProvideValue(serviceProvider);
}
