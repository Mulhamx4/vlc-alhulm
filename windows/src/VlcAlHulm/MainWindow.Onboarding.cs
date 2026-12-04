using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using VlcAlHulm.Controls;
using VlcAlHulm.Settings;
using Windows.Foundation;
using Windows.Storage.Pickers;

namespace VlcAlHulm;

/// <summary>
/// First run (Figma "Onboarding" 1899:3055, 1902:3670 … 6465, 1902:6770): welcome and media folder,
/// theme and accent colour over a small picture of the player, then the basic keyboard shortcuts.
/// Each step is a 1090x759 canvas laid out at the design's coordinates, centred in the window.
/// Theme and accent apply as they are picked; Finish stores "onboarding/done".
/// </summary>
public sealed partial class MainWindow
{
    private const double OnboardingWidth = 1090, OnboardingHeight = 759;

    private static readonly string[] AccentNames = ["Orange", "Red", "Yellow", "Green", "Teal", "Blue", "Purple", "Pink", "Grey"];

    private int _onboardingStep;
    private string _onboardingFolder = "";

    private void ShowOnboarding()
    {
        _onboardingFolder = Library.Library.Root(Library.MediaKind.Video);
        OnboardingOverlay.Visibility = Visibility.Visible;
        ShowOnboardingStep(0);
    }

    private void ShowOnboardingStep(int step)
    {
        _onboardingStep = step;
        var canvas = new Canvas { Width = OnboardingWidth, Height = OnboardingHeight };
        switch (step)
        {
            case 0: WelcomeStep(canvas); break;
            case 1: ThemeStep(canvas); break;
            default: ShortcutsStep(canvas); break;
        }
        OnboardingOverlay.Children.Clear();
        OnboardingOverlay.Children.Add(new Viewbox { Child = canvas, StretchDirection = StretchDirection.DownOnly });
    }

