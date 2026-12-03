using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace VlcAlHulm.Controls;

/// <summary>Looks up the Figma colour tokens (Themes/Tokens.g.xaml) from code for the element's current theme.</summary>
internal static class Theme
{
    /// <summary>
    /// The window's resolved theme (Light or Dark), set by MainWindow. Used for elements
    /// that are built in code and not yet in the tree, whose ActualTheme is still the app's.
    /// </summary>
    public static ElementTheme Current { get; set; } = ElementTheme.Dark;

    public static Brush Brush(FrameworkElement element, string key)
    {
        var actual = element.XamlRoot is null ? Current : element.ActualTheme;
        var themeKey = actual == ElementTheme.Light ? "Light" : "Dark";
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

    private static readonly string[] AccentTokens =
        ["Accent.Main", "Accent.Bright", "Accent.Logo", "Accent.DIm", "BG.AccentBright", "BG.AccentDark"];

    private static readonly Dictionary<SolidColorBrush, Windows.UI.Color> Originals = [];

    /// <summary>
    /// Settings › General › "Accent color". Recolours the accent tokens of every theme in place
    /// (so everything that uses them follows at once): each token keeps its lightness and
    /// saturation relative to the design's orange, and takes the hue of the chosen colour.
    /// </summary>
    public static void SetAccent(Windows.UI.Color accent)
    {
        var (h, s, l) = Hsl(accent);
        foreach (var dictionary in Application.Current.Resources.MergedDictionaries)
        {
            foreach (var theme in dictionary.ThemeDictionaries.Values.OfType<ResourceDictionary>())
            {
                if (!theme.TryGetValue("Accent.Main.Brush", out var main) || main is not SolidColorBrush mainBrush) continue;
                if (!Originals.TryGetValue(mainBrush, out var designMain)) designMain = mainBrush.Color;
                var (_, s0, l0) = Hsl(designMain);
                foreach (var token in AccentTokens)
                {
                    if (!theme.TryGetValue(token + ".Brush", out var value) || value is not SolidColorBrush brush) continue;
                    if (!Originals.TryGetValue(brush, out var original)) Originals[brush] = original = brush.Color;
                    var (_, ts, tl) = Hsl(original);
                    var sat = s0 > 0 ? Math.Clamp(ts * s / s0, 0, 1) : 0;
                    var light = Math.Clamp(l0 > 0 ? tl * l / l0 : tl, 0, 1);
                    // Light-theme tints sit above the accent's lightness: keep them as tints.
                    if (tl > l0) light = Math.Clamp(1 - (1 - tl) * (1 - l) / Math.Max(0.01, 1 - l0), 0, 1);
                    brush.Color = FromHsl(h, sat, light);
                }
            }
        }
    }

    private static (double H, double S, double L) Hsl(Windows.UI.Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        double l = (max + min) / 2, d = max - min;
        if (d < 1e-9) return (0, 0, l);
        var s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
        var h = max == r ? (g - b) / d + (g < b ? 6 : 0) : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
        return (h * 60, s, l);
    }

    private static Windows.UI.Color FromHsl(double h, double s, double l)
    {
        double C(double t)
        {
            var q = l < 0.5 ? l * (1 + s) : l + s - l * s;
            var p = 2 * l - q;
            t = (t % 1 + 1) % 1;
            return t < 1 / 6.0 ? p + (q - p) * 6 * t : t < 0.5 ? q : t < 2 / 3.0 ? p + (q - p) * (2 / 3.0 - t) * 6 : p;
        }
        var hh = h / 360;
        return Windows.UI.Color.FromArgb(255, (byte)Math.Round(C(hh + 1 / 3.0) * 255), (byte)Math.Round(C(hh) * 255),
                                         (byte)Math.Round(C(hh - 1 / 3.0) * 255));
    }
}
