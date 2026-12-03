using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace VlcAlHulm.Controls;

/// <summary>Looks up the Figma colour tokens (Themes/Tokens.g.xaml) from code for the element's current theme.</summary>
internal static class Theme
{
    public static Brush Brush(FrameworkElement element, string key)
    {
        var themeKey = element.ActualTheme == ElementTheme.Light ? "Light" : "Dark";
        foreach (var dictionary in Application.Current.Resources.MergedDictionaries)
        {
            if (dictionary.ThemeDictionaries.TryGetValue(themeKey, out var theme)
                && theme is ResourceDictionary rd
                && rd.TryGetValue(key, out var value)
                && value is Brush brush)
            {
                return brush;
            }
        }
        return new SolidColorBrush(Microsoft.UI.Colors.Magenta); // makes a missing token obvious
    }
}
