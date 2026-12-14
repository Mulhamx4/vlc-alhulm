using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using VlcAlHulm.Controls;
using Windows.System;

namespace VlcAlHulm.Settings;

/// <summary>Small helpers shared by the settings controls.</summary>
internal static class Ui
{
    public static Brush B(FrameworkElement owner, string token) => Theme.Brush(owner, token + ".Brush");

    public static Style S(string key) => (Style)Application.Current.Resources[key];

    public static FontFamily Font => AppFonts.Current;

    public static TextBlock Text(FrameworkElement owner, string text, string fg = "FG.A2", double size = 14, bool semibold = false)
    {
        return new TextBlock
        {
            Text = text,
            FontFamily = Font,
            FontSize = size,
            FontWeight = semibold ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = B(owner, fg),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
    }

    /// <summary>
    /// Text fields of the settings: #090909 with a 2px #191919 frame, radius 6 (Figma "Frame 86").
    /// The Fluent hover/focus colours are replaced so the field keeps the design's look.
    /// </summary>
    public static TextBox Field(FrameworkElement owner, string text, string placeholder = "")
    {
        var box = new TextBox
        {
            Text = text,
            PlaceholderText = placeholder,
            FontFamily = Font,
            FontSize = 14,
            MinHeight = 36,
            Padding = new Thickness(12, 7, 12, 0),
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(2),
            Background = B(owner, "BG.B2"),
            BorderBrush = B(owner, "BG.A4"),
            Foreground = B(owner, "FG.A2"),
            PlaceholderForeground = B(owner, "FG.A4"),
        };
        box.Resources["TextControlBackgroundPointerOver"] = B(owner, "BG.B2");
        box.Resources["TextControlBackgroundFocused"] = B(owner, "BG.B2");
        box.Resources["TextControlBorderBrushPointerOver"] = B(owner, "Divider.Bright");
        box.Resources["TextControlBorderBrushFocused"] = B(owner, "Accent.DIm");
        box.Resources["TextControlForegroundPointerOver"] = B(owner, "FG.A1");
        box.Resources["TextControlForegroundFocused"] = B(owner, "Text.Strong");
        box.Resources["TextControlPlaceholderForegroundPointerOver"] = B(owner, "FG.A4");
        box.Resources["TextControlPlaceholderForegroundFocused"] = B(owner, "FG.A4");
        box.Resources["TextControlBorderThemeThicknessFocused"] = new Thickness(2);
        return box;
    }
}

/// <summary>
/// The Windows on/off switch (plan 1, note 5) in the app's accent colour, with its "On" / "Off"
/// text in the app's language. Narrator reads the setting's name and the switch's state.
/// </summary>
internal sealed partial class SettingToggle : UserControl
{
    private readonly ToggleSwitch _switch;

    public event EventHandler<bool>? Toggled;

    public SettingToggle(bool on, string name)
    {
        // ToggleSwitch is sealed, so this wraps one.
        _switch = new ToggleSwitch
        {
            IsOn = on,
            OnContent = Loc.T("On"),
            OffContent = Loc.T("Off"),
            MinWidth = 0,
        };
        AutomationProperties.SetName(_switch, name);
        foreach (var state in new[] { "", "PointerOver", "Pressed" })
        {
            _switch.Resources["ToggleSwitchFillOn" + state] = Ui.B(this, state == "Pressed" ? "Accent.DIm" : "Accent.Main");
            _switch.Resources["ToggleSwitchStrokeOn" + state] = Ui.B(this, "Accent.Main");
        }
        _switch.Toggled += (_, _) => Toggled?.Invoke(this, _switch.IsOn);
        HorizontalAlignment = HorizontalAlignment.Right;
        Content = _switch;
    }
}

/// <summary>
/// "wrapper" > "range": a 320x16 #090909 track, radius 6, filled #371F06 up to an
/// 8x24 #AB6314 thumb, with tick marks and the tick labels under it. Value is 0..1.
/// </summary>
internal sealed partial class SettingSlider : UserControl
{
    private const double ResetRoom = 28; // the ↺ button and its gap, taken from the track's width
    private readonly double TrackWidth, Inner;
    private readonly Border _fill;
    private readonly Border _thumb;
    private readonly Grid _track;
    private readonly string _name;
    private readonly double? _default;
    private readonly Button? _reset;
    private double _value;
    private bool _skipRelease;

