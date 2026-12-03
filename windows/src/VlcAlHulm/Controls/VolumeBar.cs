using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace VlcAlHulm.Controls;

/// <summary>
/// The volume wedge from the Figma "volume" component (88x28): a dark rising
/// wedge filled with the green → yellow → orange → red gradient.
/// 0..1.25 like VLC (100% sits where the gradient turns orange, at 80% of the width).
/// </summary>
public sealed partial class VolumeBar : Grid
{
    public const double Max = 1.25;

    private readonly Path _track = new();
    private readonly Path _fill = new();
    private readonly RectangleGeometry _clip = new();
    private double _value = 1;

    public event EventHandler<double>? Changed;

    public double Value
    {
        get => _value;
        set { _value = Math.Clamp(value, 0, Max); UpdateClip(); }
    }

    public VolumeBar()
    {
        Width = 88;
        Height = 28;
        Background = new SolidColorBrush(Colors.Transparent); // hit-testable
        _fill.Fill = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0.5),
            EndPoint = new Point(1, 0.5),
            GradientStops =
            {
                new GradientStop { Color = Color.FromArgb(255, 0x95, 0xD3, 0x18), Offset = 0 },
                new GradientStop { Color = Color.FromArgb(255, 0xB2, 0xA9, 0x18), Offset = 0.58 },
                new GradientStop { Color = Color.FromArgb(255, 0xD3, 0x79, 0x18), Offset = 0.79 },
                new GradientStop { Color = Color.FromArgb(255, 0xFF, 0x37, 0x37), Offset = 1 },
            },
        };
        _fill.Clip = _clip;
        Children.Add(_track);
        Children.Add(_fill);

        Loaded += (_, _) => { _track.Fill = Theme.Brush(this, "BG.B2.Brush"); Shape(); };
        ActualThemeChanged += (_, _) => _track.Fill = Theme.Brush(this, "BG.B2.Brush");

        PointerPressed += (_, e) => { CapturePointer(e.Pointer); Set(e); };
        PointerMoved += (_, e) => { if (e.Pointer.IsInContact) Set(e); };
        PointerReleased += (_, e) => ReleasePointerCapture(e.Pointer);
        PointerWheelChanged += (_, e) =>
        {
            var step = e.GetCurrentPoint(this).Properties.MouseWheelDelta > 0 ? 0.05 : -0.05;
            Value += step;
            Changed?.Invoke(this, Value);
            e.Handled = true;
        };
    }

    private static Geometry Wedge(double x, double y, double w, double h)
    {
        // Low on the left, full height on the right, flat along the bottom.
        var figure = new PathFigure { StartPoint = new Point(x, y + h * 0.62), IsClosed = true };
        figure.Segments.Add(new LineSegment { Point = new Point(x + w, y) });
        figure.Segments.Add(new LineSegment { Point = new Point(x + w, y + h) });
        figure.Segments.Add(new LineSegment { Point = new Point(x, y + h) });
        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        return geometry;
    }

    private void Shape()
    {
        _track.Data = Wedge(0, 0, Width, Height);
        _fill.Data = Wedge(1.5, 1.5, Width - 3, Height - 3);
        UpdateClip();
    }

    private void UpdateClip() => _clip.Rect = new Rect(0, 0, Width * (_value / Max), Height);

    private void Set(PointerRoutedEventArgs e)
    {
        Value = e.GetCurrentPoint(this).Position.X / Width * Max;
        Changed?.Invoke(this, Value);
    }
}
