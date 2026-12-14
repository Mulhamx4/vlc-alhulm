using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using VlcAlHulm.Controls;
using VlcAlHulm.Motion;
using VlcAlHulm.Settings;
using Windows.Foundation;

namespace VlcAlHulm.Player;

// Plan 1, note 14: dragging in Customize Player is done with the pointer. WinUI's own drag and drop never
// starts from a button (the button keeps the pointer), so nothing could be dragged. Here a ghost of the item
// follows the pointer, a line marks where it will land and the items after that point move aside; on release
// the layout changes and the item fades in where it landed. Dropped on the palette, a bar item is removed.

/// <summary>What is being dragged: a palette item (strip -1) or the item at <c>Index</c> of a bar.</summary>
internal sealed record DragSource(string Id, int Strip, int Index);

/// <summary>Dragging in Customize Player (plan 5, C3: its own class).</summary>
/// <param name="root">The window's root: positions are in it, and the ghost's layer goes last in it.</param>
/// <param name="editing">True while Customize Player is open.</param>
/// <param name="palette">The palette of items, a drop target that removes a bar item.</param>
/// <param name="strips">The title bar, the top bar and the controls bar, as strips 0, 1 and 2.</param>
/// <param name="slots">The bar items' slots, by strip.</param>
/// <param name="item">An item's label and glyph, for the ghost.</param>
/// <param name="dropped">The drop: the source and the bar and position it landed on (null: not on a bar).</param>
internal sealed class BarDrag(Grid root, Func<bool> editing, Func<FrameworkElement?> palette, FrameworkElement[] strips,
    IReadOnlyList<(Grid Slot, int Strip)> slots, Func<string, (string Label, string? Glyph)> item,
    Action<DragSource, (int Strip, int Index)?> dropped)
{
    private const double DragThreshold = 6;
    private const double MakeRoom = 14;

    private DragSource? _dragSource;
    private Point _dragStart;
    private Point _dragLast;
    private bool _dragActive;
    private bool _swallowClick;
    private Canvas? _dragLayer;
    private Border? _ghost;
    private Rectangle? _dropLine;
    private (int Strip, int Index)? _dropAt;

    /// <summary>Lets <paramref name="button"/> be dragged while customizing.</summary>
    public void MakeDraggable(Button button, DragSource source)
    {
        // The button handles the press itself (and keeps the pointer until release), so listen to handled events too.
        button.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, e) =>
        {
            if (!editing() || !e.GetCurrentPoint(button).Properties.IsLeftButtonPressed) return;
            _dragSource = source;
            _dragStart = _dragLast = e.GetCurrentPoint(root).Position;
            _dragActive = false;
            _swallowClick = false;
        }), true);
        button.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler((_, e) => DragMove(e.GetCurrentPoint(root).Position)), true);
        button.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler((_, e) => DragEnd(e.GetCurrentPoint(root).Position)), true);
        // The button lets the pointer go on release before the release reaches this handler: that is the drop.
        button.PointerCaptureLost += (_, _) => DragEnd(_dragLast);
    }

    /// <summary>A click that ends a drag does not also open the item's menu.</summary>
    public bool SwallowClick()
    {
        var swallow = _swallowClick;
        _swallowClick = false;
        return swallow;
    }

    private void DragMove(Point at)
    {
        if (_dragSource is not { } source) return;
        _dragLast = at;
        if (!_dragActive)
        {
            if (Math.Abs(at.X - _dragStart.X) < DragThreshold && Math.Abs(at.Y - _dragStart.Y) < DragThreshold) return;
            _dragActive = true;
            BeginGhost(source);
        }
        if (_ghost is not null)
        {
            Canvas.SetLeft(_ghost, at.X - _ghost.Width / 2);
            Canvas.SetTop(_ghost, at.Y - _ghost.Height / 2);
        }
        var target = DropTarget(at);
        // A bar item taken off the bars is removed where it is dropped: the ghost fades to say so.
        if (_ghost is not null) _ghost.Opacity = source.Strip >= 0 && target is not { Strip: >= 0 } ? 0.5 : 1;
        if (target == _dropAt) return;
        _dropAt = target;
        ShowDropPlace(target);
    }

    private void DragEnd(Point at)
    {
        if (_dragSource is not { } source || !_dragActive) { DragFinish(); return; }
        _swallowClick = true;
        var target = DropTarget(at);
        DragFinish();
        if (!editing()) return;
        dropped(source, target is { Strip: >= 0 } ? target : null);
    }

    /// <summary>Ends a drag, dropped or not: the ghost and the line go and the items move back.</summary>
    private void DragFinish()
    {
        _dragSource = null;
        _dragActive = false;
        _dropAt = null;
        _dragLayer?.Children.Clear();
        _ghost = null;
        _dropLine = null;
        foreach (var (slot, _) in slots) SlideSlot(slot, 0);
    }

    private void BeginGhost(DragSource source)
    {
        if (_dragLayer is null)
        {
            _dragLayer = new Canvas { IsHitTestVisible = false };
            Grid.SetRowSpan(_dragLayer, Math.Max(1, root.RowDefinitions.Count));
            Grid.SetColumnSpan(_dragLayer, Math.Max(1, root.ColumnDefinitions.Count));
            Canvas.SetZIndex(_dragLayer, 1000);
        }
        // Last in the root, so above the dialog and the bars.
        root.Children.Remove(_dragLayer);
        root.Children.Add(_dragLayer);

        var (label, glyph) = item(source.Id);
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (glyph is not null) content.Children.Add(new VIcon { Glyph = glyph, Size = 20 });
        content.Children.Add(Ui.Text(root, label, "FG.A1"));
        _ghost = new Border
        {
            Padding = new Thickness(10, 6, 12, 6), CornerRadius = new CornerRadius(6), Opacity = 0.92,
            Background = Ui.B(root, "BG.A1"), BorderBrush = Ui.B(root, "Accent.Main"), BorderThickness = new Thickness(1),
            Child = content,
        };
        _dropLine = new Rectangle { Width = 2, RadiusX = 1, RadiusY = 1, Fill = Ui.B(root, "Accent.Main"), Visibility = Visibility.Collapsed };
        _dragLayer.Children.Add(_dropLine);
        _dragLayer.Children.Add(_ghost);
        _ghost.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        _ghost.Width = _ghost.DesiredSize.Width;
        _ghost.Height = _ghost.DesiredSize.Height;
    }

    private Rect BoundsIn(FrameworkElement element) =>
        element.TransformToVisual(root).TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));

    /// <summary>The bar and position under <paramref name="at"/>, (-1, 0) over the palette, or null elsewhere.</summary>
    private (int Strip, int Index)? DropTarget(Point at)
    {
        if (palette() is { ActualWidth: > 0 } shown && BoundsIn(shown).Contains(at)) return (-1, 0);
        for (var strip = 0; strip < strips.Length; strip++)
        {
            var host = strips[strip];
            if (host.Visibility != Visibility.Visible || host.ActualHeight <= 0) continue;
            var r = BoundsIn(host);
            if (at.Y < r.Top - 6 || at.Y > r.Bottom + 6 || at.X < r.Left || at.X > r.Right) continue;
            var before = slots.Count(s => s.Strip == strip && Centre(s.Slot) < at.X);
            return (strip, before);
        }
        return null;
    }

    private double Centre(FrameworkElement slot)
    {
        var r = BoundsIn(slot);
        return r.Left + r.Width / 2;
    }

    /// <summary>The line where the item will land, with the items after it moved aside; over the palette, neither.</summary>
    private void ShowDropPlace((int Strip, int Index)? target)
    {
        var strip = target?.Strip ?? -1;
        var index = target?.Index ?? 0;
        var inStrip = slots.Where(s => s.Strip == strip).Select(s => (FrameworkElement)s.Slot).OrderBy(Centre).ToList();
        foreach (var (slot, s) in slots) SlideSlot(slot, s == strip && inStrip.IndexOf(slot) >= index ? MakeRoom : 0);
        if (_dropLine is null) return;
        if (strip < 0)
        {
            _dropLine.Visibility = Visibility.Collapsed;
            return;
        }
        var host = strips[strip];
        var bar = BoundsIn(host);
        double x;
        if (inStrip.Count == 0) x = bar.Left + 24;
        else if (index < inStrip.Count) x = BoundsIn(inStrip[index]).Left - 4;
        else x = BoundsIn(inStrip[^1]).Right + 4;
        _dropLine.Height = Math.Max(16, bar.Height - 12);
        Canvas.SetLeft(_dropLine, x - 1);
        Canvas.SetTop(_dropLine, bar.Top + (bar.Height - _dropLine.Height) / 2);
        _dropLine.Visibility = Visibility.Visible;
    }

    /// <summary>Slides a slot sideways, eased; 0 puts it back.</summary>
    private static void SlideSlot(FrameworkElement slot, double by)
    {
        if (slot.RenderTransform is not TranslateTransform move)
        {
            if (by == 0) return;
            slot.RenderTransform = move = new TranslateTransform();
        }
        if (Math.Abs(move.X - by) < 0.5) return;
        var board = new Storyboard();
        MotionTokens.Add(board, move, "X", move.X, by, MotionTokens.Fast, entering: by != 0);
        board.Begin();
    }
}
