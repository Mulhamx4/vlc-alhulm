using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using VlcAlHulm.Controls;
using VlcAlHulm.Engine;
using Windows.Foundation;

namespace VlcAlHulm;

// Plan 1, Y2: like YouTube, the controls and the pointer go away after a few seconds without movement while
// a video plays, in the window as well as in full screen (Settings › Interface › Auto-hide the controls).
// They stay while the video is paused, while the pointer is on them, and while a panel or dialog is open.
public sealed partial class MainWindow
{

    private bool _cursorHidden;
    private bool _pointerOnBars;
    private Point? _lastPointer;

    private string AutoHide => _settings.String("interface/auto-hide-the-controls");

    /// <summary>The controls hide when idle: always, or in full screen only, or never.</summary>
    private bool BarsHide => AutoHide switch { "Never" => false, "Always" => true, _ => _fullscreen };

    /// <summary>
    /// Hiding controls float over the video, so the picture does not jump when they come and go. Not while
    /// Customize Player is open: its dialog dims the video row, and the bars must stay clear of that to take drops.
    /// </summary>
    private bool BarsFloat => (_fullscreen || BarsHide) && _editBars is null;

    private void WireAutoHide()
    {
        _hideControlsTimer.Tick += (_, _) => HideBarsIfIdle();
        BottomBars.PointerEntered += (_, _) => { _pointerOnBars = true; ShowBars(); };
        BottomBars.PointerExited += (_, _) => { _pointerOnBars = false; ShowBars(); };
    }

    /// <summary>Puts the controls under the video or over its bottom edge, with a shade that keeps them readable.</summary>
    private void PlaceBars()
    {
        var floating = BarsFloat;
        Grid.SetRow(BottomBars, floating ? 1 : 2);
        BottomBars.VerticalAlignment = floating ? VerticalAlignment.Bottom : VerticalAlignment.Stretch;
        BottomBars.Background = floating ? Shade() : Theme.Brush(Root, "BG.A3.Brush");
    }

    /// <summary>The bar's own colour, see-through at the top and nearly solid at the bottom.</summary>
    private Brush Shade()
    {
        var c = Theme.Brush(Root, "BG.A3.Brush") is SolidColorBrush s ? s.Color : Microsoft.UI.Colors.Black;
        return new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(0, 1),
            GradientStops =
            {
                new GradientStop { Color = Windows.UI.Color.FromArgb(0x99, c.R, c.G, c.B), Offset = 0 },
                new GradientStop { Color = Windows.UI.Color.FromArgb(0xF2, c.R, c.G, c.B), Offset = 1 },
            },
        };
    }

    /// <summary>Brings the controls and the pointer back and starts the idle count again.</summary>
    private void ShowBars()
    {
        SetCursorHidden(false);
        if (_mode == Mode.Player && !_miniWindow && BottomBars.Visibility != Visibility.Visible) BottomBars.Visibility = Visibility.Visible;
        _hideControlsTimer.Stop();
        if (BarsHide) _hideControlsTimer.Start();
        PlaceUpNext();
    }

    private bool KeepBars =>
        !BarsHide || _mode != Mode.Player || _miniWindow || _engine.State != PlaybackState.Playing || _pointerOnBars
        || _panelKind != PanelKind.None || _editBars is not null || RailLibraryOpen
        || SettingsOverlay.Visibility == Visibility.Visible || DialogOverlay.Visibility == Visibility.Visible;

    private void HideBarsIfIdle()
    {
        _hideControlsTimer.Stop();
        if (KeepBars) return; // shown again by the next movement or state change
        BottomBars.Visibility = Visibility.Collapsed;
        PlaceUpNext();
        SetCursorHidden(true);
    }

    // WinUI keeps its own cursor shown whatever ShowCursor or SetCursor say. What it takes is an element's
    // ProtectedCursor, so the root gets a blank cursor: resource 101, written into the exe by
    // Build/BlankCursor.targets. ProtectedCursor is protected, hence the reflection.
    private static readonly System.Reflection.PropertyInfo? CursorProperty =
        typeof(UIElement).GetProperty("ProtectedCursor", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
    private InputCursor? _blankCursor;
    private bool _blankFailed;

    private void SetCursorHidden(bool hide)
    {
        if (hide == _cursorHidden) return;
        if (hide && _blankCursor is null && !_blankFailed)
        {
            try { _blankCursor = InputDesktopResourceCursor.Create(101); }
            catch (Exception) { _blankFailed = true; } // an exe built without the resource: the pointer just stays
        }
        if (hide && _blankCursor is null) return;
        _cursorHidden = hide;
        CursorProperty?.SetValue(Root, hide ? _blankCursor : null);
    }

    private void Root_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        // Controls going away under a still pointer raise a move too: only a real move wakes them.
        var at = e.GetCurrentPoint(Root).Position;
        if (_lastPointer is { } last && Math.Abs(last.X - at.X) < 1 && Math.Abs(last.Y - at.Y) < 1) return;
        _lastPointer = at;
        ShowBars();
    }
}
