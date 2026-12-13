using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using VlcAlHulm.Controls;
using VlcAlHulm.Motion;
using VlcAlHulm.Player;
using VlcAlHulm.Settings;
using Windows.Foundation;

namespace VlcAlHulm;

// Plan 1, note 14: dragging in Customize Player is done with the pointer. WinUI's own drag and drop never
// starts from a button (the button keeps the pointer), so nothing could be dragged. Here a ghost of the item
// follows the pointer, a line marks where it will land and the items after that point move aside; on release
// the layout changes and the item fades in where it landed. Dropped on the palette, a bar item is removed.
public sealed partial class MainWindow
{
    /// <summary>What is being dragged: a palette item (strip -1) or the item at <c>Index</c> of a bar.</summary>
    private sealed record DragSource(string Id, int Strip, int Index);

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
    private void MakeDraggable(Button button, DragSource source)
    {
        // The button handles the press itself (and keeps the pointer until release), so listen to handled events too.
        button.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, e) =>
        {
            if (_editBars is null || !e.GetCurrentPoint(button).Properties.IsLeftButtonPressed) return;
            _dragSource = source;
            _dragStart = _dragLast = e.GetCurrentPoint(Root).Position;
            _dragActive = false;
            _swallowClick = false;
        }), true);
        button.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler((_, e) => DragMove(e.GetCurrentPoint(Root).Position)), true);
        button.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler((_, e) => DragEnd(e.GetCurrentPoint(Root).Position)), true);
        // The button lets the pointer go on release before the release reaches this handler: that is the drop.
        button.PointerCaptureLost += (_, _) => DragEnd(_dragLast);
    }

    /// <summary>A click that ends a drag does not also open the item's menu.</summary>
    private bool SwallowClick()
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
        if (_editBars is null) return;
        if (target is not { Strip: >= 0 } t)
        {
            if (source.Strip >= 0) Edit(b => b.RemoveAt(source.Strip, source.Index));
            return;
        }
        if (source.Strip < 0) Edit(b => b.Insert(source.Id, t.Strip, t.Index));
        else Edit(b => b.Move(source.Strip, source.Index, t.Strip, t.Index));
        Settle(source.Id);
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
        foreach (var (slot, _) in _barSlots) SlideSlot(slot, 0);
    }

    private void BeginGhost(DragSource source)
    {
        if (_dragLayer is null)
        {
            _dragLayer = new Canvas { IsHitTestVisible = false };
            Grid.SetRowSpan(_dragLayer, Math.Max(1, Root.RowDefinitions.Count));
            Grid.SetColumnSpan(_dragLayer, Math.Max(1, Root.ColumnDefinitions.Count));
            Canvas.SetZIndex(_dragLayer, 1000);
        }
        // Last in the root, so above the dialog and the bars.
        Root.Children.Remove(_dragLayer);
        Root.Children.Add(_dragLayer);

        var item = Item(source.Id);
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (item.Glyph is { } glyph) content.Children.Add(new VIcon { Glyph = glyph, Size = 20 });
        content.Children.Add(Ui.Text(Root, item.Label, "FG.A1"));
        _ghost = new Border
        {
            Padding = new Thickness(10, 6, 12, 6), CornerRadius = new CornerRadius(6), Opacity = 0.92,
            Background = Ui.B(Root, "BG.A1"), BorderBrush = Ui.B(Root, "Accent.Main"), BorderThickness = new Thickness(1),
            Child = content,
        };
        _dropLine = new Rectangle { Width = 2, RadiusX = 1, RadiusY = 1, Fill = Ui.B(Root, "Accent.Main"), Visibility = Visibility.Collapsed };
        _dragLayer.Children.Add(_dropLine);
        _dragLayer.Children.Add(_ghost);
        _ghost.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        _ghost.Width = _ghost.DesiredSize.Width;
        _ghost.Height = _ghost.DesiredSize.Height;
    }

    private Rect BoundsIn(FrameworkElement element) =>
        element.TransformToVisual(Root).TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));

    /// <summary>The bar and position under <paramref name="at"/>, (-1, 0) over the palette, or null elsewhere.</summary>
    private (int Strip, int Index)? DropTarget(Point at)
    {
        if (_palette is not null && _palette.ActualWidth > 0 && BoundsIn(_palette).Contains(at)) return (-1, 0);
        foreach (var (strip, host) in new[] { (0, (FrameworkElement)TitleStrip), (1, TopStrip), (2, ControlsBar) })
        {
            if (host.Visibility != Visibility.Visible || host.ActualHeight <= 0) continue;
            var r = BoundsIn(host);
            if (at.Y < r.Top - 6 || at.Y > r.Bottom + 6 || at.X < r.Left || at.X > r.Right) continue;
            var before = _barSlots.Count(s => s.Strip == strip && Centre(s.Slot) < at.X);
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
        var slots = _barSlots.Where(s => s.Strip == strip).Select(s => (FrameworkElement)s.Slot).OrderBy(Centre).ToList();
        foreach (var (slot, s) in _barSlots) SlideSlot(slot, s == strip && slots.IndexOf(slot) >= index ? MakeRoom : 0);
        if (_dropLine is null) return;
        if (strip < 0)
        {
            _dropLine.Visibility = Visibility.Collapsed;
            return;
        }
        var host = strip switch { 0 => (FrameworkElement)TitleStrip, 1 => TopStrip, _ => ControlsBar };
        var bar = BoundsIn(host);
        double x;
        if (slots.Count == 0) x = bar.Left + 24;
        else if (index < slots.Count) x = BoundsIn(slots[index]).Left - 4;
        else x = BoundsIn(slots[^1]).Right + 4;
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

    /// <summary>The dropped item fades in where it landed rather than jumping there.</summary>
    private void Settle(string id)
    {
        if (!_holders.TryGetValue(BarElement(id), out var slot)) return;
        var board = new Storyboard();
        MotionTokens.Add(board, slot, "Opacity", 0, 1, MotionTokens.Normal, entering: true);
        board.Begin();
    }
}
