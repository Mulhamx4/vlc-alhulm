using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using VlcAlHulm.Controls;
using VlcAlHulm.Engine;
using VlcAlHulm.Player;
using VlcAlHulm.Settings;
using Windows.Storage.Pickers;

namespace VlcAlHulm;

/// <summary>
/// The panels that pop up over the player from the control bar (Figma "Controls" variants):
/// tracks (video / audio / subtitles), playback settings, and the queue with bookmarks and chapters.
/// </summary>
public sealed partial class MainWindow
{
    private enum PanelKind { None, Tracks, Settings, Queue }

    private PanelKind _panelKind;
    private PlayerPanel? _panel;
    private bool _essentialOpen, _equalizerOpen;
    private string _stereo = "Stereo";
    private string _sleep = "Off";
    private bool _sleepAtEnd, _shuffle;
    private int _queueSelection = -1;
    private readonly List<string> _externalSubtitles = [];
    private readonly Dictionary<string, List<long>> _bookmarks = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _sleepTimer = new();

    private static readonly string[] SleepOptions = ["Off", "15 minutes", "30 minutes", "45 minutes", "1 hour", "2 hours", "End of current item"];
    private static readonly string[] StereoOptions = ["Stereo", "Mono", "Reverse stereo", "Left", "Right", "Dolby Surround"];
    private static readonly string[] SpeedTicks = ["0.25", "0.5", "0.75", "1", "1.25", "1.5", "1.75", "2"];
    private static readonly string[] PictureIds = ["video/hue", "video/brightness", "video/contrast", "video/saturation", "video/gamma"];

    private void Audio_Click(object sender, RoutedEventArgs e) => TogglePanel(PanelKind.Tracks, "audio");
    private void Subtitles_Click(object sender, RoutedEventArgs e) => TogglePanel(PanelKind.Tracks, "subtitles");
    private void PlayerSettings_Click(object sender, RoutedEventArgs e) => TogglePanel(PanelKind.Settings, "playback");
    private void Queue_Click(object sender, RoutedEventArgs e) => TogglePanel(PanelKind.Queue, "queue");

    private void TogglePanel(PanelKind kind, string tab)
    {
        if (_panelKind == kind && (_panel?.Selected == tab || kind != PanelKind.Tracks)) HidePanel();
        else ShowPanel(kind, tab);
    }

    private void ShowPanel(PanelKind kind, string tab)
    {
        _panelKind = kind;
        _panel = kind switch
        {
            PanelKind.Tracks => new PlayerPanel(
            [
                new("video", "Video", "video", () => TrackPage("video")),
                new("audio", "Audio", "audio", () => TrackPage("audio")),
                new("subtitles", "Subtitles", "subtitles", () => TrackPage("subtitles")),
            ], tab, TracksFooter(), contentPadding: 28) { Height = 524 },
            PanelKind.Settings => new PlayerPanel(
            [
                new("playback", "Playback", "playback", PlaybackPage),
                new("video", "Video", "video", VideoPage),
                new("audio", "Audio", "audio", AudioPage),
                new("subtitles", "Subtitles", "subtitles", SubtitlePage),
            ], tab, SettingsFooter()) { Height = 946 },
            _ => new PlayerPanel(
            [
                new("queue", "Queue", "queue", QueuePage),
                new("bookmarks", "Bookmarks", "bookmark", BookmarksPage),
                new("chapters", "Chapters", "chapters", ChaptersPage),
            ], tab, contentPadding: 28) { Height = 946 },
        };
        _panel.TabChanged += (_, _) => UpdatePanelButtons();
        PanelHost.Child = _panel;
        PanelHost.Visibility = Visibility.Visible;
        PlacePanel();
        UpdatePanelButtons();
    }

    private void HidePanel()
    {
        if (_panelKind == PanelKind.None) return;
        _panelKind = PanelKind.None;
        _panel = null;
        PanelHost.Child = null;
        PanelHost.Visibility = Visibility.Collapsed;
        UpdatePanelButtons();
    }

