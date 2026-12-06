using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace VlcAlHulm.Controls;

/// <summary>
/// The time bar from the Figma "Controls" component:
/// a #090909 track (radius 6), a 2px-inset #371F06 played part (radius 4)
/// and an 8x24 #D37918 thumb (radius 4) at its end.
/// The mini player uses the 16px variant without a thumb.
/// Plan 1, Y3: the main bar is drawn a little thinner at rest and grows, with its thumb, under the pointer;
/// with chapters the track is cut into one piece per chapter.
/// </summary>
public sealed partial class SeekBar : Grid
{
    private const double Inset = 2;
    private const double ThumbWidth = 8;
    private const double Rest = 4;  // at rest the main bar's track is drawn this far in from its top and bottom
    private const double Gap = 3;   // between chapter pieces

    private readonly Canvas _canvas = new();
    private readonly List<Border> _tracks = [];
    private readonly List<Border> _played = [];
    private readonly Border _thumb = new() { Width = ThumbWidth, CornerRadius = new CornerRadius(4) };
    private double[] _cuts = [];
    private double _value;
    private bool _dragging;
    private bool _over;

    /// <summary>Raised while the user clicks or drags, with the position 0..1.</summary>
    public event EventHandler<double>? Seeked;

    /// <summary>Plan 1 note 3: the position 0..1 under the pointer, while it is over the bar or dragging.</summary>
    public event EventHandler<double>? Hovered;

    /// <summary>The pointer left the bar (and is not dragging).</summary>
    public event EventHandler? HoverEnded;

    public bool ShowThumb { get; set; } = true;

    /// <summary>Played fraction 0..1. Ignored while the user is dragging.</summary>
    public double Value
    {
        get => _value;
        set
        {
            if (_dragging) return;
            _value = Math.Clamp(double.IsFinite(value) ? value : 0, 0, 1);
            Layout();
        }
    }

    /// <summary>Where chapters start, 0..1; the track is cut there. Empty for one whole track.</summary>
    public IReadOnlyList<double> Chapters
    {
        get => _cuts;
        set
        {
            var cuts = value.Where(c => double.IsFinite(c) && c > 0.002 && c < 0.998).Order().ToArray();
            if (cuts.SequenceEqual(_cuts)) return;
            _cuts = cuts;
            Build();
        }
    }

    public SeekBar()
    {
        Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent); // the gaps still take the pointer
        Children.Add(_canvas);
        Build();
        Loaded += (_, _) => { ApplyColours(); Layout(); };
        ActualThemeChanged += (_, _) => ApplyColours();
        SizeChanged += (_, _) => Layout();

        PointerEntered += (_, _) => { _over = true; Layout(); };
        PointerPressed += (_, e) => { _dragging = true; CapturePointer(e.Pointer); Seek(e); };
        PointerMoved += (_, e) =>
        {
            if (_dragging) Seek(e);
            if (ActualWidth > 2 * Inset) Hovered?.Invoke(this, Math.Clamp((e.GetCurrentPoint(this).Position.X - Inset) / (ActualWidth - 2 * Inset), 0, 1));
        };
        PointerExited += (_, _) => { _over = false; Layout(); if (!_dragging) HoverEnded?.Invoke(this, EventArgs.Empty); };
        PointerReleased += (_, e) => { Seek(e); _dragging = false; ReleasePointerCapture(e.Pointer); Layout(); };
        PointerCaptureLost += (_, _) => { _dragging = false; Layout(); };
    }

    /// <summary>One track and one played part per piece, then the thumb on top.</summary>
    private void Build()
    {
        _canvas.Children.Clear();
        _tracks.Clear();
        _played.Clear();
        for (var i = 0; i <= _cuts.Length; i++)
        {
            var track = new Border { CornerRadius = new CornerRadius(_cuts.Length == 0 ? 6 : 4) };
            var played = new Border { CornerRadius = new CornerRadius(_cuts.Length == 0 ? 4 : 3) };
            _tracks.Add(track);
            _played.Add(played);
            _canvas.Children.Add(track);
            _canvas.Children.Add(played);
        }
        _canvas.Children.Add(_thumb);
        if (IsLoaded) ApplyColours();
        Layout();
    }

    private void ApplyColours()
    {
        foreach (var t in _tracks) t.Background = Theme.Brush(this, "BG.B2.Brush");
        foreach (var p in _played) p.Background = Theme.Brush(this, "BG.AccentBright.Brush");
        _thumb.Background = Theme.Brush(this, "Accent.Main.Brush");
    }

    private void Seek(PointerRoutedEventArgs e)
    {
        var usable = ActualWidth - 2 * Inset;
        if (usable <= 0) return;
        _value = Math.Clamp((e.GetCurrentPoint(this).Position.X - Inset) / usable, 0, 1);
        Layout();
        Seeked?.Invoke(this, _value);
    }

    private void Layout()
    {
        var width = ActualWidth;
        var full = ActualHeight;
        if (width <= 0 || full <= 0) return;
        var awake = !ShowThumb || _over || _dragging;
        var top = awake ? 0 : Math.Min(Rest, full / 4);
        var height = full - 2 * top;

        // Where the played part ends: as before, never shorter than the thumb on the main bar.
        var end = Inset + Math.Max(ShowThumb ? ThumbWidth : 0, _value * (width - 2 * Inset));
        for (var i = 0; i < _tracks.Count; i++)
        {
            var from = i == 0 ? 0 : _cuts[i - 1] * width + Gap / 2;
            var to = i == _cuts.Length ? width : _cuts[i] * width - Gap / 2;
            Place(_tracks[i], from, top, Math.Max(0, to - from), height);
            var left = from + Inset;
            var right = Math.Min(end, to - Inset);
            if (right > left)
            {
                _played[i].Visibility = Visibility.Visible;
                Place(_played[i], left, top + Inset, right - left, Math.Max(0, height - 2 * Inset));
            }
            else _played[i].Visibility = Visibility.Collapsed;
        }
        _thumb.Visibility = ShowThumb && awake ? Visibility.Visible : Visibility.Collapsed;
        Place(_thumb, end - ThumbWidth, top + Inset, ThumbWidth, Math.Max(0, height - 2 * Inset));
    }

    private static void Place(FrameworkElement e, double x, double y, double w, double h)
    {
        Canvas.SetLeft(e, x);
        Canvas.SetTop(e, y);
        e.Width = w;
        e.Height = h;
    }
}
