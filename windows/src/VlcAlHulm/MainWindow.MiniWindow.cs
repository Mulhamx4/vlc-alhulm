using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using VlcAlHulm.Controls;
using Windows.Foundation;
using Windows.Graphics;

namespace VlcAlHulm;

/// <summary>
/// Plan 1 note 19, second part: picture in picture as a small window over every other app. It shows the video
/// with the mini player's controls (MiniPlayer.cs), resizes from its edges at the video's shape, and is dragged
/// or thrown like the mini player: to the nearest corner of the screen's work area, 16 px in ("Corners", the
/// default), or where it is let go, pulled back onto the screen ("Free"). The window is moved each frame by the
/// same spring, since a system window takes no Composition animation. Its corner or place, its screen and its
/// width are remembered. Expand, × (stops) or the key again go back to the full window as it was.
/// </summary>
public sealed partial class MainWindow
{
    private const string MiniWindowPositionSetting = "interface/mini-window-position"; // "Corners" | "Free"
    private const string MiniWindowCornerSetting = "state/mini-window-corner";   // "bottom-right", … on its screen
    private const string MiniWindowPlaceSetting = "state/mini-window-place";     // "x,y" in screen pixels (Free)
    private const string MiniWindowDisplaySetting = "state/mini-window-display"; // "x,y": its screen's top-left
    private const string MiniWindowWidthSetting = "state/mini-window-width";     // screen pixels

    private bool _miniWindow;
    private RectInt32 _beforeMiniWindow;
    private readonly SpringMotion _windowMotion = new();
    private readonly Stopwatch _windowFrameClock = new();
    private bool _windowAnimating;
    private Point _windowGrab;
    private SubclassProc? _sizingHook; // held while hooked, so the collector leaves it alone

    private bool MiniWindowFree => _settings.String(MiniWindowPositionSetting) == "Free";
    private double WindowScale => Content.XamlRoot?.RasterizationScale ?? 1;

    private double VideoAspect
    {
        get
        {
            var (w, h) = _engine.VideoSize;
            return w > 0 && h > 0 ? (double)w / h : 16.0 / 9;
        }
    }

    /// <summary>The "Picture in picture" command (I): into the mini window, or back.</summary>
    private void TogglePictureInPicture()
    {
        if (_miniWindow) LeaveMiniWindow(Mode.Player);
        else EnterMiniWindow();
    }