    /// <summary>20px above the control bar and from the right edge; shorter when the window is.</summary>
    private void PlacePanel()
    {
        if (_panel is null) return;
        var bar = _fullscreen ? 54 : 0; // in full screen the bar floats over the same row
        // The control bar stays left-to-right in Arabic, so the panel stays above its buttons on the right:
        // in a right-to-left window that is the logical left.
        var rtl = Root.FlowDirection == FlowDirection.RightToLeft;
        PanelHost.HorizontalAlignment = rtl ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        // There the icon rail is on the right too, under the panel's row: keep clear of it.
        var rail = rtl && SidebarRail.Visibility == Visibility.Visible ? SidebarRail.Width : 0;
        PanelHost.Margin = rtl ? new Thickness(20 + rail, 0, 0, 20 + bar) : new Thickness(0, 0, 20, 20 + bar);
        _panel.MaxHeight = Math.Max(200, ContentArea.ActualHeight - 40 - bar);
    }

    private void ContentArea_SizeChanged(object sender, SizeChangedEventArgs e) => PlacePanel();

    /// <summary>The bar button of the open panel is drawn in the accent colour.</summary>
    private void UpdatePanelButtons()
    {
        var tab = _panel?.Selected;
        Mark(AudioIcon, "audio", _panelKind == PanelKind.Tracks && tab == "audio");
        Mark(SubtitlesIcon, "subtitles", _panelKind == PanelKind.Tracks && tab == "subtitles");
        Mark(SettingsIcon, "playback-settings", _panelKind == PanelKind.Settings);
        Mark(QueueIcon, "lists", _panelKind == PanelKind.Queue);

        void Mark(VIcon icon, string glyph, bool on)
        {
            icon.Glyph = on ? glyph + ".active" : glyph;
            if (on) icon.Foreground = Theme.Brush(Root, "Accent.Main.Brush"); else icon.ClearValue(Control.ForegroundProperty);
        }
    }

    private void Engine_TracksChanged(object? sender, EventArgs e)
    {
        if (_panelKind == PanelKind.Tracks || (_panelKind == PanelKind.Queue && _panel?.Selected == "chapters")) _panel?.Refresh();
    }

    // ───────────────────────────── Tracks ─────────────────────────────

    private FrameworkElement TrackPage(string kind)
    {
        var page = new StackPanel();
        var (tracks, current) = kind switch
        {
            "video" => (_engine.VideoTracks, _engine.VideoTrack),
            "audio" => (_engine.AudioTracks, _engine.AudioTrack),
            _ => (_engine.SubtitleTracks, _engine.SubtitleTrack),
        };
        page.Children.Add(Kit.ListTitle(Root, "Embedded Tracks"));
        if (tracks.Count == 0) page.Children.Add(Kit.Choice(Root, "None", true, () => { }));
        foreach (var track in tracks)
        {
            var name = track.Id < 0 ? "None" : track.Name;
            page.Children.Add(Kit.Choice(Root, name, track.Id == current, () =>
            {
                if (kind == "video") _engine.SetVideoTrack(track.Id);
                else if (kind == "audio") _engine.SetAudioTrack(track.Id);
                else _engine.SetSubtitleTrack(track.Id);
                _panel?.Refresh();
            }));
        }

        if (kind == "audio")
        {
            page.Children.Add(Kit.Rule(Root));
            page.Children.Add(Kit.ListTitle(Root, "Output Device", Kit.Tool(Root, "refresh", "Refresh devices", () => _panel?.Refresh())));
            var devices = _engine.AudioDevices;
            var chosen = _engine.AudioDevice;
            if (devices.Count == 0) page.Children.Add(Kit.Choice(Root, "System default", true, () => { }));
            foreach (var device in devices)
            {
                var on = string.IsNullOrEmpty(chosen) ? device.Id == 0 : device.Key == chosen;
                page.Children.Add(Kit.Choice(Root, device.Name, on, () =>
                {
                    _engine.SetAudioDevice(device.Key);
                    _panel?.Refresh();
                }));
            }
        }
        else if (kind == "subtitles")
        {
            page.Children.Add(Kit.Rule(Root));
            page.Children.Add(Kit.ListTitle(Root, "External Tracks", Kit.Tool(Root, "add", "Add subtitle file", () => _ = AddSubtitleAsync())));
            if (_externalSubtitles.Count == 0) page.Children.Add(Kit.Note(Root, "Add a subtitle file (.srt, .ass, .vtt …) for this video."));
            foreach (var file in _externalSubtitles) page.Children.Add(Kit.Choice(Root, Path.GetFileName(file), false, () => _engine.AddSubtitleFile(file)));
        }
        return page;
    }

