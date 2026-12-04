using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace VlcAlHulm.Controls;

/// <summary>
/// The app's font (plan 4, U6): Inter for Latin text, then the chosen Arabic font, all shipped in
/// Assets/Fonts (OFL, see OFL.txt). Inter has no Arabic letters, so Arabic falls through to the next
/// family in the chain, also inside a line that mixes both. Segoe UI stays last for anything else.
/// </summary>
internal static class AppFonts
{
    /// <summary>Settings › Interface › Skin › "Arabic font".</summary>
    public const string Setting = "interface/arabic-font";

    public static readonly string[] Arabic = ["IBM Plex Sans Arabic", "Noto Sans Arabic", "Readex Pro"];

    /// <summary>The font chain in use; code that builds text reads it here.</summary>
    public static FontFamily Current { get; private set; } = Chain(Arabic[0]);

    private static FontFamily Chain(string arabic)
    {
        var family = Array.IndexOf(Arabic, arabic) >= 0 ? arabic : Arabic[0];
        var file = family switch
        {
            "Noto Sans Arabic" => "NotoSansArabic.ttf",
            "Readex Pro" => "ReadexPro.ttf",
            _ => "IBMPlexSansArabic.ttc", // Light, Regular, Medium and SemiBold in one collection
        };
        return new FontFamily($"ms-appx:///Assets/Fonts/Inter.ttf#Inter, ms-appx:///Assets/Fonts/{file}#{family}, Segoe UI Variable Text, Segoe UI");
    }

    /// <summary>
    /// Switches the Arabic font: the styles' "AppFont" and the stock controls'
    /// "ContentControlThemeFontFamily" (theme resources, so what is built next takes the new chain),
    /// and the text already on screen under <paramref name="root"/> and in its open popups.
    /// </summary>
    public static void Set(string? arabic, FrameworkElement? root)
    {
        var old = Current;
        var font = Chain(arabic ?? Arabic[0]);
        Current = font;
        foreach (var dictionary in Application.Current.Resources.MergedDictionaries)
        {
            foreach (var theme in dictionary.ThemeDictionaries.Values.OfType<ResourceDictionary>())
            {
                if (!theme.ContainsKey("AppFont")) continue;
                theme["AppFont"] = font;
                theme["ContentControlThemeFontFamily"] = font;
            }
        }
        if (root is null || font.Source == old.Source) return;
        Swap(root, old.Source, font);
        if (root.XamlRoot is null) return;
        foreach (var popup in VisualTreeHelper.GetOpenPopupsForXamlRoot(root.XamlRoot))
        {
            if (popup.Child is { } child) Swap(child, old.Source, font);
        }
    }

    private static void Swap(DependencyObject node, string old, FontFamily font)
    {
        switch (node)
        {
            case TextBlock text when text.FontFamily?.Source == old: text.FontFamily = font; break;
            case RichTextBlock rich when rich.FontFamily?.Source == old: rich.FontFamily = font; break;
            case Control control when control.FontFamily?.Source == old: control.FontFamily = font; break;
            case ContentPresenter presenter when presenter.FontFamily?.Source == old: presenter.FontFamily = font; break;
        }
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) Swap(VisualTreeHelper.GetChild(node, i), old, font);
    }
}
