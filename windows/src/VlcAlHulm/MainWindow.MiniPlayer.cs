using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using VlcAlHulm.Controls;
using VlcAlHulm.Player;
using Windows.Foundation;

namespace VlcAlHulm;

/// <summary>
/// Plan 1 note 19: the mini player in the library. The video alone with a 3px line of progress; under the
/// pointer, play / pause, previous, next, close (stops) and expand (back to the player), and the line grows
/// into a bar that seeks. Dragging moves it; let go, it settles in the app corner it was thrown toward
/// (the drag's speed carries it), on a spring, and the corner is remembered. It can be caught while moving,
/// and pulling it past the edges meets a rubber band.
/// </summary>
public sealed partial class MainWindow
{
    private const double MiniWidth = 400, MiniHeight = 225, MiniMargin = 16;
    private const string MiniCornerSetting = "state/mini-player-corner"; // "top-left", "bottom-right", … (physical corners)

    private bool _miniClosed; // × stopped playback: no mini player until something else plays
    // The motion itself (the throw, the rubber band, the spring) is Core's Player/Motion.cs, shared with the
    // floating mini window (MiniWindow.cs) and covered by MotionTests.
    private readonly Spring _miniMotion = new();
    private readonly DragThrow _miniThrow = new();
    private readonly Stopwatch _miniClock = new();
    private readonly Stopwatch _miniFrameClock = new();
    private bool _miniAnimating, _miniDragging, _miniPointerOver;
    private Point _miniGrab;

    private static Vec V(Point p) => new(p.X, p.Y);
    private static Point P(Vec v) => new(v.X, v.Y);

    private void SetUpMiniPlayer()
    {
        MiniOverlay.PointerEntered += (_, _) => { _miniPointerOver = true; ShowMiniControls(true); };
        MiniOverlay.PointerExited += (_, _) => { _miniPointerOver = false; if (!_miniDragging) ShowMiniControls(false); };
        MiniOverlay.PointerPressed += MiniOverlay_PointerPressed;
        MiniOverlay.PointerMoved += MiniOverlay_PointerMoved;
        MiniOverlay.PointerReleased += MiniOverlay_PointerReleased;
        MiniOverlay.PointerCaptureLost += (_, _) => { if (!_miniDragging) return; if (_miniWindow) EndWindowDrag(); else EndMiniDrag(); };
        // The floating window (MiniWindow.cs): a double click opens the full window again.
        MiniOverlay.DoubleTapped += (_, _) => { if (_miniWindow) LeaveMiniWindow(Mode.Player); };
        // A new window size: the mini player keeps its corner.
        OsdLayer.SizeChanged += (_, _) => { if (MiniOverlay.Visibility == Visibility.Visible && !_miniDragging && !_miniWindow) PlaceMiniAtCorner(); };
    }

    private void ShowMiniControls(bool shown)
    {
        MiniControls.Opacity = shown ? 1 : 0;
        MiniControls.IsHitTestVisible = shown;
        MiniSeek.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
        MiniLine.Visibility = shown ? Visibility.Collapsed : Visibility.Visible;
    }

    private void MiniClose_Click(object sender, RoutedEventArgs e)
    {
        RememberProgress();
        _miniClosed = true; // before Stop: from here RememberProgress leaves the stored place alone
        _engine.Stop();
        if (_miniWindow) LeaveMiniWindow(Mode.Library);
        else SetMode(Mode.Library);
    }

    private void MiniPrevious_Click(object sender, RoutedEventArgs e) => PlayNeighbour(-1);
    private void MiniNext_Click(object sender, RoutedEventArgs e) => PlayNeighbour(+1);
    private void MiniPlay_Click(object sender, RoutedEventArgs e) => _engine.PlayPause();

    // ───────────────────────────── Where it sits ─────────────────────────────

    /// <summary>The area it moves in: the page beside the sidebar, left to right in both languages.</summary>
    private Size MiniArea => new(OsdLayer.ActualWidth, OsdLayer.ActualHeight);

    private string MiniCorner
    {
        get
        {
            var saved = _settings.String(MiniCornerSetting);
            return saved is "top-left" or "top-right" or "bottom-left" or "bottom-right" ? saved
                : Loc.Arabic ? "bottom-left" : "bottom-right";
        }
    }

    private Point CornerPoint(string corner)
    {
        var area = MiniArea;
        var x = corner.EndsWith("left", StringComparison.Ordinal) ? MiniMargin : area.Width - MiniWidth - MiniMargin;
        var y = corner.StartsWith("top", StringComparison.Ordinal) ? MiniMargin : area.Height - MiniHeight - MiniMargin;
        return new Point(Math.Max(0, x), Math.Max(0, y));
    }

