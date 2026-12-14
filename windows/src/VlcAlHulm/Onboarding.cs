using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using VlcAlHulm.Controls;
using VlcAlHulm.Files;
using VlcAlHulm.Settings;
using Windows.Foundation;

namespace VlcAlHulm;

/// <summary>
/// First run (Figma "Onboarding" 1899:3055, 1902:3670 … 6465, 1902:6770): the language (plan 1 note 15,
/// before anything else, the window turning right to left at once), welcome and media folder, theme and
/// accent colour over a small picture of the player, then how to control playback: YouTube or VLC keys.
/// Each step is a 1090x759 canvas laid out at the design's coordinates, centred in the window.
/// Theme and accent apply as they are picked; Finish stores "onboarding/done".
/// Plan 5, C3: its own class, given only what it uses.
/// </summary>
/// <param name="root">Gives the theme's brushes and the UI thread.</param>
/// <param name="overlay">The full-window layer the steps are shown in.</param>
/// <param name="picking">Picks the media folder (the app's browser or Windows' dialog).</param>
/// <param name="showMessage">The app's message dialog (title, message).</param>
/// <param name="translateSoon">Translates the window once the step is on screen.</param>
/// <param name="finished">Called after Finish, once the overlay is gone.</param>
internal sealed class Onboarding(FrameworkElement root, Panel overlay, SettingsStore settings, Func<FilePicking> picking,
    Func<string, string, Task> showMessage, Action translateSoon, Action finished)
{
    /// <summary>"YouTube" (the default) or "VLC" keys, as Settings › Controls has them.</summary>
    private bool YouTubeKeys => settings.String("controls/shortcut-style") != "VLC";

    private const double OnboardingWidth = 1090, OnboardingHeight = 759;

    private static readonly string[] AccentNames = ["Orange", "Red", "Yellow", "Green", "Teal", "Blue", "Purple", "Pink", "Grey"];

    private int _onboardingStep;
    private string _onboardingFolder = "";

    /// <summary>Opens the first step over the window.</summary>
    public void Show()
    {
        _onboardingFolder = Library.Library.Root(Library.MediaKind.Video);
        // The language starts as Windows' own: Arabic Windows starts in Arabic.
        if (System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar"
            && settings.String("global/interface-language") != Loc.ArabicName)
        {
            settings.Set("global/interface-language", Loc.ArabicName);
        }
        overlay.Visibility = Visibility.Visible;
        ShowOnboardingStep(0);
    }

    private void ShowOnboardingStep(int step)
    {
        _onboardingStep = step;
        var canvas = new Canvas { Width = OnboardingWidth, Height = OnboardingHeight };
        switch (step)
        {
            case 0: LanguageStep(canvas); break;
            case 1: WelcomeStep(canvas); break;
            case 2: ThemeStep(canvas); break;
            default: ControlStyleStep(canvas); break;
        }
        overlay.Children.Clear();
        overlay.Children.Add(new Viewbox { Child = canvas, StretchDirection = StretchDirection.DownOnly });
        translateSoon(); // the new step's words, in the language chosen
    }

    /// <summary>Rebuilt after the click that changed the theme or accent has finished (it lives in the old canvas).</summary>
    private void RefreshOnboarding() =>
        root.DispatcherQueue.EnqueueGuarded(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (overlay.Visibility == Visibility.Visible) ShowOnboardingStep(_onboardingStep);
        });

    // ───────────────────────────── 0. Language (plan 1 note 15) ─────────────────────────────

    private void LanguageStep(Canvas canvas)
    {
        Place(canvas, new VIcon { Glyph = "vlc", Size = 96, Foreground = Ui.B(root, "Accent.Logo") }, 497, 120);
        // Asked in both languages: whoever opens the app can read it.
        Place(canvas, Centred(Light("اختر لغة التطبيق", "Text.Strong", 30), OnboardingWidth), 0, 262);
        Place(canvas, Centred(Light("Choose the app's language", "FG.A2", 20), OnboardingWidth), 0, 312);

        var current = settings.String("global/interface-language") == Loc.ArabicName ? Loc.ArabicName : "English";
        string[] languages = [Loc.ArabicName, "English"];
        for (var i = 0; i < languages.Length; i++)
        {
            Place(canvas, LanguageTile(languages[i], languages[i] == current), 301 + 252 * i, 400);
        }

        var next = FlowButton("Next", "Accent.Main", "FG.B1");
        next.Click += (_, _) => ShowOnboardingStep(1);
        Place(canvas, next, 928, 671);
    }

    /// <summary>A 236x120 tile with the language's own name; the chosen one has the accent ring.</summary>
    private Button LanguageTile(string language, bool selected)
    {
        var name = Ui.Text(root, language, selected ? "Text.Strong" : "FG.A2", 26, semibold: selected);
        name.HorizontalAlignment = HorizontalAlignment.Center;
        var button = new Button
        {
            Style = Ui.S("PlainButton"), Width = 236, Height = 120, CornerRadius = new CornerRadius(16), Padding = new Thickness(0),
            Background = null, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch,
            Content = new Border
            {
                CornerRadius = new CornerRadius(16), Background = Ui.B(root, "BG.A3"),
                BorderBrush = selected ? Ui.B(root, "Accent.Main") : Ui.B(root, "Divider.Bright"), BorderThickness = new Thickness(selected ? 3 : 1),
                Child = name,
            },
        };
        AutomationProperties.SetName(button, language);
        AutomationProperties.SetItemStatus(button, selected ? "Selected" : "");
        button.Click += (_, _) => { settings.Set("global/interface-language", language); RefreshOnboarding(); };
        return button;
    }

    // ───────────────────────────── 1. Welcome (1899:3055) ─────────────────────────────

    private void WelcomeStep(Canvas canvas)
    {
        Place(canvas, new VIcon { Glyph = "vlc", Size = 141, Foreground = Ui.B(root, "Accent.Logo") }, 475, 116);
        Place(canvas, Centred(Light("Welcome to VLC!", "Text.Strong", 32), OnboardingWidth), 0, 286);

        var about = Light("VLC is a free and open source cross-platform multimedia player and framework that plays most " +
                          "multimedia files as well as DVDs, Audio CDs, VCDs, and various streaming protocols.", "FG.A1", 16);
        about.TextWrapping = TextWrapping.Wrap;
        about.TextTrimming = TextTrimming.None;
        about.LineHeight = 28;
        Place(canvas, Centred(about, 595), 248, 362);

        Place(canvas, Ui.Text(root, "Choose a Media Folder to get started with", "FG.A2"), 248, 500);
        var field = Ui.Field(root, _onboardingFolder);
        field.FontSize = 16;
        field.Width = 471;
        field.Padding = new Thickness(14, 6, 14, 0);
        field.TextChanged += (_, _) => _onboardingFolder = field.Text.Trim();
        AutomationProperties.SetName(field, "Media folder");
        Place(canvas, field, 248, 533);

        var browse = FlowButton("Browse", "BG.A3", "FG.A2", 114, 36, semibold: false);
        browse.Click += async (_, _) =>
        {
            if (await picking().FolderAsync("Choose a media folder", PickStart.Videos, field.Text.Trim()) is { } folder) field.Text = folder;
        };
        Place(canvas, browse, 729, 533);

        var next = FlowButton("Next", "Accent.Main", "FG.B1");
        next.Click += async (_, _) =>
        {
            if (!Directory.Exists(_onboardingFolder))
            {
                await showMessage("Media folder", $"There is no folder at \"{_onboardingFolder}\".");
                return;
            }
            settings.Set("library/video-folder", _onboardingFolder);
            ShowOnboardingStep(2);
        };
        Place(canvas, next, 928, 671);
        var back = FlowButton("Back", "BG.A3", "FG.A2");
        back.Click += (_, _) => ShowOnboardingStep(0);
        Place(canvas, back, 820, 671);
    }

    // ───────────────────────────── 2. Theme and colour (1902:3670 …) ─────────────────────────────

    private void ThemeStep(Canvas canvas)
    {
        Place(canvas, PlayerPicture(), 17, 19);
        Place(canvas, Centred(Light("Select your preferred theme and color.", "FG.A1", 24), OnboardingWidth), 0, 173);

        var theme = settings.String("global/theme");
        string[] themes = ["Light", "Dark", "System"];
        for (var i = 0; i < themes.Length; i++)
        {
            Place(canvas, ThemeSwatch(themes[i], theme == themes[i]), 331 + 156 * i, 286);
        }

        var accent = settings.String("global/accent-color");
        var colours = settings.Row("global/accent-color")?.Options ?? [];
        for (var i = 0; i < colours.Count; i++)
        {
            if (!MainWindow.TryParseColor(colours[i], out var colour)) continue;
            var hex = colours[i];
            Place(canvas, AccentDot(hex, colour, i < AccentNames.Length ? AccentNames[i] : hex,
                                    string.Equals(hex, accent, StringComparison.OrdinalIgnoreCase)), 41 + 80 * i, 655);
        }

        var back = FlowButton("Back", "BG.A3", "FG.A2");
        back.Click += (_, _) => ShowOnboardingStep(1);
        Place(canvas, back, 820, 671);
        var next = FlowButton("Next", "Accent.Main", "FG.B1");
        next.Click += (_, _) => ShowOnboardingStep(3);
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
            BorderBrush = selected ? Ui.B(root, "Accent.Main") : null,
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
        button.Click += (_, _) => { settings.Set("global/theme", name); RefreshOnboarding(); };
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
        button.Click += (_, _) => { settings.Set("global/accent-color", hex); RefreshOnboarding(); };
        return button;
    }

    /// <summary>
    /// The player at 55% (Figma "Player" 1902:4021): a 22px title bar with the cone, black picture,
    /// and a 29px control bar whose play button and played part take the accent.
    /// </summary>
    private Grid PlayerPicture()
    {
        var picture = new Grid { Width = 1056, Height = 594, Background = Ui.B(root, "BG.B2") };
        picture.RowDefinitions.Add(new RowDefinition { Height = new GridLength(22) });
        picture.RowDefinitions.Add(new RowDefinition());
        picture.RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) });

        var title = new Grid { Background = Ui.B(root, "BG.A4") };
        title.Children.Add(new VIcon
        {
            Glyph = "vlc", Size = 13, Margin = new Thickness(7, 0, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left, Foreground = Ui.B(root, "Accent.Logo"),
        });
        picture.Children.Add(title);

        VIcon Icon(string glyph) => new() { Glyph = glyph, Size = 13, Foreground = Ui.B(root, "FG.A2") };
        TextBlock Time(string text)
        {
            var t = Ui.Text(root, text, "FG.A2", 8.25);
            t.Margin = new Thickness(3, 0, 3, 0);
            return t;
        }

        var play = new Border
        {
            Width = 29, Height = 15, CornerRadius = new CornerRadius(3.3), Background = Ui.B(root, "Accent.Main"),
            Child = new VIcon { Glyph = "play", Size = 13, Foreground = Ui.B(root, "FG.B1") },
        };
        var seek = new Grid { Height = 15, CornerRadius = new CornerRadius(3.3), Background = Ui.B(root, "BG.B2") };
        seek.Children.Add(new Border
        {
            Width = 53, Height = 13, Margin = new Thickness(1), CornerRadius = new CornerRadius(2.2),
            HorizontalAlignment = HorizontalAlignment.Left, Background = Ui.B(root, "BG.AccentBright"),
        });
        seek.Children.Add(new Border
        {
            Width = 4, Height = 13, Margin = new Thickness(50, 1, 0, 1), CornerRadius = new CornerRadius(2.2),
            HorizontalAlignment = HorizontalAlignment.Left, Background = Ui.B(root, "Accent.Main"),
        });

        var controls = new Grid
        {
            Background = Ui.B(root, "BG.A4"), BorderBrush = Ui.B(root, "Divider.Dim"),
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

    // ───────────────────────────── 3. How to control playback (plan 1 note 15, Q6) ─────────────────────────────

    /// <summary>
    /// What each style changes, as its default keys (BuildCommands gives a command only the keys of the style
    /// in force, so the other style's keys can't be read there): key caps split by "/", or a sentence after "=".
    /// </summary>
    private static readonly (string Action, string YouTube, string Vlc)[] StyleDifferences =
    [
        ("Play / Pause", "SPACE/K", "SPACE"),
        ("Back / Forward 10 Seconds", "J/L", "←/→"),
        ("Back / Forward 5 Seconds", "←/→", "=—"),
        ("The controls hide", "=While playing", "=In full screen only"),
    ];

    private void ControlStyleStep(Canvas canvas)
    {
        Place(canvas, Centred(Ui.Text(root, "How do you like to control playback?", "FG.A1", 24), OnboardingWidth), 0, 56);
        Place(canvas, Centred(Ui.Text(root, "Pick the keys you know. Every key can be changed later in Settings.", "FG.A3", 16), OnboardingWidth), 0, 100);
        Place(canvas, StyleCard("YouTube", YouTubeKeys), 62, 190);
        Place(canvas, StyleCard("VLC", !YouTubeKeys), 573, 190);

        Place(canvas, Ui.Text(root, "Find the full list in the menu.", "FG.A3", 16), 62, 675);
        var back = FlowButton("Back", "BG.A3", "FG.A2");
        back.Click += (_, _) => ShowOnboardingStep(2);
        Place(canvas, back, 820, 671);
        var finish = FlowButton("Finish", "Accent.Main", "FG.B1");
        finish.Click += (_, _) =>
        {
            settings.Set("onboarding/done", true);
            overlay.Visibility = Visibility.Collapsed;
            overlay.Children.Clear();
            finished();
        };
        Place(canvas, finish, 928, 671);
    }

    /// <summary>
    /// A 455px card for one style with its differences; picking it sets the key style (Y4) and when the
    /// controls hide (Y2): always with YouTube, in full screen only with VLC.
    /// </summary>
    private Button StyleCard(string style, bool selected)
    {
        var youTube = style == "YouTube";
        var rows = new StackPanel { Spacing = 14 };
        var title = Ui.Text(root, style, "Text.Strong", 24, semibold: true);
        rows.Children.Add(title);
        foreach (var (action, ytKeys, vlcKeys) in StyleDifferences)
        {
            var keys = youTube ? ytKeys : vlcKeys;
            var row = new Grid { ColumnSpacing = 12, MinHeight = 46 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            var label = Light(action, "FG.A1", 15);
            label.TextWrapping = TextWrapping.Wrap;
            label.TextTrimming = TextTrimming.None;
            row.Children.Add(label);
            FrameworkElement value;
            if (keys.StartsWith('='))
            {
                value = Light(keys[1..], "FG.A2", 15);
            }
            else
            {
                var caps = keys.Split('/');
                var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, FlowDirection = FlowDirection.LeftToRight, VerticalAlignment = VerticalAlignment.Center };
                for (var k = 0; k < caps.Length; k++)
                {
                    if (k > 0) line.Children.Add(Light("/", "FG.A1", 15));
                    line.Children.Add(KeyCap(caps[k]));
                }
                AutomationProperties.SetName(line, $"{action}: {string.Join(" or ", caps)}");
                value = line;
            }
            Grid.SetColumn(value, 1);
            row.Children.Add(value);
            rows.Children.Add(row);
        }
        // The ring is drawn by an inner border: the plain button style draws none of its own.
        var button = new Button
        {
            Style = Ui.S("PlainButton"), Width = 455, Height = 360, CornerRadius = new CornerRadius(16), Padding = new Thickness(0),
            Background = null, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch,
            Content = new Border
            {
                CornerRadius = new CornerRadius(16), Padding = new Thickness(28, 26, 28, 26), Background = Ui.B(root, "BG.A3"),
                BorderBrush = selected ? Ui.B(root, "Accent.Main") : Ui.B(root, "Divider.Bright"), BorderThickness = new Thickness(selected ? 3 : 1),
                Child = rows,
            },
        };
        AutomationProperties.SetName(button, $"{style} keys");
        AutomationProperties.SetItemStatus(button, selected ? "Selected" : "");
        button.Click += (_, _) =>
        {
            settings.Set("controls/shortcut-style", style);
            settings.Set("interface/auto-hide-the-controls", youTube ? "Always" : "In fullscreen only");
            RefreshOnboarding();
        };
        return button;
    }

    /// <summary>A 42px key (radius 12, #1B1B1B, 1px #373737) on a 4px darker lip, 23px either side of a word.</summary>
    private Grid KeyCap(string key)
    {
        var cap = new Grid { Height = 46 };
        cap.Children.Add(new Border
        {
            Height = 42, VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(12),
            Background = Ui.B(root, "BG.A5"),
        });
        var label = Light(key, "Text.Strong", 16);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        var side = key.Length > 1 ? 22 : 15;
        cap.Children.Add(new Border
        {
            Height = 42, VerticalAlignment = VerticalAlignment.Top, CornerRadius = new CornerRadius(12),
            Background = Ui.B(root, "BG.A3"), BorderBrush = Ui.B(root, "Divider.Bright"), BorderThickness = new Thickness(1),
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
        var block = Ui.Text(root, text, fg, size);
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
        var label = Ui.Text(root, text, foreground, 16, semibold);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        var button = new Button
        {
            Style = Ui.S("PlainButton"), Width = width, Height = height, CornerRadius = new CornerRadius(6),
            Background = Ui.B(root, background), Content = label,
        };
        AutomationProperties.SetName(button, text);
        return button;
    }
}
