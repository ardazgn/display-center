using System.Windows;
using DisplayCenter.App.Views;

namespace DisplayCenter.App.Services;

internal static class UiResources
{
    /// <summary>Adds the control styles and row templates. The theme dictionary must be in place first.</summary>
    public static void Load(Application application)
    {
        var dictionaries = application.Resources.MergedDictionaries;
        dictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("/DisplayCenter;component/Themes/Controls.xaml", UriKind.Relative),
        });
        dictionaries.Add(new FeatureTemplates());
    }
}