    /// <summary>Rebuilt after the click that changed the theme or accent has finished (it lives in the old canvas).</summary>
    private void RefreshOnboarding() =>
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (OnboardingOverlay.Visibility == Visibility.Visible) ShowOnboardingStep(_onboardingStep);
        });

    // ───────────────────────────── 1. Welcome (1899:3055) ─────────────────────────────

    private void WelcomeStep(Canvas canvas)
    {
        Place(canvas, new VIcon { Glyph = "vlc", Size = 141, Foreground = Ui.B(Root, "Accent.Logo") }, 475, 116);
        Place(canvas, Centred(Light("Welcome to VLC!", "Text.Strong", 32), OnboardingWidth), 0, 286);

        var about = Light("VLC is a free and open source cross-platform multimedia player and framework that plays most " +
                          "multimedia files as well as DVDs, Audio CDs, VCDs, and various streaming protocols.", "FG.A1", 16);
        about.TextWrapping = TextWrapping.Wrap;
        about.TextTrimming = TextTrimming.None;
        about.LineHeight = 28;
        Place(canvas, Centred(about, 595), 248, 362);

        Place(canvas, Ui.Text(Root, "Choose a Media Folder to get started with", "FG.A2"), 248, 500);
        var field = Ui.Field(Root, _onboardingFolder);
        field.FontSize = 16;
        field.Width = 471;
        field.Padding = new Thickness(14, 6, 14, 0);
        field.TextChanged += (_, _) => _onboardingFolder = field.Text.Trim();
        AutomationProperties.SetName(field, "Media folder");
        Place(canvas, field, 248, 533);

        var browse = FlowButton("Browse", "BG.A3", "FG.A2", 114, 36, semibold: false);
        browse.Click += async (_, _) =>
        {
            var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.VideosLibrary };
            picker.FileTypeFilter.Add("*");
            WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
            if (await picker.PickSingleFolderAsync() is { } folder) field.Text = folder.Path;
        };
        Place(canvas, browse, 729, 533);

        var next = FlowButton("Next", "Accent.Main", "FG.B1");
        next.Click += async (_, _) =>
        {
            if (!Directory.Exists(_onboardingFolder))
            {
                await ShowMessageAsync("Media folder", $"There is no folder at \"{_onboardingFolder}\".");
                return;
            }
            _settings.Set("library/video-folder", _onboardingFolder);
            ShowOnboardingStep(1);
        };
        Place(canvas, next, 928, 671);
    }

    // ───────────────────────────── 2. Theme and colour (1902:3670 …) ─────────────────────────────

    private void ThemeStep(Canvas canvas)
    {
        Place(canvas, PlayerPicture(), 17, 19);
        Place(canvas, Centred(Light("Select your preferred theme and color.", "FG.A1", 24), OnboardingWidth), 0, 173);

        var theme = _settings.String("global/theme");
        string[] themes = ["Light", "Dark", "System"];
        for (var i = 0; i < themes.Length; i++)
        {
            Place(canvas, ThemeSwatch(themes[i], theme == themes[i]), 331 + 156 * i, 286);
        }

        var accent = _settings.String("global/accent-color");
        var colours = _settings.Row("global/accent-color")?.Options ?? [];
        for (var i = 0; i < colours.Count; i++)
        {
            if (!TryParseColor(colours[i], out var colour)) continue;
            var hex = colours[i];
            Place(canvas, AccentDot(hex, colour, i < AccentNames.Length ? AccentNames[i] : hex,
                                    string.Equals(hex, accent, StringComparison.OrdinalIgnoreCase)), 41 + 80 * i, 655);
        }

        var back = FlowButton("Back", "BG.A3", "FG.A2");
        back.Click += (_, _) => ShowOnboardingStep(0);
        Place(canvas, back, 820, 671);
        var next = FlowButton("Next", "Accent.Main", "FG.B1");
        next.Click += (_, _) => ShowOnboardingStep(2);
        Place(canvas, next, 928, 671);
    }

    /// <summary>116px tile (radius 19, 4px accent ring when chosen) around a 100px sample (radius 12).</summary>
    private Button ThemeSwatch(string name, bool selected)
    {
        Brush sample = name switch
        {
            "Light" => Solid(0xAF),
            "Dark" => Solid(0x22),
            // "System": dark below a steep diagonal, light above it (the design's hard-stop gradient).
            _ => new LinearGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute,
                StartPoint = new Point(-4, 78), EndPoint = new Point(102, 22),
                GradientStops =
                {
                    new GradientStop { Color = Solid(0x22).Color, Offset = 0.5 },
                    new GradientStop { Color = Solid(0xAF).Color, Offset = 0.5 },
                },
            },
        };
        var tile = new Border
        {
            Width = 116, Height = 116, CornerRadius = new CornerRadius(19), BorderThickness = new Thickness(4),
            BorderBrush = selected ? Ui.B(Root, "Accent.Main") : null,
            Child = new Border { Width = 100, Height = 100, CornerRadius = new CornerRadius(12), Background = sample },
        };
        var label = Light(name, "FG.A2", 16);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        var button = new Button
        {
            Style = Ui.S("PlainButton"), Padding = new Thickness(0), Background = null,
            Content = new StackPanel { Spacing = 22, Children = { tile, label } },
        };
        AutomationProperties.SetName(button, name);
        AutomationProperties.SetItemStatus(button, selected ? "Selected" : "");
        button.Click += (_, _) => { _settings.Set("global/theme", name); RefreshOnboarding(); };
        return button;
    }

    /// <summary>64px spot: a 40px dot, half-transparent unless chosen; the chosen one has a 4px ring at 30%.</summary>
    private Button AccentDot(string hex, Windows.UI.Color colour, string name, bool selected)
    {
        var spot = new Grid { Width = 64, Height = 64, Opacity = selected ? 1 : 0.5 };
        if (selected)
        {
            spot.Children.Add(new Ellipse { Stroke = new SolidColorBrush(colour) { Opacity = 0.3 }, StrokeThickness = 4 });
        }
        spot.Children.Add(new Ellipse { Width = 40, Height = 40, Fill = new SolidColorBrush(colour) });
        var button = new Button
        {
            Style = Ui.S("PlainButton"), Padding = new Thickness(0), Background = null,
            CornerRadius = new CornerRadius(32), Content = spot,
        };
        AutomationProperties.SetName(button, $"{name} accent");
        AutomationProperties.SetItemStatus(button, selected ? "Selected" : "");
        button.Click += (_, _) => { _settings.Set("global/accent-color", hex); RefreshOnboarding(); };
        return button;
    }

    /// <summary>
    /// The player at 55% (Figma "Player" 1902:4021): a 22px title bar with the cone, black picture,
    /// and a 29px control bar whose play button and played part take the accent.
    /// </summary>
    private Grid PlayerPicture()
    {
        var picture = new Grid { Width = 1056, Height = 594, Background = Ui.B(Root, "BG.B2") };
        picture.RowDefinitions.Add(new RowDefinition { Height = new GridLength(22) });
        picture.RowDefinitions.Add(new RowDefinition());
        picture.RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) });

        var title = new Grid { Background = Ui.B(Root, "BG.A4") };
        title.Children.Add(new VIcon
        {
            Glyph = "vlc", Size = 13, Margin = new Thickness(7, 0, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left, Foreground = Ui.B(Root, "Accent.Logo"),
        });
        picture.Children.Add(title);

        VIcon Icon(string glyph) => new() { Glyph = glyph, Size = 13, Foreground = Ui.B(Root, "FG.A2") };
        TextBlock Time(string text)
        {
            var t = Ui.Text(Root, text, "FG.A2", 8.25);
            t.Margin = new Thickness(3, 0, 3, 0);
            return t;
        }

        var play = new Border
        {
            Width = 29, Height = 15, CornerRadius = new CornerRadius(3.3), Background = Ui.B(Root, "Accent.Main"),
            Child = new VIcon { Glyph = "play", Size = 13, Foreground = Ui.B(Root, "FG.B1") },
        };
        var seek = new Grid { Height = 15, CornerRadius = new CornerRadius(3.3), Background = Ui.B(Root, "BG.B2") };
        seek.Children.Add(new Border
        {
            Width = 53, Height = 13, Margin = new Thickness(1), CornerRadius = new CornerRadius(2.2),
            HorizontalAlignment = HorizontalAlignment.Left, Background = Ui.B(Root, "BG.AccentBright"),
        });
        seek.Children.Add(new Border
        {
            Width = 4, Height = 13, Margin = new Thickness(50, 1, 0, 1), CornerRadius = new CornerRadius(2.2),
            HorizontalAlignment = HorizontalAlignment.Left, Background = Ui.B(Root, "Accent.Main"),
        });

        var controls = new Grid
        {
            Background = Ui.B(Root, "BG.A4"), BorderBrush = Ui.B(Root, "Divider.Dim"),
            BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(11, 0, 11, 0), ColumnSpacing = 11,
        };
        Grid.SetRow(controls, 2);
        FrameworkElement[] items =
        [
            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4.4, VerticalAlignment = VerticalAlignment.Center,
                             Children = { Icon("previous"), play, Icon("next") } },
            Time("00:02:10"), seek, Time("00:25:40"),
            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6.6, VerticalAlignment = VerticalAlignment.Center,
                             Children = { Icon("volume.high"), Icon("audio"), Icon("subtitles"), Icon("playback-settings"), Icon("lists") } },
        ];
        for (var i = 0; i < items.Length; i++)
        {
            controls.ColumnDefinitions.Add(new ColumnDefinition { Width = i == 2 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            Grid.SetColumn(items[i], i);
            controls.Children.Add(items[i]);
        }
        picture.Children.Add(controls);
        AutomationProperties.SetAccessibilityView(picture, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        return picture;
    }

    // ───────────────────────────── 3. Keyboard shortcuts (1902:6770) ─────────────────────────────

    /// <summary>
    /// The design's list, less "Record" (VLC الحلم cannot record yet), in the VLC key style. Each row names
    /// its commands and which of their keys to show (Previous / Next Item shows "<" and ">", the second keys).
    /// </summary>
    private static readonly (string Action, (string Command, int Key)[] Keys)[][] VlcOnboardingShortcuts =
    [
        [
            ("Play / Pause", [("play-pause", 0)]),
            ("Seek Backward / Forward", [("skip.back.short", 0), ("skip.forward.short", 0)]),
            ("Previous / Next Item", [("previous", 1), ("next", 1)]),
            ("Previous / Next Frame", [("frame.previous", 0), ("frame.next", 0)]),
            ("Cycle Subtitle Track", [("subtitle-track", 0)]),
            ("Cycle Audio Track", [("audio-track", 0)]),
        ],
        [
            ("Toggle Fullscreen", [("fullscreen", 0)]),
            ("Increase / Decrease Volume", [("volume.up", 0), ("volume.down", 0)]),
            ("Show / Hide Queue", [("queue", 0)]),
            ("Show / Hide File Browser", [("sidebar", 0)]),
            ("Take a Snapshot", [("snapshot", 0)]),
        ],
    ];

    /// <summary>The same rows in the YouTube key style (plan 1, Y4), the default.</summary>
    private static readonly (string Action, (string Command, int Key)[] Keys)[][] YouTubeOnboardingShortcuts =
    [
        [
            ("Play / Pause", [("play-pause", 0), ("play-pause", 1)]),
            ("Back / Forward 5 Seconds", [("backward5", 0), ("forward5", 0)]),
            ("Back / Forward 10 Seconds", [("backward10", 0), ("forward10", 0)]),
            ("Previous / Next Item", [("previous", 0), ("next", 0)]),
            ("Slower / Faster", [("speed.down", 0), ("speed.up", 0)]),
            ("Subtitles On / Off", [("subtitles", 0)]),
        ],
        [
            ("Toggle Fullscreen", [("fullscreen", 0)]),
            ("Increase / Decrease Volume", [("volume.up", 0), ("volume.down", 0)]),
            ("Show / Hide Queue", [("queue", 0)]),
            ("Show / Hide File Browser", [("sidebar", 0)]),
            ("Take a Snapshot", [("snapshot", 0)]),
        ],
    ];

    private (string Action, (string Command, int Key)[] Keys)[][] OnboardingShortcuts =>
        YouTubeKeys ? YouTubeOnboardingShortcuts : VlcOnboardingShortcuts;

    private void ShortcutsStep(Canvas canvas)
    {
        Place(canvas, Centred(Ui.Text(Root, "Learn the basic keyboard shortcuts.", "FG.A1", 24), OnboardingWidth), 0, 60);
        var table = OnboardingShortcuts;
        for (var column = 0; column < table.Length; column++)
        {
            var x = 62 + 543 * column;
            var rows = table[column];
            for (var row = 0; row < rows.Length; row++)
            {
                var (action, refs) = rows[row];
                var keys = refs.Select(r => Command(r.Command).Keys[r.Key].Caps()).ToArray();
                var y = 154 + 82 * row;
                var label = Light(action, "FG.A1", 16);
                label.Width = 220;
                Place(canvas, label, x, y + 11);

                // Alternatives are split by "/" (10px apart); keys pressed together sit 4px apart.
                // Keys read left to right in Arabic too ("← / →", "SHIFT + S").
                var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, FlowDirection = FlowDirection.LeftToRight };
                for (var k = 0; k < keys.Length; k++)
                {
                    if (k > 0) line.Children.Add(Light("/", "FG.A1", 16));
                    var chord = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
                    foreach (var key in keys[k]) chord.Children.Add(KeyCap(key));
                    line.Children.Add(chord);
                }
                AutomationProperties.SetName(line, $"{action}: {string.Join(" or ", keys.Select(c => string.Join(" + ", c)))}");
                Place(canvas, line, x + 240, y);
            }
        }

        Place(canvas, Ui.Text(Root, "Find the full list in the menu.", "FG.A3", 16), 62, 675);

        var back = FlowButton("Back", "BG.A3", "FG.A2");
        back.Click += (_, _) => ShowOnboardingStep(1);
        Place(canvas, back, 820, 671);
        var finish = FlowButton("Finish", "Accent.Main", "FG.B1");
        finish.Click += (_, _) =>
        {
            _settings.Set("onboarding/done", true);
            OnboardingOverlay.Visibility = Visibility.Collapsed;
            OnboardingOverlay.Children.Clear();
            ShowSection(Section.Videos);
        };
        Place(canvas, finish, 928, 671);
    }

    /// <summary>A 42px key (radius 12, #1B1B1B, 1px #373737) on a 4px darker lip, 23px either side of a word.</summary>
    private Grid KeyCap(string key)
    {
        var cap = new Grid { Height = 46 };
        cap.Children.Add(new Border
        {
            Height = 42, VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(12),
            Background = Ui.B(Root, "BG.A5"),
        });
        var label = Light(key, "Text.Strong", 16);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        var side = key.Length > 1 ? 22 : 15;
        cap.Children.Add(new Border
        {
            Height = 42, VerticalAlignment = VerticalAlignment.Top, CornerRadius = new CornerRadius(12),
            Background = Ui.B(Root, "BG.A3"), BorderBrush = Ui.B(Root, "Divider.Bright"), BorderThickness = new Thickness(1),
            Padding = new Thickness(side, 0, side, 0), Child = label,
        });
        return cap;
    }

    // ───────────────────────────── Pieces ─────────────────────────────

    private static void Place(Canvas canvas, FrameworkElement element, double x, double y)
    {
        Canvas.SetLeft(element, x);
        Canvas.SetTop(element, y);
        canvas.Children.Add(element);
    }

    private TextBlock Light(string text, string fg, double size)
    {
        var block = Ui.Text(Root, text, fg, size);
        block.FontWeight = FontWeights.Light;
        return block;
    }

    private static TextBlock Centred(TextBlock text, double width)
    {
        text.Width = width;
        text.TextAlignment = TextAlignment.Center;
        return text;
    }

    private static SolidColorBrush Solid(byte grey) => new(Windows.UI.Color.FromArgb(255, grey, grey, grey));

    /// <summary>The 100x32 Next / Back / Finish buttons (radius 6, 16px semibold).</summary>
    private Button FlowButton(string text, string background, string foreground, double width = 100, double height = 32,
                              bool semibold = true)
    {
        var label = Ui.Text(Root, text, foreground, 16, semibold);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        var button = new Button
        {
            Style = Ui.S("PlainButton"), Width = width, Height = height, CornerRadius = new CornerRadius(6),
            Background = Ui.B(Root, background), Content = label,
        };
        AutomationProperties.SetName(button, text);
        return button;
    }
}
