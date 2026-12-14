using System.Text.RegularExpressions;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using VlcAlHulm.Controls;
using VlcAlHulm.Engine;
using VlcAlHulm.Settings;
using Windows.System;

namespace VlcAlHulm;

/// <summary>The settings panel, and the settings that change how the window and the player behave.</summary>
public sealed partial class MainWindow
{
    private SettingsView? _settingsView;

    // ───────────────────────────── Panel ─────────────────────────────

    private void Settings_Click(object sender, RoutedEventArgs e) => ShowSettings();

    private void ShowSettings(string? category = null)
    {
        if (_settingsView is null)
        {
            _settingsView = new SettingsView(_settings)
            {
                WindowHandle = WinRT.Interop.WindowNative.GetWindowHandle(this),
                Picking = Picking,
                EqualizerPresets = () => PlayerEngine.EqualizerPresets,
            };
            _settingsView.CloseRequested += (_, _) => HideSettings();
            _settingsView.ActionInvoked += (_, id) => _ = SettingsActionAsync(id);
            SettingsHost.Child = _settingsView;
        }
        _settingsView.Open(category);
        SettingsOverlay.Visibility = Visibility.Visible;
        SizeSettings();
    }

    private void HideSettings()
    {
        SettingsOverlay.Visibility = Visibility.Collapsed;
        Root.Focus(FocusState.Programmatic);
    }

