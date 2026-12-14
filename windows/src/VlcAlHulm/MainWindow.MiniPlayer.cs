using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using VlcAlHulm.Controls;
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
    private readonly SpringMotion _miniMotion = new();
    private readonly Stopwatch _miniClock = new();
    private readonly Stopwatch _miniFrameClock = new();
    private bool _miniAnimating, _miniDragging, _miniMoved, _miniPointerOver;
    private Point _miniGrab, _miniPressAt;
    private readonly List<(double Time, Point At)> _miniTrail = [];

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
        _miniMotion.Position = _miniMotion.Target = CornerPoint(MiniCorner);
        _miniMotion.Velocity = default;
        PlaceMini(_miniMotion.Position);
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
        _miniMoved = false;
        _miniPressAt = at;
        _miniGrab = new Point(at.X - _miniMotion.Position.X, at.Y - _miniMotion.Position.Y);
        _miniTrail.Clear();
        _miniClock.Restart();
        _miniTrail.Add((0, at));
        MiniOverlay.CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void MiniOverlay_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_miniDragging) return;
        if (_miniWindow) { WindowMoved(); return; }
        var at = e.GetCurrentPoint(OsdLayer).Position;
        if (!_miniMoved && Math.Abs(at.X - _miniPressAt.X) + Math.Abs(at.Y - _miniPressAt.Y) < 5) return;
        _miniMoved = true;
        var now = _miniClock.Elapsed.TotalSeconds;
        _miniTrail.Add((now, at));
        _miniTrail.RemoveAll(s => now - s.Time > 0.1); // the last 100 ms give the throw's speed
        _miniMotion.Position = RubberBand(new Point(at.X - _miniGrab.X, at.Y - _miniGrab.Y));
        PlaceMini(_miniMotion.Position);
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
        if (!_miniMoved)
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
        var velocity = default(Point);
        if (_miniTrail.Count >= 2 && _miniClock.Elapsed.TotalSeconds - _miniTrail[^1].Time < 0.08)
        {
            var (t0, p0) = _miniTrail[0];
            var (t1, p1) = _miniTrail[^1];
            var span = Math.Max(t1 - t0, 0.008);
            velocity = new Point((p1.X - p0.X) / span, (p1.Y - p0.Y) / span);
        }
        // Where it would stop if it slid on at that speed, as Apple's picture in picture projects a throw.
        const double Projection = 0.18;
        var landing = new Point(_miniMotion.Position.X + velocity.X * Projection, _miniMotion.Position.Y + velocity.Y * Projection);
        var corner = new[] { "top-left", "top-right", "bottom-left", "bottom-right" }
            .MinBy(c => { var p = CornerPoint(c); return Math.Pow(p.X - landing.X, 2) + Math.Pow(p.Y - landing.Y, 2); })!;
        _settings.Set(MiniCornerSetting, corner);
        _miniMotion.Target = CornerPoint(corner);
        _miniMotion.Velocity = velocity;
        StartMiniMotion();
        if (!_miniPointerOver) ShowMiniControls(false);
    }

    /// <summary>Past the edges it follows less and less (iOS's rubber band: 0.55 of the distance, easing off).</summary>
    private Point RubberBand(Point p)
    {
        var area = MiniArea;
        return new Point(Band(p.X, area.Width - MiniWidth, area.Width), Band(p.Y, area.Height - MiniHeight, area.Height));

        static double Band(double v, double max, double dimension)
        {
            if (v < 0) return -Stretch(-v, dimension);
            if (v > max) return max + Stretch(v - max, dimension);
            return v;
        }

        static double Stretch(double past, double dimension) => (1 - 1 / (past * 0.55 / Math.Max(dimension, 1) + 1)) * dimension;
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
        PlaceMini(_miniMotion.Position);
        if (settled) StopMiniMotion();
    }

    /// <summary>
    /// A damped spring in two dimensions, stepped each frame. Plan 4 (U4): settles softly without a big bounce,
    /// starts at the throw's speed, and can be caught at any moment (Position is always where it is drawn).
    /// </summary>
    private sealed class SpringMotion
    {
        private const double Stiffness = 280;     // per second squared
        private const double DampingRatio = 0.86; // under 1: a small settle, no wobble

        public Point Position;
        public Point Target;
        public Point Velocity;

        /// <summary>Moves on by <paramref name="dt"/> seconds; true once it has come to rest on the target.</summary>
        public bool Step(double dt)
        {
            var damping = 2 * DampingRatio * Math.Sqrt(Stiffness);
            for (var left = dt; left > 1e-9; left -= 1.0 / 240)
            {
                var h = Math.Min(left, 1.0 / 240);
                var ax = -Stiffness * (Position.X - Target.X) - damping * Velocity.X;
                var ay = -Stiffness * (Position.Y - Target.Y) - damping * Velocity.Y;
                Velocity = new Point(Velocity.X + ax * h, Velocity.Y + ay * h);
                Position = new Point(Position.X + Velocity.X * h, Position.Y + Velocity.Y * h);
            }
            var rest = Math.Abs(Position.X - Target.X) < 0.5 && Math.Abs(Position.Y - Target.Y) < 0.5
                && Math.Abs(Velocity.X) < 8 && Math.Abs(Velocity.Y) < 8;
            if (rest) { Position = Target; Velocity = default; }
            return rest;
        }
    }
}