    private void PlaceMiniAtCorner()
    {
        StopMiniMotion();
        _miniMotion.Position = _miniMotion.Target = V(CornerPoint(MiniCorner));
        _miniMotion.Velocity = default;
        PlaceMini(P(_miniMotion.Position));
    }

    /// <summary>The card, the video and its controls, with their top-left corner at <paramref name="at"/> (physical).</summary>
    private void PlaceMini(Point at)
    {
        // Margins follow the page's direction: in Arabic the left margin is measured from the right edge.
        var x = ContentArea.FlowDirection == FlowDirection.RightToLeft ? MiniArea.Width - MiniWidth - at.X : at.X;
        var margin = new Thickness(x, at.Y, 0, 0);
        foreach (var element in new FrameworkElement[] { MiniCard, VideoHost, MiniOverlay })
        {
            element.HorizontalAlignment = HorizontalAlignment.Left;
            element.VerticalAlignment = VerticalAlignment.Top;
            element.Margin = margin;
        }
    }

    // ───────────────────────────── Dragging and throwing ─────────────────────────────

    private void MiniOverlay_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (!e.GetCurrentPoint(MiniOverlay).Properties.IsLeftButtonPressed) return;
        if (_miniWindow) { WindowPressed(e); return; }
        StopMiniMotion(); // caught while moving: it stays where it is
        var at = e.GetCurrentPoint(OsdLayer).Position;
        _miniDragging = true;
        _miniGrab = new Point(at.X - _miniMotion.Position.X, at.Y - _miniMotion.Position.Y);
        _miniThrow.Begin(V(at));
        _miniClock.Restart();
        MiniOverlay.CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void MiniOverlay_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_miniDragging) return;
        if (_miniWindow) { WindowMoved(); return; }
        var at = e.GetCurrentPoint(OsdLayer).Position;
        if (!_miniThrow.Move(V(at), _miniClock.Elapsed.TotalSeconds, threshold: 5)) return;
        _miniMotion.Position = V(KeepInArea(new Point(at.X - _miniGrab.X, at.Y - _miniGrab.Y)));
        PlaceMini(P(_miniMotion.Position));
    }

    private void MiniOverlay_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_miniDragging) return;
        if (_miniWindow)
        {
            EndWindowDrag(); // a click without a drag does nothing here; a double click expands
            MiniOverlay.ReleasePointerCapture(e.Pointer);
            return;
        }
        if (!_miniThrow.Moved)
        {
            _miniDragging = false;
            MiniOverlay.ReleasePointerCapture(e.Pointer);
            SetMode(Mode.Player); // a click on the video opens the player
            return;
        }
        EndMiniDrag();
        MiniOverlay.ReleasePointerCapture(e.Pointer);
    }

    /// <summary>Let go: on to the corner nearest where the throw would have carried it, starting at the throw's speed.</summary>
    private void EndMiniDrag()
    {
        if (!_miniDragging) return;
        _miniDragging = false;
        var velocity = _miniThrow.Velocity(_miniClock.Elapsed.TotalSeconds);
        var corner = Fling.NearestCorner(Fling.Landing(_miniMotion.Position, velocity), c => V(CornerPoint(c)));
        _settings.Set(MiniCornerSetting, corner);
        _miniMotion.Target = V(CornerPoint(corner));
        _miniMotion.Velocity = velocity;
        StartMiniMotion();
        if (!_miniPointerOver) ShowMiniControls(false);
    }

    /// <summary>Past the edges of the page it follows less and less (the rubber band).</summary>
    private Point KeepInArea(Point p)
    {
        var area = MiniArea;
        return new Point(RubberBand.Band(p.X, 0, area.Width - MiniWidth, area.Width), RubberBand.Band(p.Y, 0, area.Height - MiniHeight, area.Height));
    }

    private void StartMiniMotion()
    {
        if (_miniAnimating) return;
        _miniAnimating = true;
        _miniFrameClock.Restart();
        CompositionTarget.Rendering += MiniFrame;
    }

    private void StopMiniMotion()
    {
        if (!_miniAnimating) return;
        _miniAnimating = false;
        CompositionTarget.Rendering -= MiniFrame;
    }

    private void MiniFrame(object? sender, object e)
    {
        var dt = _miniFrameClock.Elapsed.TotalSeconds;
        _miniFrameClock.Restart();
        var settled = _miniMotion.Step(Math.Min(dt, 0.05));
        PlaceMini(P(_miniMotion.Position));
        if (settled) StopMiniMotion();
    }
}