    /// <summary>Clicking the dimmed area around the panel closes it.</summary>
    private void SettingsOverlay_Tapped(object sender, TappedRoutedEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, SettingsOverlay)) HideSettings();
    }

    private void SettingsOverlay_SizeChanged(object sender, SizeChangedEventArgs e) => SizeSettings();

    /// <summary>1048x865 as designed, smaller when the window is.</summary>
    private void SizeSettings()
    {
        if (_settingsView is null) return;
        _settingsView.Width = Math.Max(600, Math.Min(1048, SettingsOverlay.ActualWidth - 24));
        _settingsView.Height = Math.Max(400, Math.Min(865, SettingsOverlay.ActualHeight - 24));
    }

    private async Task SettingsActionAsync(string id)
    {
        switch (id)
        {
            case "global/open-logs-folder":
                var logs = Path.GetDirectoryName(Path.GetFullPath(Log.FilePath))!;
                Directory.CreateDirectory(logs);
                await Launcher.LaunchFolderPathAsync(logs);
                break;
            case "global/open-configurations-folder":
                Directory.CreateDirectory(SettingsStore.Folder);
                await Launcher.LaunchFolderPathAsync(SettingsStore.Folder);
                break;
            case "global/reset-all-settings":
                if (await ConfirmAsync("Reset all settings?", "Every setting goes back to its default. Your library and history stay.", "Reset"))
                {
                    _settings.Reset();
                }
                break;
            case "privacy/clear-history-now":
                if (await ConfirmAsync("Clear history?", "The Recent list and the watched marks are cleared.", "Clear"))
                {
                    _recent.Clear();
                    _progress.Clear();
                    if (_section is Section.Home or Section.Recent) ShowSection(_section); else ApplyFilter();
                }
                break;
            case "video/reset-picture":
                foreach (var key in new[] { "video/hue", "video/brightness", "video/contrast", "video/saturation", "video/gamma" })
                {
                    _settings.Set(key, 0.5);
                }
                break;
            case "controls/defaults":
                await ShowShortcutsAsync();
                break;
            case "controls/reset-all-shortcuts":
                if (CustomKeysSettings.All(s => _settings.String(s).Length == 0))
                {
                    await ShowMessageAsync("Keyboard shortcuts", "The shortcuts are the defaults; there is nothing to reset yet.");
                }
                else if (await ConfirmAsync("Reset all shortcuts?", "Every key you changed goes back to its default, in both shortcut styles.", "Reset"))
                {
                    ResetCustomKeys();
                }
                break;
            case "performance/rescan-plugins":
                await ShowMessageAsync("VLC plugins", "VLC looks for plugins each time the player starts. Restart VLC الحلم to pick up new ones.");
                break;
        }
    }

    // ───────────────────────────── Applying settings ─────────────────────────────

    /// <summary>Settings › General › Diagnostics to the log (plan 5, C6).</summary>
    internal static void ApplyLogSettings(SettingsStore settings) =>
        Log.Configure(settings.Bool("global/save-a-log"), settings.String("global/log-file"), settings.String("global/log-details"));

    /// <summary>Applies one setting (or all of them, for "*") to the window and the engine.</summary>
    private void ApplySetting(string id)
    {
        var all = id == "*";
        if (all || id == "global/interface-language") ApplyLanguage();
        if (all || id == "global/theme") ApplyTheme();
        if (id == AppFonts.Setting) AppFonts.Set(_settings.String(AppFonts.Setting), Root);
        if (id == "controls/shortcut-style") AddShortcuts();
        if (all || id is "global/save-a-log" or "global/log-file" or "global/log-details") ApplyLogSettings(_settings);
        if (id == RailSetting) SetMode(_mode);
        if (all || id == "global/accent-color")
        {
            if (TryParseColor(_settings.String("global/accent-color"), out var accent)) Theme.SetAccent(accent);
            StyleCaptionButtons();
        }
        if (all || id == "library/video-folder")
        {
            Library.Library.VideoFolder = _settings.String("library/video-folder");
            if (!all && _section == Section.Videos) NavigateTo(Library.Library.Root(Library.MediaKind.Video), record: false);
        }
        if (all || id == "playback/default-playback-speed")
        {
            // The slider runs 0.25 … 2 (its tick labels); snap to 0.05.
            var rate = 0.25 + 1.75 * _settings.Number("playback/default-playback-speed", 0.43);
            _engine.Rate = Math.Round(rate * 20) / 20;
        }
        if (id == "audio/equalizer-preset")
        {
            var name = _settings.String(id);
            var values = name == "None" ? new double[EqualizerPanel.Labels.Length] : PlayerEngine.EqualizerPreset(name);
            if (values is not null) _settings.Set("audio/equalizer-bands", values); // raises "audio/equalizer-bands"
        }
        if (all || id is "audio/equalizer" or "audio/equalizer-bands")
        {
            _engine.SetEqualizer(_settings.Bool("audio/equalizer")
                ? _settings.Numbers("audio/equalizer-bands") ?? new double[EqualizerPanel.Labels.Length]
                : null);
        }
        if (id is "video/zoom" or "video/aspect-ratio" or "video/crop" or "video/hue" or "video/brightness"
            or "video/contrast" or "video/saturation" or "video/gamma") ApplyPlayerSettings();
        if (id == "performance/hardware-accelerated-decoding")
        {
            _engine.HardwareDecoding = _settings.String(id);
            _engine.Reload(); // the playing file picks it up where it was
        }
        if (id == "audio/visualizer")
        {
            _engine.Visualizer = _settings.String(id);
            _engine.Reload();
            if (_engine.CurrentSource is { } playing) ShowMusic(playing);
            SetMode(_mode);
        }
        if (all || id == "interface/hide-after")
        {
            // 0 … 10 s on the slider; under 1.5 s the controls vanish before they can be used.
            _hideControlsTimer.Interval = TimeSpan.FromSeconds(Math.Max(1.5, 10 * _settings.Number("interface/hide-after", 0.3)));
        }
        if (all || id == StopAfterEach) ShowAutoplayState();
        if (all || id == "interface/auto-hide-the-controls")
        {
            PlaceBars();
            ShowBars();
        }
    }

    /// <summary>The picture settings the player panel and Settings › Video share, applied to the engine.</summary>
    private void ApplyPlayerSettings()
    {
        _engine.Zoom = _settings.String("video/zoom") switch
        {
            "1:4" => 0.25f,
            "1:2" => 0.5f,
            "Original size" => 1f,
            "2:1" => 2f,
            _ => 0f,
        };
        var aspect = _settings.String("video/aspect-ratio");
        _engine.AspectRatio = aspect is "" or "Automatic" ? null : aspect;
        var crop = _settings.String("video/crop");
        _engine.Crop = crop is "" or "None" ? null : crop;
        _engine.SetAdjust(_settings.Number("video/hue", 0.5), _settings.Number("video/brightness", 0.5),
                          _settings.Number("video/contrast", 0.5), _settings.Number("video/saturation", 0.5),
                          _settings.Number("video/gamma", 0.5));
        _engine.Visualizer = _settings.String("audio/visualizer");
        _engine.HardwareDecoding = _settings.String("performance/hardware-accelerated-decoding");
    }

    private bool _translatePending;

    /// <summary>
    /// "Interface language": Arabic lays the window out right to left and shows the Arabic text
    /// (Controls/Loc.cs). The title bar (the system caption buttons stay on the right), the video
    /// picture and the player's control bars keep left-to-right, as media controls do in RTL players.
    /// </summary>
    private void ApplyLanguage()
    {
        var arabic = _settings.String("global/interface-language") == Loc.ArabicName;
        Loc.SetArabic(arabic);
        Root.FlowDirection = arabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        TitleBar.FlowDirection = FlowDirection.LeftToRight;
        VideoHost.FlowDirection = FlowDirection.LeftToRight;
        BottomBars.FlowDirection = FlowDirection.LeftToRight;
        PlacePanel();
        TranslateSoon();
    }

    /// <summary>Translates the window once the current layout pass is over (at most one pending pass).</summary>
    private void TranslateSoon()
    {
        if (_translatePending) return;
        _translatePending = true;
        DispatcherQueue.EnqueueGuarded(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            _translatePending = false;
            Loc.Apply(Root);
        });
    }

    private void ApplyTheme()
    {
        Root.RequestedTheme = _settings.String("global/theme") switch
        {
            "Light" => ElementTheme.Light,
            "Dark" => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };
        var resolved = Root.ActualTheme == ElementTheme.Default
            ? Application.Current.RequestedTheme == ApplicationTheme.Light ? ElementTheme.Light : ElementTheme.Dark
            : Root.ActualTheme;
        var changed = resolved != Theme.Current;
        Theme.Current = resolved;
        // ActualThemeChanged does not fire for Root when its own RequestedTheme is set from code.
        if (changed && Root.IsLoaded) OnThemeChanged();
    }

    /// <summary>Elements built in code take their colours when made, so they are made again.</summary>
    private void OnThemeChanged()
    {
        Theme.Current = Root.ActualTheme;
        StyleCaptionButtons();
        UpdateNavSelection();
        SetCrumbs(_crumbs);
        ApplyFilter();
        // Rebuild after the click that changed the theme has finished (it lives in the old panel),
        // and once the new theme has reached the panel's elements.
        DispatcherQueue.EnqueueGuarded(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (_settingsView is not null && SettingsOverlay.Visibility == Visibility.Visible) _settingsView.Open();
        });
    }

    internal static bool TryParseColor(string hex, out Windows.UI.Color color)
    {
        color = default;
        if (!Regex.IsMatch(hex, "^#[0-9A-Fa-f]{6}$")) return false;
        var v = Convert.ToUInt32(hex[1..], 16);
        color = Windows.UI.Color.FromArgb(255, (byte)(v >> 16), (byte)(v >> 8), (byte)v);
        return true;
    }

    /// <summary>"10 s", "300 s" … from Settings › Controls › Skip Amounts.</summary>
    private TimeSpan SkipAmount(string id, double fallback)
    {
        var match = Regex.Match(_settings.String(id), @"\d+(\.\d+)?");
        var seconds = match.Success && double.TryParse(match.Value, System.Globalization.CultureInfo.InvariantCulture, out var s) && s > 0 ? s : fallback;
        return TimeSpan.FromSeconds(seconds);
    }

    /// <summary>Settings › Playback › Order: repeat, then what to do at the end.</summary>
    private void OnPlaybackEnded()
    {
        if (_engine.CurrentSource is { } finished) _progress.Set(finished, 1);
        if (_sleepAtEnd)
        {
            // Sleep timer "End of current item": stop here.
            _sleepAtEnd = false;
            _sleep = "Off";
            return;
        }
        var repeat = _settings.String("playback/repeat");
        if (repeat == "Current item" && _engine.CurrentSource is { } current)
        {
            Play(current, _queue);
            return;
        }
        // Plan 1, Y5: the next file is offered in the corner card while Autoplay is on; off, playback ends here.
        var index = _queue.FindIndex(p => string.Equals(p, _engine.CurrentSource, StringComparison.OrdinalIgnoreCase));
        var next = _shuffle ? ShuffleNext()
            : index >= 0 && index + 1 < _queue.Count ? _queue[index + 1]
            : repeat == "All" && _queue.Count > 0 ? _queue[0]
            : null;
        if (next is not null && MoveOn(next)) return;
        switch (_settings.String("playback/when-playback-finishes"))
        {
            case "Close the player":
                if (_fullscreen) SetFullscreen(false);
                SetMode(Mode.Library);
                break;
            case "Quit":
                Close();
                break;
        }
    }

    /// <summary>Settings › Controls › Mouse › "Scroll wheel" over the video.</summary>
    private void Video_PointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(VideoHost).Properties;
        if (point.MouseWheelDelta == 0) return;
        var action = _settings.String(point.IsHorizontalMouseWheel ? "controls/horizontal-scroll" : "controls/scroll-wheel");
        var up = point.MouseWheelDelta > 0;
        if (action == "Volume")
        {
            ChangeVolume(up ? 0.05 : -0.05);
            ShowFeedback(VolumeShown());
        }
        else if (action == "Seek")
        {
            var amount = up ? SkipAmount("controls/short-skip", 10) : -SkipAmount("controls/short-skip", 10);
            _engine.SkipBy(amount);
            ShowFeedback(SkipShown(amount));
        }
        else return;
        e.Handled = true;
    }
}
