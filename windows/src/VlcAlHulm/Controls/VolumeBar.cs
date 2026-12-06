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

    // Plan 1, note 11 (Figma "audio value" 2245:9805): the level above the wedge while the pointer is on it,
    // while dragging and on the wheel; gone a second after the pointer leaves.
    private readonly TextBlock _bubbleText = new() { FontSize = 12 };
    private readonly Border _bubble;
    private readonly TranslateTransform _bubbleAt = new();
    private readonly DispatcherTimer _bubbleTimer = new() { Interval = TimeSpan.FromSeconds(1) };

    public event EventHandler<double>? Changed;

    public double Value
    {
        get => _value;
        set { _value = Math.Clamp(value, 0, Max); UpdateClip(); UpdateBubble(); }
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

        _bubble = new Border
        {
            Child = _bubbleText,
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 6, 10, 6),
            Background = new SolidColorBrush(Color.FromArgb(242, 0x0E, 0x0E, 0x0E)),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
            RenderTransform = _bubbleAt, // above the wedge, outside the bar's own 28px
        };
        _bubble.SizeChanged += (_, _) => UpdateBubble();
        Children.Add(_bubble);
        _bubbleTimer.Tick += (_, _) => { _bubbleTimer.Stop(); _bubble.Visibility = Visibility.Collapsed; };
        PointerEntered += (_, _) => ShowBubble();
        PointerExited += (_, e) => { if (!e.Pointer.IsInContact) _bubbleTimer.Start(); };
        PointerCaptureLost += (_, _) => _bubbleTimer.Start();

        Loaded += (_, _) => { _track.Fill = Theme.Brush(this, "BG.B2.Brush"); _bubbleText.Foreground = Theme.Brush(this, "FG.A1.Brush"); Shape(); };
        ActualThemeChanged += (_, _) => _track.Fill = Theme.Brush(this, "BG.B2.Brush");

        PointerPressed += (_, e) => { CapturePointer(e.Pointer); Set(e); };
        PointerMoved += (_, e) => { if (e.Pointer.IsInContact) Set(e); };
        PointerReleased += (_, e) => ReleasePointerCapture(e.Pointer);
        // Plan 1 note 9: a double-click puts the volume back at 100%.
        DoubleTapped += (_, e) =>
        {
            Value = 1;
            Changed?.Invoke(this, Value);
            ShowBubble();
            e.Handled = true;
        };
        PointerWheelChanged += (_, e) =>
        {
            var step = e.GetCurrentPoint(this).Properties.MouseWheelDelta > 0 ? 0.05 : -0.05;
            Value += step;
            Changed?.Invoke(this, Value);
            ShowBubble();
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

    private void ShowBubble()
    {
        _bubbleTimer.Stop();
        _bubble.Visibility = Visibility.Visible;
        UpdateBubble();
    }

    /// <summary>"80 %", centred over the level's place on the wedge, 6px above it.</summary>
    private void UpdateBubble()
    {
        if (_bubble is null) return;
        _bubbleText.Text = $"{Math.Round(_value * 100)} %";
        var x = Width * (_value / Max) - _bubble.ActualWidth / 2;
        _bubbleAt.X = Math.Clamp(x, -_bubble.ActualWidth / 2, Width - _bubble.ActualWidth / 2);
        _bubbleAt.Y = -_bubble.ActualHeight - 6;
    }

    private void Set(PointerRoutedEventArgs e)
    {
        Value = e.GetCurrentPoint(this).Position.X / Width * Max;
        Changed?.Invoke(this, Value);
    }
}