    private void EnterMiniWindow()
    {
        if (_miniWindow || _engine.CurrentSource is null) return;
        if (_fullscreen) SetFullscreen(false);
        HidePanel();
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Maximized or OverlappedPresenterState.Minimized } before) before.Restore();
        _beforeMiniWindow = new RectInt32(AppWindow.Position.X, AppWindow.Position.Y, AppWindow.Size.Width, AppWindow.Size.Height);
        _miniWindow = true;
        _miniClosed = false;
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsAlwaysOnTop = true;
            presenter.IsMinimizable = false;
            presenter.IsMaximizable = false;
            presenter.SetBorderAndTitleBar(true, false);
        }
        SetMode(Mode.Player); // ApplyMiniWindowLayout at its end

        // Sizes and places are the visible frame's; the window adds Windows' invisible resize borders around it.
        _insets = FrameInsets();
        var width = (int)_settings.Number(MiniWindowWidthSetting, 0);
        if (width < MinWindowWidth) width = (int)Math.Round(400 * WindowScale);
        var size = new SizeInt32(width + _insets.Left + _insets.Right, (int)Math.Round(width / VideoAspect) + _insets.Top + _insets.Bottom);
        var area = SavedDisplay().WorkArea;
        var at = MiniWindowFree && ParsePoint(_settings.String(MiniWindowPlaceSetting)) is { } place
            ? Clamp(place, size, area)
            : WindowCorner(MiniWindowCorner, size, area);
        AppWindow.MoveAndResize(new RectInt32((int)at.X, (int)at.Y, size.Width, size.Height));
        _windowMotion.Position = _windowMotion.Target = at;
        _windowMotion.Velocity = default;
        HookSizing(true);
    }

    private void LeaveMiniWindow(Mode mode)
    {
        if (!_miniWindow) return;
        StopWindowMotion();
        HookSizing(false);
        _miniWindow = false;
        _miniDragging = false;
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsAlwaysOnTop = false;
            presenter.IsMinimizable = true;
            presenter.IsMaximizable = true;
            presenter.SetBorderAndTitleBar(true, true);
        }
        AppWindow.MoveAndResize(_beforeMiniWindow);
        TitleRow.Height = new GridLength(40);
        TitleBar.Visibility = Visibility.Visible;
        MiniOverlay.Width = MiniWidth;
        MiniOverlay.Height = MiniHeight;
        MiniOverlay.CornerRadius = new CornerRadius(10);
        SetMode(mode);
    }

    /// <summary>Only the video and the mini player's controls, edge to edge.</summary>
    private void ApplyMiniWindowLayout()
    {
        TitleRow.Height = new GridLength(0);
        TitleBar.Visibility = Visibility.Collapsed;
        SidebarFull.Visibility = Visibility.Collapsed;
        SidebarRail.Visibility = Visibility.Collapsed;
        BottomBars.Visibility = Visibility.Collapsed;
        MiniCard.Visibility = Visibility.Collapsed;
        VideoHost.Margin = new Thickness(0);
        VideoHost.CornerRadius = new CornerRadius(0);
        MiniOverlay.Visibility = Visibility.Visible;
        MiniOverlay.Width = double.NaN;
        MiniOverlay.Height = double.NaN;
        MiniOverlay.Margin = new Thickness(0);
        MiniOverlay.HorizontalAlignment = HorizontalAlignment.Stretch;
        MiniOverlay.VerticalAlignment = VerticalAlignment.Stretch;
        MiniOverlay.CornerRadius = new CornerRadius(0);
        ShowMiniControls(false);
    }

    // ───────────────────────────── Screens and corners ─────────────────────────────

    private int MinWindowWidth => (int)Math.Round(240 * WindowScale);

    private string MiniWindowCorner
    {
        get
        {
            var saved = _settings.String(MiniWindowCornerSetting);
            return saved is "top-left" or "top-right" or "bottom-left" or "bottom-right" ? saved
                : Loc.Arabic ? "bottom-left" : "bottom-right";
        }
    }

    private DisplayArea SavedDisplay() =>
        ParsePoint(_settings.String(MiniWindowDisplaySetting)) is { } origin
            ? DisplayArea.GetFromPoint(new PointInt32((int)origin.X + 1, (int)origin.Y + 1), DisplayAreaFallback.Nearest)
            : DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest);

    private Point WindowCorner(string corner, SizeInt32 size, RectInt32 area)
    {
        var margin = 16 * WindowScale; // clear of the screen's edges and the taskbar (the work area leaves it out)
        var x = corner.EndsWith("left", StringComparison.Ordinal) ? area.X + margin - _insets.Left : area.X + area.Width - size.Width - margin + _insets.Right;
        var y = corner.StartsWith("top", StringComparison.Ordinal) ? area.Y + margin - _insets.Top : area.Y + area.Height - size.Height - margin + _insets.Bottom;
        return new Point(Math.Round(x), Math.Round(y));
    }

    /// <summary>Where the window may sit with its visible frame wholly on the screen's work area.</summary>
    private (double MinX, double MinY, double MaxX, double MaxY) Room(SizeInt32 size, RectInt32 area)
    {
        var minX = area.X - _insets.Left;
        var minY = area.Y - _insets.Top;
        return (minX, minY, Math.Max(minX, area.X + area.Width - size.Width + _insets.Right), Math.Max(minY, area.Y + area.Height - size.Height + _insets.Bottom));
    }

    private Point Clamp(Point at, SizeInt32 size, RectInt32 area)
    {
        var room = Room(size, area);
        return new Point(Math.Clamp(at.X, room.MinX, room.MaxX), Math.Clamp(at.Y, room.MinY, room.MaxY));
    }

    private static Point? ParsePoint(string text)
    {
        var parts = text.Split(',');
        return parts.Length == 2 && int.TryParse(parts[0], out var x) && int.TryParse(parts[1], out var y) ? new Point(x, y) : null;
    }

    // ───────────────────────────── Dragging and throwing the window ─────────────────────────────

    private void WindowPressed(PointerRoutedEventArgs e)
    {
        StopWindowMotion();
        var cursor = Cursor();
        _miniDragging = true;
        _miniMoved = false;
        _miniPressAt = cursor;
        _windowGrab = new Point(cursor.X - AppWindow.Position.X, cursor.Y - AppWindow.Position.Y);
        _windowMotion.Position = new Point(AppWindow.Position.X, AppWindow.Position.Y);
        _miniTrail.Clear();
        _miniClock.Restart();
        _miniTrail.Add((0, cursor));
        MiniOverlay.CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void WindowMoved()
    {
        var cursor = Cursor();
        if (!_miniMoved && Math.Abs(cursor.X - _miniPressAt.X) + Math.Abs(cursor.Y - _miniPressAt.Y) < 5 * WindowScale) return;
        _miniMoved = true;
        var now = _miniClock.Elapsed.TotalSeconds;
        _miniTrail.Add((now, cursor));
        _miniTrail.RemoveAll(s => now - s.Time > 0.1);
        var raw = new Point(cursor.X - _windowGrab.X, cursor.Y - _windowGrab.Y);
        var area = DisplayArea.GetFromPoint(new PointInt32((int)cursor.X, (int)cursor.Y), DisplayAreaFallback.Nearest).WorkArea;
        _windowMotion.Position = WindowRubberBand(raw, Room(AppWindow.Size, area), area);
        MoveWindowTo(_windowMotion.Position);
    }

    /// <summary>Let go: to the corner the throw was heading for, or (Free) where it is, kept on the screen.</summary>
    private void EndWindowDrag()
    {
        if (!_miniDragging) return;
        _miniDragging = false;
        if (!_miniMoved) return;
        var velocity = TrailVelocity();
        var size = AppWindow.Size;
        const double Projection = 0.18;
        var landing = new Point(_windowMotion.Position.X + velocity.X * Projection, _windowMotion.Position.Y + velocity.Y * Projection);
        var centre = new PointInt32((int)(landing.X + size.Width / 2.0), (int)(landing.Y + size.Height / 2.0));
        var display = DisplayArea.GetFromPoint(centre, DisplayAreaFallback.Nearest);
        if (MiniWindowFree)
        {
            _windowMotion.Target = Clamp(_windowMotion.Position, size, display.WorkArea);
            _windowMotion.Velocity = default; // it stays where it was let go
        }
        else
        {
            var corner = new[] { "top-left", "top-right", "bottom-left", "bottom-right" }
                .MinBy(c => { var p = WindowCorner(c, size, display.WorkArea); return Math.Pow(p.X - landing.X, 2) + Math.Pow(p.Y - landing.Y, 2); })!;
            _settings.Set(MiniWindowCornerSetting, corner);
            _windowMotion.Target = WindowCorner(corner, size, display.WorkArea);
            _windowMotion.Velocity = velocity;
        }
        _settings.Set(MiniWindowDisplaySetting, $"{display.OuterBounds.X},{display.OuterBounds.Y}");
        StartWindowMotion();
        if (!_miniPointerOver) ShowMiniControls(false);
    }

    private Point TrailVelocity()
    {
        if (_miniTrail.Count < 2 || _miniClock.Elapsed.TotalSeconds - _miniTrail[^1].Time >= 0.08) return default;
        var (t0, p0) = _miniTrail[0];
        var (t1, p1) = _miniTrail[^1];
        var span = Math.Max(t1 - t0, 0.008);
        return new Point((p1.X - p0.X) / span, (p1.Y - p0.Y) / span);
    }

    private static Point WindowRubberBand(Point p, (double MinX, double MinY, double MaxX, double MaxY) room, RectInt32 area)
    {
        return new Point(Band(p.X, room.MinX, room.MaxX, area.Width), Band(p.Y, room.MinY, room.MaxY, area.Height));

        static double Band(double v, double min, double max, double dimension)
        {
            if (v < min) return min - Stretch(min - v, dimension);
            if (v > max) return max + Stretch(v - max, dimension);
            return v;
        }

        static double Stretch(double past, double dimension) => (1 - 1 / (past * 0.55 / Math.Max(dimension, 1) + 1)) * dimension;
    }

    private void MoveWindowTo(Point at) => AppWindow.Move(new PointInt32((int)Math.Round(at.X), (int)Math.Round(at.Y)));

    private void StartWindowMotion()
    {
        if (_windowAnimating) return;
        _windowAnimating = true;
        _windowFrameClock.Restart();
        CompositionTarget.Rendering += WindowFrame;
    }

    private void StopWindowMotion()
    {
        if (!_windowAnimating) return;
        _windowAnimating = false;
        CompositionTarget.Rendering -= WindowFrame;
    }

    private void WindowFrame(object? sender, object e)
    {
        var dt = _windowFrameClock.Elapsed.TotalSeconds;
        _windowFrameClock.Restart();
        var settled = _windowMotion.Step(Math.Min(dt, 0.05));
        MoveWindowTo(_windowMotion.Position);
        if (!settled) return;
        StopWindowMotion();
        if (MiniWindowFree) _settings.Set(MiniWindowPlaceSetting, $"{(int)_windowMotion.Position.X},{(int)_windowMotion.Position.Y}");
    }

    // ───────────────────────────── Resizing at the video's shape ─────────────────────────────

    private delegate nint SubclassProc(nint hwnd, uint message, nint wParam, nint lParam, nint id, nint data);

    [DllImport("comctl32.dll")] private static extern bool SetWindowSubclass(nint hwnd, SubclassProc proc, nint id, nint data);
    [DllImport("comctl32.dll")] private static extern bool RemoveWindowSubclass(nint hwnd, SubclassProc proc, nint id);
    [DllImport("comctl32.dll")] private static extern nint DefSubclassProc(nint hwnd, uint message, nint wParam, nint lParam);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out CursorPoint point);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out Rect32 rect);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint hwnd, int attribute, out Rect32 value, int size);

    private Rect32 _insets; // the invisible resize borders: window rectangle minus the visible frame, per side

    private Rect32 FrameInsets()
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        if (!GetWindowRect(hwnd, out var window) || DwmGetWindowAttribute(hwnd, 9 /* DWMWA_EXTENDED_FRAME_BOUNDS */, out var frame, 16) != 0) return default;
        return new Rect32 { Left = frame.Left - window.Left, Top = frame.Top - window.Top, Right = window.Right - frame.Right, Bottom = window.Bottom - frame.Bottom };
    }

    [StructLayout(LayoutKind.Sequential)] private struct CursorPoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct Rect32 { public int Left, Top, Right, Bottom; }

    private const uint WmSizing = 0x0214, WmExitSizeMove = 0x0232;

    private static Point Cursor() => GetCursorPos(out var p) ? new Point(p.X, p.Y) : default;

    private void HookSizing(bool on)
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        if (on && _sizingHook is null)
        {
            _sizingHook = SizingProc;
            SetWindowSubclass(hwnd, _sizingHook, 19, 0);
        }
        else if (!on && _sizingHook is not null)
        {
            RemoveWindowSubclass(hwnd, _sizingHook, 19);
            _sizingHook = null;
        }
    }

    /// <summary>While an edge is dragged the other side follows, keeping the video's shape; let go, the width is kept and the window settles again.</summary>
    private nint SizingProc(nint hwnd, uint message, nint wParam, nint lParam, nint id, nint data)
    {
        if (message == WmSizing && _miniWindow)
        {
            var r = Marshal.PtrToStructure<Rect32>(lParam);
            var aspect = VideoAspect;
            var (padW, padH) = (_insets.Left + _insets.Right, _insets.Top + _insets.Bottom); // the video is the frame inside the borders
            var edge = (int)wParam; // 1 left, 2 right, 3 top, 4 top left, 5 top right, 6 bottom, 7 bottom left, 8 bottom right
            if (edge is 3 or 6)
            {
                var h = Math.Max(r.Bottom - r.Top - padH, (int)(MinWindowWidth / aspect));
                var w = (int)Math.Round(h * aspect);
                r.Right = r.Left + w + padW;
                if (edge == 3) r.Top = r.Bottom - h - padH; else r.Bottom = r.Top + h + padH;
            }
            else
            {
                var w = Math.Max(r.Right - r.Left - padW, MinWindowWidth);
                var h = (int)Math.Round(w / aspect);
                if (edge is 1 or 4 or 7) r.Left = r.Right - w - padW; else r.Right = r.Left + w + padW;
                if (edge is 4 or 5) r.Top = r.Bottom - h - padH; else r.Bottom = r.Top + h + padH;
            }
            Marshal.StructureToPtr(r, lParam, false);
            return 1;
        }
        if (message == WmExitSizeMove && _miniWindow && !_miniDragging)
        {
            DispatcherQueue.EnqueueGuarded(() =>
            {
                if (!_miniWindow) return;
                _settings.Set(MiniWindowWidthSetting, AppWindow.Size.Width - _insets.Left - _insets.Right);
                var display = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest);
                _windowMotion.Position = new Point(AppWindow.Position.X, AppWindow.Position.Y);
                _windowMotion.Velocity = default;
                _windowMotion.Target = MiniWindowFree
                    ? Clamp(_windowMotion.Position, AppWindow.Size, display.WorkArea)
                    : WindowCorner(MiniWindowCorner, AppWindow.Size, display.WorkArea);
                StartWindowMotion();
            });
        }
        return DefSubclassProc(hwnd, message, wParam, lParam);
    }
}
