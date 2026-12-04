using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using VlcAlHulm.Generated;

namespace VlcAlHulm.Controls;

/// <summary>
/// For developers only (plan 1, note 13): every icon at 16, 20 and 24px with its name, over the whole
/// window, to check that the line weight stays the same at each size. Shown when the environment
/// variable VLCALHULM_ICON_SHEET is 1; users never see it.
/// </summary>
public sealed partial class IconSheet : UserControl
{
    public static bool Requested => Environment.GetEnvironmentVariable("VLCALHULM_ICON_SHEET") == "1";

    public IconSheet()
    {
        var panel = new VariableSizedWrapGrid { Orientation = Orientation.Horizontal, ItemWidth = 150, ItemHeight = 56 };
        // VIcon's static constructor registers the hand-drawn icons before the list is read.
        _ = new VIcon();
        foreach (var name in IconData.All.Keys.Order(StringComparer.Ordinal))
        {
            var row = new StackPanel { Spacing = 2, Margin = new Thickness(6) };
            var icons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            foreach (var size in new[] { 16.0, 20, 24 }) icons.Children.Add(new VIcon { Glyph = name, Size = size, VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(icons);
            row.Children.Add(new TextBlock { Text = name, FontSize = 11, Foreground = Theme.Brush(this, "FG.A3.Brush") });
            panel.Children.Add(row);
        }
        Content = new ScrollViewer { Content = panel, Padding = new Thickness(16), Background = Theme.Brush(this, "BG.B2.Brush") };
    }
}