    public event EventHandler<double>? Committed;

    /// <param name="default">
    /// Plan 1 note 9: where the slider starts (0..1). With it, a small ↺ beside the track shows while the
    /// value differs and puts it back, and so does a double-click on the track.
    /// </param>
    public SettingSlider(double value, IReadOnlyList<string> ticks, string name, double width = 320, double? @default = null)
    {
        _name = name;
        _default = @default is { } start ? Math.Clamp(start, 0, 1) : null;
        TrackWidth = _default is null ? width : width - ResetRoom;
        Inner = TrackWidth - 4;
        _value = Math.Clamp(value, 0, 1);
        IsTabStop = true;
        UseSystemFocusVisuals = true;
        Width = width;
        HorizontalAlignment = HorizontalAlignment.Right;
        AutomationProperties.SetName(this, name);

        _fill = new Border
        {
            Height = 12, CornerRadius = new CornerRadius(4), Margin = new Thickness(2, 0, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left, Background = Ui.B(this, "BG.AccentBright"),
        };
        var marks = new Canvas { Height = 6, Margin = new Thickness(2, 0, 2, 0), IsHitTestVisible = false };
        for (var i = 0; i < ticks.Count && ticks.Count > 1; i++)
        {
            var mark = new Rectangle { Width = 2, Height = 6, Fill = Ui.B(this, "Divider.Dim") };
            Canvas.SetLeft(mark, Inner * i / (ticks.Count - 1) - 1);
            marks.Children.Add(mark);
        }
        _thumb = new Border
        {
            Width = 8, Height = 24, CornerRadius = new CornerRadius(4),
            HorizontalAlignment = HorizontalAlignment.Left, Background = Ui.B(this, "Accent.DIm"),
        };
        _track = new Grid
        {
            Height = 24,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), // hit-testable
            Children =
            {
                new Grid
                {
                    Height = 16, CornerRadius = new CornerRadius(6), Background = Ui.B(this, "BG.B2"),
                    Children = { _fill, marks },
                },
                _thumb,
            },
        };
        _track.PointerPressed += (_, e) =>
        {
            _track.CapturePointer(e.Pointer);
            // The player panels rebuild their page after each change, so the second click of a double-click
            // lands on a new slider; DoubleClick remembers the first one by the slider's name.
            if (_default is not null && DoubleClick.Second(_name, e))
            {
                _skipRelease = true;
                Reset();
                return;
            }
            Drag(e);
        };
        _track.PointerMoved += (_, e) => { if (_track.PointerCaptures?.Count > 0 && !_skipRelease) Drag(e); };
        _track.PointerReleased += (_, e) =>
        {
            _track.ReleasePointerCapture(e.Pointer);
            if (_skipRelease) { _skipRelease = false; return; }
            Committed?.Invoke(this, _value);
        };
        KeyDown += OnKeyDown;

        var panel = new StackPanel { Spacing = 10, Width = TrackWidth, Children = { _track } };
        if (ticks.Count > 0)
        {
            var labels = new Canvas { Height = 15 };
            for (var i = 0; i < ticks.Count; i++)
            {
                var text = Ui.Text(this, ticks[i], "FG.A3", 12);
                text.Width = 40;
                var x = ticks.Count == 1 ? 0 : 2 + Inner * i / (ticks.Count - 1);
                text.TextAlignment = i == 0 ? TextAlignment.Left : i == ticks.Count - 1 ? TextAlignment.Right : TextAlignment.Center;
                Canvas.SetLeft(text, i == 0 ? 0 : i == ticks.Count - 1 ? TrackWidth - 40 : x - 20);
                labels.Children.Add(text);
            }
            panel.Children.Add(labels);
        }
        if (_default is null)
        {
            Content = panel;
        }
        else
        {
            _reset = new Button
            {
                Style = Ui.S("IconButton"), Width = 20, Height = 24, Padding = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Right,
                Content = new VIcon { Glyph = "replay", Size = 16 },
            };
            ToolTipService.SetToolTip(_reset, Loc.T("Reset"));
            AutomationProperties.SetName(_reset, $"{Loc.T("Reset")}: {name}");
            _reset.Click += (_, _) => { Reset(); Focus(FocusState.Programmatic); };
            var row = new Grid { ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = new GridLength(ResetRoom) } } };
            Grid.SetColumn(_reset, 1);
            row.Children.Add(panel);
            row.Children.Add(_reset);
            Content = row;
        }
        Place();
    }

    /// <summary>Back to where the slider starts, as if dragged there.</summary>
    public void Reset()
    {
        if (_default is not { } start) return;
        _value = start;
        Place();
        Committed?.Invoke(this, _value);
    }

    private void Drag(PointerRoutedEventArgs e)
    {
        _value = Math.Clamp((e.GetCurrentPoint(_track).Position.X - 2) / Inner, 0, 1);
        Place();
    }

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var step = e.Key switch { VirtualKey.Left or VirtualKey.Down => -0.05, VirtualKey.Right or VirtualKey.Up => 0.05, _ => 0 };
        if (step == 0) return;
        _value = Math.Clamp(_value + step, 0, 1);
        Place();
        Committed?.Invoke(this, _value);
        e.Handled = true;
    }

    private void Place()
    {
        _fill.Width = Math.Max(0, Inner * _value);
        _thumb.Margin = new Thickness(Math.Clamp(2 + Inner * _value - 4, 0, TrackWidth - 8), 0, 0, 0);
        AutomationProperties.SetItemStatus(this, $"{_value:P0}");
        // Shown while the value is off its start by more than about half a pixel of track.
        if (_reset is not null) _reset.Visibility = Math.Abs(_value - _default!.Value) * Inner > 0.5 ? Visibility.Visible : Visibility.Collapsed;
    }
}

