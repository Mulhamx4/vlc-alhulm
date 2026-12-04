using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using VlcAlHulm.Generated;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace VlcAlHulm.Controls;

/// <summary>
/// Draws one of the Figma icons (see tools/gen_icons.py) as vectors.
/// The main colour follows <see cref="Control.Foreground"/>, so a button's
/// hover/pressed/active visual states recolour it like text.
/// Usage: &lt;c:VIcon Glyph="play" /&gt; or Glyph="home.active".
/// </summary>
public sealed partial class VIcon : UserControl
{
    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(
        nameof(Glyph), typeof(string), typeof(VIcon), new PropertyMetadata(null, (d, _) => ((VIcon)d).Build()));

    public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(
        nameof(Size), typeof(double), typeof(VIcon), new PropertyMetadata(24.0, (d, _) => ((VIcon)d).ApplySize()));

    public string? Glyph
    {
        get => (string?)GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    public double Size
    {
        get => (double)GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    static VIcon() => ExtraIcons.Register();

    public VIcon()
    {
        IsTabStop = false;
        ApplySize();
        ActualThemeChanged += (_, _) => Build();
    }

    private void ApplySize()
    {
        Width = Size;
        Height = Size;
        Build();
    }

    /// <summary>
    /// One line weight for every UI icon (plan 1, F0.3 and note 13): 1.5, and 1.25 at 16px and below,
    /// whatever the size and whatever the Figma file says per part. Only illustrations above 24px
    /// (the idle logo, empty-state pictures) scale their line with them.
    /// </summary>
    private double StrokeFor(double scale) => Size switch
    {
        <= 16 => 1.25,
        <= 24 => 1.5,
        _ => 1.5 * scale,
    };

    /// <summary>
    /// Optical centring (plan 4, U1), in 24px units: the play triangle's box is centred, but its weight
    /// (centroid, x 10.8) sits left of the middle, so it moves right by half that gap.
    /// </summary>
    private static readonly Dictionary<string, double> Optical = new() { ["play"] = 0.7 };

    /// <summary>Icons that point along the reading direction; in right-to-left layouts they mirror.</summary>
    private static readonly string[] Directional = ["arrow.left", "arrow.right", "chevron.left", "chevron.right", "sidebar.left", "crumb"];

    private void Build()
    {
        // Everything else (play, next, volume, …) keeps its drawing in Arabic, like the media controls of RTL players.
        if (Glyph is { } g && Directional.Any(d => g.StartsWith(d, StringComparison.Ordinal))) ClearValue(FlowDirectionProperty);
        else FlowDirection = FlowDirection.LeftToRight;
        // The 24px drawing is scaled to Size and its line divided by the same factor, so the line keeps
        // its weight. (Not a transform on the geometry: the parser hands identical markup the same
        // Geometry object, and changing it changed every icon that shares it.)
        var scale = Size / 24;
        var nudge = Glyph is { } name && Optical.TryGetValue(name.Split('.')[0], out var dx) ? dx * scale : 0;
        var canvas = new Canvas { Width = 24, Height = 24, RenderTransform = new CompositeTransform { ScaleX = scale, ScaleY = scale, TranslateX = nudge } };
        if (Glyph is { } key && (IconData.All.TryGetValue(key, out var parts) || IconData.All.TryGetValue(key.Split('.')[0], out parts)))
        {
            foreach (var part in parts)
            {
                var path = new Path
                {
                    // Path markup: F1 = non-zero (the SVG default), F0 = even-odd.
                    Data = (Geometry)XamlBindingHelper.ConvertValue(typeof(Geometry), (part.EvenOdd ? "F0 " : "F1 ") + part.Data),
                    StrokeThickness = part.StrokeWidth > 0 ? StrokeFor(scale) / scale : 0,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round,
                };
                Paint(path, Shape.FillProperty, part.Fill);
                Paint(path, Shape.StrokeProperty, part.Stroke);
                canvas.Children.Add(path);
            }
        }
        // A Size x Size canvas holds it: a canvas does not clip its children, so the 24px one fits any size.
        Content = new Canvas { Width = Size, Height = Size, Children = { canvas } };
    }

    private void Paint(Path path, DependencyProperty property, IconRole? role)
    {
        switch (role)
        {
            case null:
                break;
            case IconRole.Primary:
                path.SetBinding(property, new Binding { Source = this, Path = new PropertyPath(nameof(Foreground)) });
                break;
            case IconRole.White:
                path.SetValue(property, new SolidColorBrush(Colors.White));
                break;
            default:
                var resource = role == IconRole.Secondary ? "Accent.DIm.Brush" : "Divider.Bright.Brush";
                path.SetValue(property, Theme.Brush(this, resource));
                break;
        }
    }
}
