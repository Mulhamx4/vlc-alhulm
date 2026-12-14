using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace VlcAlHulm.Controls;

/// <summary>The crumbs of a folder path, shared by the library's header and the file browser (plan 5, C3).</summary>
internal static class Crumbs
{
    /// <summary>The small play triangle between crumbs, like the design's separators.</summary>
    public static VIcon Separator(FrameworkElement root) => new()
    {
        Glyph = "crumb", // mirrors in right-to-left: points the way the crumbs read
        Size = 10,
        Foreground = Theme.Brush(root, "FG.A3.Brush"),
        VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>A crumb: goes to its folder by <paramref name="go"/>; the last one (where you are) is bold and not a link.</summary>
    public static Button Button(FrameworkElement root, string name, string path, bool last, double maxWidth, Action<string> go)
    {
        var crumb = new Button
        {
            Style = (Style)Application.Current.Resources["IconButton"],
            Padding = new Thickness(2, 0, 2, 0),
            Content = new TextBlock
            {
                Text = name,
                FontSize = 16,
                MaxWidth = maxWidth,
                TextTrimming = TextTrimming.CharacterEllipsis,
                FontFamily = AppFonts.Current,
                FontWeight = last ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
            },
            IsHitTestVisible = !last && path.Length > 0,
        };
        if (last) crumb.Foreground = Theme.Brush(root, "Text.Strong.Brush");
        crumb.Click += (_, _) => go(path);
        return crumb;
    }
}
