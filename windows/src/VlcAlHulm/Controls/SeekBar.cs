using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace VlcAlHulm.Controls;

/// <summary>
/// The time bar from the Figma "Controls" component:
/// a #090909 track (radius 6), a 2px-inset #371F06 played part (radius 4)
/// and an 8x24 #D37918 thumb (radius 4) at its end.
/// The mini player uses the 16px variant without a thumb.
/// </summary>
public sealed partial class SeekBar : Grid
{
    private const double Inset = 2;
    private const double ThumbWidth = 8;

    private readonly Border _played = new() { HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(4) };
    private readonly Border _thumb = new() { HorizontalAlignment = HorizontalAlignment.Left, Width = ThumbWidth, CornerRadius = new CornerRadius(4) };
    private double _value;
    private bool _dragging;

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

    public SeekBar()
    {
        CornerRadius = new CornerRadius(6);
        Children.Add(_played);
        Children.Add(_thumb);
        Loaded += (_, _) => { ApplyColours(); Layout(); };
        ActualThemeChanged += (_, _) => ApplyColours();
        SizeChanged += (_, _) => Layout();

        PointerPressed += (_, e) => { _dragging = true; CapturePointer(e.Pointer); Seek(e); };
        PointerMoved += (_, e) =>
        {
            if (_dragging) Seek(e);
            if (ActualWidth > 2 * Inset) Hovered?.Invoke(this, Math.Clamp((e.GetCurrentPoint(this).Position.X - Inset) / (ActualWidth - 2 * Inset), 0, 1));
        };
        PointerExited += (_, _) => { if (!_dragging) HoverEnded?.Invoke(this, EventArgs.Empty); };
        PointerReleased += (_, e) => { Seek(e); _dragging = false; ReleasePointerCapture(e.Pointer); };
        PointerCaptureLost += (_, _) => _dragging = false;
    }

    private void ApplyColours()
    {
        Background = Theme.Brush(this, "BG.B2.Brush");
        _played.Background = Theme.Brush(this, "BG.AccentBright.Brush");
        _thumb.Background = Theme.Brush(this, "Accent.Main.Brush");
        _thumb.Visibility = ShowThumb ? Visibility.Visible : Visibility.Collapsed;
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
        var usable = Math.Max(0, ActualWidth - 2 * Inset);
        var played = Math.Max(ShowThumb ? ThumbWidth : 0, _value * usable);
        var height = Math.Max(0, ActualHeight - 2 * Inset);
        _played.Margin = new Thickness(Inset, Inset, 0, Inset);
        _played.Width = played;
        _played.Height = height;
        _thumb.Height = height;
        _thumb.Margin = new Thickness(Inset + played - ThumbWidth, Inset, 0, Inset);
    }
}