    private async Task AddSubtitleAsync()
    {
        var picker = new FileOpenPicker();
        foreach (var type in new[] { ".srt", ".ass", ".ssa", ".vtt", ".sub", ".idx", ".smi", ".txt" }) picker.FileTypeFilter.Add(type);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        if (await picker.PickSingleFileAsync() is not { } file) return;
        if (!_engine.AddSubtitleFile(file.Path)) return;
        if (!_externalSubtitles.Contains(file.Path, StringComparer.OrdinalIgnoreCase)) _externalSubtitles.Add(file.Path);
        _panel?.Refresh();
    }

    private Border TracksFooter() => new()
    {
        Padding = new Thickness(20, 0, 20, 20),
        Child = Kit.WideButton(Root, "Show Preferences", () => ShowPanel(PanelKind.Settings, _panel?.Selected ?? "playback")),
    };

    // ───────────────────────────── Playback settings ─────────────────────────────

    private Border SettingsFooter()
    {
        var preset = Kit.Dropdown(Root, "Preset", ["Default Preset"], "Default Preset", _ => { }, width: 360);
        preset.Height = 42;
        var advanced = new Button
        {
            Style = Ui.S("PlainButton"),
            HorizontalAlignment = HorizontalAlignment.Center,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 8,
                Children = { new VIcon { Glyph = "settings", Size = 18, Foreground = Ui.B(Root, "FG.A3") }, Ui.Text(Root, "Open Advanced Settings", "FG.A3") },
            },
        };
        AutomationProperties.SetName(advanced, "Open Advanced Settings");
        advanced.Click += (_, _) =>
        {
            var category = _panel?.Selected ?? "playback";
            HidePanel();
            ShowSettings(category);
        };
        return new Border
        {
            Background = Ui.B(Root, "BG.A5"),
            Padding = new Thickness(20, 20, 20, 12),
            Child = new StackPanel { Spacing = 14, Children = { preset, advanced } },
        };
    }

    private static SettingToggle Unavailable(string name)
    {
        var toggle = new SettingToggle(false, name) { IsEnabled = false, Opacity = 0.5 };
        ToolTipService.SetToolTip(toggle, "Not available with this version of VLC");
        return toggle;
    }

    private FrameworkElement PlaybackPage()
    {
        var page = new StackPanel { Padding = new Thickness(0, 12, 0, 0) };
        page.Children.Add(Kit.Row(Root, "Show Subtitle Timeline on Seekbar", Unavailable("Show Subtitle Timeline on Seekbar")));
        page.Children.Add(Kit.Row(Root, "Show Statistics", Unavailable("Show Statistics")));
        page.Children.Add(Kit.Row(Root, "Reverse", Unavailable("Reverse")));
        page.Children.Add(Kit.Row(Root, "Sleep Timer", Kit.Dropdown(Root, "Sleep Timer", SleepOptions, _sleep, SetSleepTimer), 68));
        page.Children.Add(Kit.Row(Root, "Audio Visualizer", StoreDropdown("audio/visualizer", "Audio Visualizer"), 68));

        var rate = _engine.Rate;
        page.Children.Add(Kit.Row(Root, "Speed", Kit.Value(Root, $"{rate.ToString("0.##", CultureInfo.InvariantCulture)}x", "Speed", text =>
        {
            if (double.TryParse(text.TrimEnd('x', 'X', ' '), NumberStyles.Float, CultureInfo.InvariantCulture, out var r)) _engine.Rate = r;
            _panel?.Refresh();
        }), 60));
        var speed = new SettingSlider((rate - 0.25) / 1.75, SpeedTicks, "Speed slider", 352);
        speed.Committed += (_, v) =>
        {
            _engine.Rate = Math.Round((0.25 + 1.75 * v) * 20) / 20;
            _panel?.Refresh();
        };
        page.Children.Add(speed);
        return page;
    }

    private void SetSleepTimer(string choice)
    {
        _sleep = choice;
        _sleepTimer.Stop();
        _sleepAtEnd = choice == "End of current item";
        var minutes = choice switch { "15 minutes" => 15, "30 minutes" => 30, "45 minutes" => 45, "1 hour" => 60, "2 hours" => 120, _ => 0 };
        if (minutes == 0) return;
        _sleepTimer.Interval = TimeSpan.FromMinutes(minutes);
        _sleepTimer.Start();
    }

    private void SleepTimer_Tick(object? sender, object e)
    {
        _sleepTimer.Stop();
        _sleep = "Off";
        if (_engine.State == PlaybackState.Playing) _engine.PlayPause();
    }

    private FrameworkElement VideoPage()
    {
        var page = new StackPanel();
        page.Children.Add(Kit.Heading(Root, "Defaults"));
        page.Children.Add(new Border { Height = 40, Child = Ui.Text(Root, "Flip", "FG.A3") });
        page.Children.Add(Kit.Segmented(Root, "Flip", ["None", "Horizontal", "Vertical"], _engine.Flip, flip =>
        {
            _engine.Flip = flip;
            _engine.Rotation = 0;
            _engine.Reload();
            _panel?.Refresh();
        }));
        page.Children.Add(Kit.Row(Root, "Rotate", Kit.Value(Root, $"{_engine.Rotation} deg", "Rotate", text =>
        {
            var digits = new string(text.Where(char.IsDigit).ToArray());
            var deg = int.TryParse(digits, out var d) ? (int)(Math.Round(d / 90.0) * 90 % 360) : 0;
            _engine.Rotation = deg;
            if (deg != 0) _engine.Flip = "None";
            _engine.Reload();
            _panel?.Refresh();
        }), 68));
        page.Children.Add(Kit.Row(Root, "Zoom", StoreDropdown("video/zoom", "Zoom"), 68));
        page.Children.Add(Kit.Row(Root, "HDR", Kit.Dropdown(Root, "HDR", ["Auto"], "Auto", null), 68));
        page.Children.Add(Kit.Row(Root, "Resolution", Kit.Dropdown(Root, "Resolution", ["Best Available"], "Best Available", null), 68));
        page.Children.Add(Kit.Row(Root, "Aspect Ratio", StoreDropdown("video/aspect-ratio", "Aspect Ratio"), 68));
        page.Children.Add(Kit.Row(Root, "Crop", StoreDropdown("video/crop", "Crop"), 68));
        page.Children.Add(Kit.Row(Root, "Render", Kit.Dropdown(Root, "Render", ["Local"], "Local", null), 68));
        page.Children.Add(Kit.Rule(Root));
        page.Children.Add(Kit.Heading(Root, "Filters"));
        page.Children.Add(new Border { Height = 36, Child = Ui.Text(Root, "Essential", "FG.A3") });
        page.Children.Add(Kit.Expander(Root, "Essential filters", _essentialOpen, open => { _essentialOpen = open; _panel?.Refresh(); }, () =>
        {
            var sliders = new StackPanel { Padding = new Thickness(16, 4, 16, 16), Background = Ui.B(Root, "BG.A2"), CornerRadius = new CornerRadius(6) };
            foreach (var (id, label) in PictureIds.Zip(["Hue", "Brightness", "Contrast", "Saturation", "Gamma"]))
            {
                sliders.Children.Add(new Border { Height = 44, Child = Ui.Text(Root, label, "FG.A3") });
                var slider = new SettingSlider(_settings.Number(id, 0.5), [], label, 320);
                slider.Committed += (_, v) => _settings.Set(id, Math.Round(v, 3));
                sliders.Children.Add(slider);
            }
            var reset = Kit.WideButton(Root, "Reset", () =>
            {
                foreach (var id in PictureIds) _settings.Set(id, 0.5);
                _panel?.Refresh();
            });
            reset.Margin = new Thickness(0, 16, 0, 0);
            sliders.Children.Add(reset);
            return sliders;
        }));
        return page;
    }

    /// <summary>A dropdown over one of the Settings window's values (same options, same stored value).</summary>
    private Border StoreDropdown(string id, string name, double width = 220) =>
        Kit.Dropdown(Root, name, _settings.Row(id)?.Options ?? [_settings.String(id)], _settings.String(id), v => _settings.Set(id, v), width);

    private FrameworkElement AudioPage()
    {
        var page = new StackPanel();
        page.Children.Add(Kit.Heading(Root, "Defaults"));
        page.Children.Add(Kit.Row(Root, "Audio Track", Kit.Value(Root, _settings.String("playback/default-audio-track"), "Audio Track", v => _settings.Set("playback/default-audio-track", v))));
        page.Children.Add(Kit.Row(Root, "Audio Language", Kit.Value(Root, _settings.String("audio/preferred-audio-language"), "Audio Language", v => _settings.Set("audio/preferred-audio-language", v))));
        page.Children.Add(new Border { Height = 44, Child = Ui.Text(Root, "Stereo Mode", "FG.A3") });
        page.Children.Add(Kit.Dropdown(Root, "Stereo Mode", StereoOptions, _stereo, mode => { _stereo = mode; _engine.SetStereoMode(mode); }, 352));

        page.Children.Add(Kit.Rule(Root));
        page.Children.Add(Kit.Heading(Root, "Synchronization"));
        AddDelay(page, "Audio Track Delay", () => _engine.AudioDelay, v => _engine.AudioDelay = v);

        page.Children.Add(Kit.Rule(Root));
        page.Children.Add(Kit.Heading(Root, "Filters"));
        page.Children.Add(new Border { Height = 36, Child = Ui.Text(Root, "Equalizer", "FG.A3") });
        var presets = new List<string> { "None" };
        presets.AddRange(PlayerEngine.EqualizerPresets);
        page.Children.Add(Kit.Dropdown(Root, "Equalizer", presets, _settings.String("audio/equalizer-preset"), preset =>
        {
            _settings.Set("audio/equalizer", preset != "None");
            _settings.Set("audio/equalizer-preset", preset);
            _panel?.Refresh();
        }, 352));
        page.Children.Add(new Border { Height = 8 });
        page.Children.Add(Kit.Expander(Root, "Equalizer bands", _equalizerOpen, open => { _equalizerOpen = open; _panel?.Refresh(); }, EqualizerBands));
        page.Children.Add(Kit.Row(Root, "2 Pass", Unavailable("2 Pass"), 60));
        return page;
    }

    /// <summary>"Audio - Equalizer": Preamp and the 10 bands, each a dB box over a −20…+20 slider.</summary>
    private FrameworkElement EqualizerBands()
    {
        var values = _settings.Numbers("audio/equalizer-bands") ?? new double[EqualizerPanel.Labels.Length];
        if (values.Length != EqualizerPanel.Labels.Length) values = new double[EqualizerPanel.Labels.Length];
        var bands = new StackPanel { Padding = new Thickness(16, 4, 16, 16), Background = Ui.B(Root, "BG.A2"), CornerRadius = new CornerRadius(6) };
        for (var i = 0; i < values.Length; i++)
        {
            var index = i;
            void Commit(double db)
            {
                values[index] = Math.Round(Math.Clamp(db, -20, 20), 1);
                _settings.Set("audio/equalizer", true);
                _settings.Set("audio/equalizer-bands", values.ToArray());
                _panel?.Refresh();
            }
            bands.Children.Add(Kit.Row(Root, EqualizerPanel.Labels[i], Kit.Value(Root, $"{values[i].ToString("0.0", CultureInfo.InvariantCulture)} dB", EqualizerPanel.Labels[i], text =>
            {
                if (double.TryParse(text.Replace("dB", "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var db)) Commit(db);
            }), 50));
            var slider = new SettingSlider((values[i] + 20) / 40, [], EqualizerPanel.Labels[i] + " slider", 320);
            slider.Committed += (_, v) => Commit(-20 + 40 * v);
            bands.Children.Add(slider);
        }
        return bands;
    }

    /// <summary>Delay box ("0.000 s") over a −10 s … +10 s slider.</summary>
    private void AddDelay(StackPanel page, string label, Func<double> get, Action<double> set)
    {
        var delay = get();
        page.Children.Add(Kit.Row(Root, label, Kit.Value(Root, $"{delay.ToString("0.000", CultureInfo.InvariantCulture)} s", label, text =>
        {
            if (double.TryParse(text.Replace("s", "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) set(Math.Clamp(d, -60, 60));
            _panel?.Refresh();
        })));
        var slider = new SettingSlider((Math.Clamp(delay, -10, 10) + 10) / 20, ["-10 s", "0 s", "+10 s"], label + " slider", 352);
        slider.Committed += (_, v) =>
        {
            set(Math.Round((v * 20 - 10) * 20) / 20); // 50 ms steps
            _panel?.Refresh();
        };
        page.Children.Add(slider);
    }

    private FrameworkElement SubtitlePage()
    {
        var page = new StackPanel();
        page.Children.Add(Kit.Heading(Root, "Defaults"));
        page.Children.Add(Kit.Row(Root, "Subtitle Track", Kit.Value(Root, _settings.String("playback/default-subtitle-track"), "Subtitle Track", v => _settings.Set("playback/default-subtitle-track", v))));
        page.Children.Add(Kit.Row(Root, "Subtitle Language", Kit.Value(Root, _settings.String("subtitles/preferred-language"), "Subtitle Language", v => _settings.Set("subtitles/preferred-language", v))));

        page.Children.Add(Kit.Rule(Root));
        page.Children.Add(Kit.Heading(Root, "Synchronization"));
        AddDelay(page, "Subtitle Track Delay", () => _engine.SubtitleDelay, v => _engine.SubtitleDelay = v);

        page.Children.Add(Kit.Rule(Root));
        page.Children.Add(Kit.Heading(Root, "Appearance"));
        page.Children.Add(Kit.Row(Root, "Embedded Sub Format", Unavailable("Embedded Sub Format")));
        page.Children.Add(Kit.Row(Root, "Subtitle Font", Kit.Value(Root, _settings.String("subtitles/font"), "Subtitle Font", v => _settings.Set("subtitles/font", v))));
        page.Children.Add(Kit.Row(Root, "Text Color", Kit.Value(Root, _settings.String("subtitles/text-color"), "Text Color", v => SetColor("subtitles/text-color", v))));
        page.Children.Add(Kit.Row(Root, "Outline Color", Kit.Value(Root, _settings.String("subtitles/outline-color"), "Outline Color", v => SetColor("subtitles/outline-color", v))));
        page.Children.Add(Kit.Note(Root, "Font and colours apply from the next start of VLC الحلم."));
        return page;
    }

    private void SetColor(string id, string text)
    {
        if (TryParseColor(text.Trim(), out _)) _settings.Set(id, text.Trim().ToUpperInvariant());
        _panel?.Refresh();
    }

    /// <summary>libvlc's subtitle renderer options, from Settings › Subtitles (read once, at engine start).</summary>
    private string[] SubtitleStartupOptions()
    {
        var options = new List<string>();
        var font = _settings.String("subtitles/font");
        if (font.Length > 0 && !font.StartsWith("System", StringComparison.OrdinalIgnoreCase)) options.Add("--freetype-font=" + font);
        if (TryParseColor(_settings.String("subtitles/text-color"), out var text)) options.Add($"--freetype-color={(text.R << 16) | (text.G << 8) | text.B}");
        if (TryParseColor(_settings.String("subtitles/outline-color"), out var outline)) options.Add($"--freetype-outline-color={(outline.R << 16) | (outline.G << 8) | outline.B}");
        return [.. options];
    }

    // ───────────────────────────── Queue ─────────────────────────────

    private FrameworkElement QueuePage()
    {
        var page = new StackPanel();
        var repeat = _settings.String("playback/repeat");
        page.Children.Add(Kit.ListTitle(Root, $"{_queue.Count} item{(_queue.Count == 1 ? "" : "s")}",
            Kit.Tool(Root, "sort", "Sort A–Z", () =>
            {
                _queue = [.. _queue.OrderBy(p => Path.GetFileName(p), StringComparer.CurrentCultureIgnoreCase)];
                _queueSelection = -1;
                _panel?.Refresh();
            }),
            Kit.Tool(Root, "repeat.right", $"Repeat: {repeat}", () =>
            {
                _settings.Set("playback/repeat", repeat switch { "Off" => "All", "All" => "Current item", _ => "Off" });
                _panel?.Refresh();
            }, repeat != "Off"),
            Kit.Tool(Root, "shuffle.right", "Shuffle", ToggleShuffle, _shuffle),
            Kit.Tool(Root, "remove", "Remove from queue", () =>
            {
                if (_queueSelection < 0 || _queueSelection >= _queue.Count) return;
                _queue.RemoveAt(_queueSelection);
                _queueSelection = Math.Min(_queueSelection, _queue.Count - 1);
                _panel?.Refresh();
            }),
            Kit.Tool(Root, "add", "Add to queue", () => _ = AddToQueueAsync())));

        for (var i = 0; i < _queue.Count; i++)
        {
            var index = i;
            var path = _queue[i];
            var playing = string.Equals(path, _engine.CurrentSource, StringComparison.OrdinalIgnoreCase);
            var name = Ui.Text(Root, Path.GetFileName(path) is { Length: > 0 } n ? n : path, playing ? "Accent.Main" : "FG.A1");
            var row = new Grid { ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(34) }, new ColumnDefinition() } };
            row.Children.Add(new VIcon { Glyph = "handle", Size = 20, Foreground = Ui.B(Root, "FG.A3") });
            Grid.SetColumn(name, 1);
            row.Children.Add(name);
            var button = new Button
            {
                Style = Ui.S("PlainButton"), Height = 44, CornerRadius = new CornerRadius(6),
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(8, 0, 8, 0), Margin = new Thickness(-8, 0, -8, 0),
                Background = index == _queueSelection ? Ui.B(Root, "BG.A1") : null,
                Content = row,
            };
            AutomationProperties.SetName(button, Path.GetFileName(path));
            if (playing) AutomationProperties.SetItemStatus(button, "Playing");
            ToolTipService.SetToolTip(button, "Click to select, double-click to play");
            button.Click += (_, _) => { _queueSelection = index; _panel?.Refresh(); };
            button.DoubleTapped += (_, _) => Play(path, _queue);
            page.Children.Add(button);
        }
        if (_queue.Count == 0) page.Children.Add(Kit.Note(Root, "Nothing is queued. Add files with +."));
        return page;
    }

    private async Task AddToQueueAsync()
    {
        var picker = new FileOpenPicker();
        picker.FileTypeFilter.Add("*");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        var files = await picker.PickMultipleFilesAsync();
        foreach (var file in files) if (!_queue.Contains(file.Path, StringComparer.OrdinalIgnoreCase)) _queue.Add(file.Path);
        _panel?.Refresh();
    }

    /// <summary>Next item for the queue's shuffle; null when there is nothing else to play.</summary>
    private string? ShuffleNext()
    {
        var others = _queue.Where(p => !string.Equals(p, _engine.CurrentSource, StringComparison.OrdinalIgnoreCase)).ToList();
        return others.Count == 0 ? null : others[Random.Shared.Next(others.Count)];
    }

    private FrameworkElement BookmarksPage()
    {
        var page = new StackPanel();
        var source = _engine.CurrentSource;
        var marks = source is not null && _bookmarks.TryGetValue(source, out var list) ? list : [];
        page.Children.Add(Kit.ListTitle(Root, $"{marks.Count} bookmark{(marks.Count == 1 ? "" : "s")}",
            Kit.Tool(Root, "add", "Add a bookmark here", () =>
            {
                if (source is null) return;
                if (!_bookmarks.TryGetValue(source, out var l)) _bookmarks[source] = l = [];
                l.Add(_engine.Time);
                l.Sort();
                _panel?.Refresh();
            })));
        foreach (var time in marks)
        {
            var choice = Kit.Choice(Root, Format(time), false, () => _engine.SeekTo(time));
            var remove = Kit.Tool(Root, "remove", $"Remove bookmark {Format(time)}", () => { marks.Remove(time); _panel?.Refresh(); });
            remove.HorizontalAlignment = HorizontalAlignment.Right;
            page.Children.Add(new Grid { Children = { choice, remove } });
        }
        if (marks.Count == 0) page.Children.Add(Kit.Note(Root, "Add a bookmark with + to come back to this moment."));
        return page;
    }

    private FrameworkElement ChaptersPage()
    {
        var page = new StackPanel();
        var chapters = _engine.Chapters;
        page.Children.Add(Kit.ListTitle(Root, $"{chapters.Count} chapter{(chapters.Count == 1 ? "" : "s")}"));
        var now = _engine.Time;
        for (var i = 0; i < chapters.Count; i++)
        {
            var (name, start) = chapters[i];
            var end = i + 1 < chapters.Count ? chapters[i + 1].Start : long.MaxValue;
            var choice = Kit.Choice(Root, name, now >= start && now < end, () => { _engine.SeekTo(start); _panel?.Refresh(); });
            var time = Ui.Text(Root, Format(start), "FG.A3");
            time.HorizontalAlignment = HorizontalAlignment.Right;
            time.IsHitTestVisible = false;
            page.Children.Add(new Grid { Children = { choice, time } });
        }
        if (chapters.Count == 0) page.Children.Add(Kit.Note(Root, "This media has no chapters."));
        return page;
    }
}