/// <summary>
/// A double-click by press times, for controls whose element is rebuilt between the two clicks: the second
/// press within Windows' double-click time, near the first and on a control with the same key.
/// </summary>
internal static class DoubleClick
{
    private static readonly Windows.UI.ViewManagement.UISettings System = new();
    private static string? _key;
    private static long _at;
    private static Windows.Foundation.Point _where;

    public static bool Second(string key, PointerRoutedEventArgs e)
    {
        var now = Environment.TickCount64;
        var where = e.GetCurrentPoint(null).Position;
        var second = _key == key && now - _at <= System.DoubleClickTime
            && Math.Abs(where.X - _where.X) <= 4 && Math.Abs(where.Y - _where.Y) <= 4;
        // A third press starts over rather than counting as another double-click.
        (_key, _at, _where) = second ? (null, 0, default) : (key, now, where);
        return second;
    }
}

/// <summary>
/// The equalizer of "Settings - audio": a "Close Equalizer" header over 11 vertical bands
/// (Preamp, 60 Hz … 16 KHz) with their dB boxes. Values are dB, -20..+20.
/// </summary>
internal sealed partial class EqualizerPanel : StackPanel
{
    public static readonly string[] Labels =
        ["Preamp", "60 Hz", "170 Hz", "310 Hz", "600 Hz", "1 KHz", "3 KHz", "6 KHz", "12 KHz", "14 KHz", "16 KHz"];

    private const double Range = 20, BandHeight = 320;
    private readonly double[] _values;

    public event EventHandler<double[]>? Committed;

    public EqualizerPanel(double[] values, bool open)
    {
        _values = values.Length == Labels.Length ? values : new double[Labels.Length];
        Spacing = 20;
        var bands = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center };
        for (var i = 0; i < Labels.Length; i++) bands.Children.Add(Band(i));
        bands.Visibility = open ? Visibility.Visible : Visibility.Collapsed;

        var caption = Ui.Text(this, open ? "Close Equalizer" : "Open Equalizer");
        caption.ClearValue(TextBlock.ForegroundProperty); // follows the button
        var chevron = new VIcon { Glyph = open ? "chevron.down" : "chevron.right" };
        var header = new Button
        {
            Style = Ui.S("IconButton"),
            HorizontalAlignment = HorizontalAlignment.Center,
            Padding = new Thickness(8, 2, 4, 2),
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { caption, chevron } },
        };
        header.Click += (_, _) =>
        {
            var show = bands.Visibility != Visibility.Visible;
            bands.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            caption.Text = show ? "Close Equalizer" : "Open Equalizer";
            chevron.Glyph = show ? "chevron.down" : "chevron.right";
        };
        Children.Add(header);
        Children.Add(bands);
    }

    private StackPanel Band(int index)
    {
        var fill = new Border
        {
            Width = 12, CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 2), Background = Ui.B(this, "BG.AccentBright"),
        };
        var thumb = new Border
        {
            Width = 28, Height = 8, CornerRadius = new CornerRadius(4),
            VerticalAlignment = VerticalAlignment.Top, Background = Ui.B(this, "Accent.DIm"),
        };
        var db = Ui.Text(this, "", "FG.A2", 12);
        db.HorizontalAlignment = HorizontalAlignment.Center;

        var track = new Grid
        {
            Width = 28, Height = BandHeight,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            Children =
            {
                new Border
                {
                    Width = 16, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1),
                    Background = Ui.B(this, "BG.B2"), BorderBrush = Ui.B(this, "BG.A4"),
                },
                fill,
                thumb,
            },
        };
        AutomationProperties.SetName(track, Labels[index]);

        void Place()
        {
            var norm = (_values[index] + Range) / (2 * Range);
            fill.Height = Math.Max(0, (BandHeight - 4) * norm);
            thumb.Margin = new Thickness(0, (BandHeight - 8) * (1 - norm), 0, 0);
            db.Text = $"{_values[index]:0.0} dB";
        }

        void Drag(PointerRoutedEventArgs e)
        {
            var y = e.GetCurrentPoint(track).Position.Y;
            var norm = Math.Clamp(1 - (y - 4) / (BandHeight - 8), 0, 1);
            _values[index] = Math.Round(-Range + 2 * Range * norm, 1);
            Place();
        }

        var reset = false;
        track.PointerPressed += (_, e) =>
        {
            track.CapturePointer(e.Pointer);
            // Plan 1 note 9: a double-click puts the band back at 0 dB.
            reset = DoubleClick.Second("equalizer " + Labels[index], e);
            if (reset)
            {
                _values[index] = 0;
                Place();
                return;
            }
            Drag(e);
        };
        track.PointerMoved += (_, e) => { if (track.PointerCaptures?.Count > 0 && !reset) Drag(e); };
        track.PointerReleased += (_, e) => { track.ReleasePointerCapture(e.Pointer); Committed?.Invoke(this, (double[])_values.Clone()); };
        Place();

        var label = Ui.Text(this, Labels[index], "FG.A3");
        label.HorizontalAlignment = HorizontalAlignment.Center;
        return new StackPanel
        {
            Width = 60,
            Spacing = 12,
            Children =
            {
                track,
                new Border { Height = 8 },
                label,
                new Border
                {
                    Width = 60, Height = 32, CornerRadius = new CornerRadius(6),
                    Background = Ui.B(this, "BG.B1"), Child = db,
                },
            },
        };
    }
}
