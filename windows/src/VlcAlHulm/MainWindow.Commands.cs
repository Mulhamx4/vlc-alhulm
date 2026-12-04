using Microsoft.UI.Xaml;
using VlcAlHulm.Controls;
using VlcAlHulm.Engine;
using VlcAlHulm.Player;
using Windows.System;

namespace VlcAlHulm;

/// <summary>
/// The command list (plan 1, F0.1): every action with keys, plus the ones the bar items and menus run.
/// The keys are bound in AddShortcuts and listed in the Keyboard Shortcuts dialog and the onboarding
/// from here; menus take their shortcut captions from here.
/// </summary>
public sealed partial class MainWindow
{
    private const VirtualKeyModifiers Shift = VirtualKeyModifiers.Shift, Ctrl = VirtualKeyModifiers.Control, Alt = VirtualKeyModifiers.Menu;
    private const VirtualKey Comma = (VirtualKey)188, Period = (VirtualKey)190, Slash = (VirtualKey)191, Backslash = (VirtualKey)220;

    private List<PlayerCommand>? _commands;

    /// <summary>In the Keyboard Shortcuts dialog's order: by section, then as listed.</summary>
    private List<PlayerCommand> Commands => _commands ??= BuildCommands();

    private PlayerCommand Command(string id) => Commands.First(c => c.Id == id);

    /// <summary>A menu row that runs a command and shows its main key.</summary>
    private MenuEntry CommandEntry(string id, string label, string? glyph = null)
    {
        var command = Command(id);
        return new MenuEntry(label, glyph, command.MainKey, command.Run);
    }

    /// <summary>"YouTube" (the default, plan 1 Y4 / Q6) or "VLC": which keys the commands answer to.</summary>
    private bool YouTubeKeys => _settings.String("controls/shortcut-style") != "VLC";

    private List<PlayerCommand> BuildCommands()
    {
        static KeyChord K(VirtualKey key, VirtualKeyModifiers modifiers = VirtualKeyModifiers.None) => new(key, modifiers);
        Action Skip(string setting, double fallback, int sign) => () => _engine.SkipBy(sign * SkipAmount(setting, fallback));
        Action Seconds(int seconds) => () => _engine.SkipBy(TimeSpan.FromSeconds(seconds));
        var yt = YouTubeKeys;
        // The keys of one style; the other style leaves the command without keys (a button or menu can still run it).
        KeyChord[] Vlc(params KeyChord[] keys) => yt ? [] : keys;
        KeyChord[] Yt(params KeyChord[] keys) => yt ? keys : [];
        KeyChord[] Both(params KeyChord[] keys) => keys;

        return
        [
            new("fullscreen", "Toggle fullscreen", "Basic", () => SetFullscreen(!_fullscreen), Both(K(VirtualKey.F), K(VirtualKey.F11))),
            new("escape", "Exit fullscreen / close panel", "Basic", () =>
            {
                if (_panelKind != PanelKind.None) HidePanel();
                else if (_fullscreen) SetFullscreen(false);
                else if (_uiHidden) ToggleHideUi();
            }, Both(K(VirtualKey.Escape))),
            new("hide-ui", "Hide / show interface", "Basic", ToggleHideUi, Both(K(Backslash, Ctrl))),

            new("play-pause", "Play / pause", "Playback", () => _engine.PlayPause(), yt ? [K(VirtualKey.Space), K(VirtualKey.K)] : [K(VirtualKey.Space)]),
            new("stop", "Stop playback", "Playback", () => _engine.Stop(), Both(K(VirtualKey.S))),
            new("next", "Next item", "Playback", () => PlayNeighbour(+1), yt ? [K(VirtualKey.N, Shift)] : [K(VirtualKey.N), K(Period, Shift)]),
            new("previous", "Previous item", "Playback", () => PlayNeighbour(-1), yt ? [K(VirtualKey.P, Shift)] : [K(VirtualKey.P), K(Comma, Shift)]),
            new("frame.next", "Next frame", "Playback", () => _engine.StepFrame(+1), Both(K(Period))),
            new("frame.previous", "Previous frame", "Playback", () => _engine.StepFrame(-1), Both(K(Comma))),
            new("skip.back.short", "Short skip back", "Playback", Skip("controls/short-skip", 10, -1), Vlc(K(VirtualKey.Left))),
            new("skip.forward.short", "Short skip forward", "Playback", Skip("controls/short-skip", 10, +1), Vlc(K(VirtualKey.Right))),
            new("skip.back.very-short", "Very short skip back", "Playback", Skip("controls/very-short-skip", 3, -1), Both(K(VirtualKey.Left, Shift))),
            new("skip.forward.very-short", "Very short skip forward", "Playback", Skip("controls/very-short-skip", 3, +1), Both(K(VirtualKey.Right, Shift))),
            new("skip.back.medium", "Medium skip back", "Playback", Skip("controls/medium-skip", 60, -1), Both(K(VirtualKey.Left, Alt))),
            new("skip.forward.medium", "Medium skip forward", "Playback", Skip("controls/medium-skip", 60, +1), Both(K(VirtualKey.Right, Alt))),
            new("skip.back.long", "Long skip back", "Playback", Skip("controls/long-skip", 300, -1), Vlc(K(VirtualKey.Left, Ctrl))),
            new("skip.forward.long", "Long skip forward", "Playback", Skip("controls/long-skip", 300, +1), Vlc(K(VirtualKey.Right, Ctrl))),
            new("backward5", "Backward 5 seconds", "Playback", Seconds(-5), Yt(K(VirtualKey.Left))),
            new("forward5", "Forward 5 seconds", "Playback", Seconds(5), Yt(K(VirtualKey.Right))),
            new("backward10", "Backward 10 seconds", "Playback", Seconds(-10), Yt(K(VirtualKey.J))),
            new("forward10", "Forward 10 seconds", "Playback", Seconds(10), Yt(K(VirtualKey.L))),
            new("backward15", "Backward 15 seconds", "Playback", Seconds(-15)),
            new("forward15", "Forward 15 seconds", "Playback", Seconds(15)),
            new("chapter.previous", "Previous chapter", "Playback", () => JumpChapter(-1), Yt(K(VirtualKey.Left, Ctrl))),
            new("chapter.next", "Next chapter", "Playback", () => JumpChapter(+1), Yt(K(VirtualKey.Right, Ctrl))),
            new("speed.down", "Slower", "Playback", () => StepSpeed(-1), Yt(K(Comma, Shift))),
            new("speed.up", "Faster", "Playback", () => StepSpeed(+1), Yt(K(Period, Shift))),
            new("seek.percent", "Jump to 0% … 90%", "Playback", () => { },
                Yt([.. Enumerable.Range(0, 10).Select(n => K(VirtualKey.Number0 + n))])) { RunKey = n => _engine.Seek(n / 10.0) },
            new("replay", "Replay", "Playback", () =>
            {
                if (_engine.State is PlaybackState.Ended or PlaybackState.Idle) { _engine.PlayPause(); return; }
                _engine.SeekTo(0);
                if (_engine.State == PlaybackState.Paused) _engine.PlayPause();
            }),
            new("shuffle", "Shuffle", "Playback", ToggleShuffle),

            new("volume.up", "Volume up", "Audio", () => ChangeVolume(0.05), Both(K(VirtualKey.Up))),
            new("volume.down", "Volume down", "Audio", () => ChangeVolume(-0.05), Both(K(VirtualKey.Down))),
            new("mute", "Mute", "Audio", ToggleMute, Both(K(VirtualKey.M))),
            new("audio-track", "Cycle audio track", "Audio", () => CycleTrack(subtitles: false), Both(K(VirtualKey.B))),

            new("subtitle-track", "Cycle subtitle track", "Subtitles", () => CycleTrack(subtitles: true), Both(K(VirtualKey.V))),
            new("subtitles", "Subtitles on / off", "Subtitles", ToggleSubtitles, Yt(K(VirtualKey.C))),

            new("open.file", "Open file(s)", "Open Media", () => _ = PickAndPlayAsync(), Both(K(VirtualKey.O, Ctrl))),
            new("open.folder", "Open folder", "Open Media", () => _ = OpenFolderAsync(), Both(K(VirtualKey.F, Ctrl))),
            new("open.network", "Open network stream", "Open Media", () => OpenNetwork_Click(this, new RoutedEventArgs()), Both(K(VirtualKey.N, Ctrl))),
            new("open.disc", "Open disc", "Open Media", () => _ = OpenDiscAsync(), Both(K(VirtualKey.D, Ctrl))),
            new("open.capture", "Open capture device", "Open Media", () => Play("dshow://"), Both(K(VirtualKey.C, Ctrl))),

            new("queue", "Show / hide queue", "Interface", () => TogglePanel(PanelKind.Queue, "queue"), Both(K(VirtualKey.Q))),
            // YouTube's T is its theatre mode; here it gives the video the sidebar's room.
            new("sidebar", "Show / hide sidebar", "Interface", () => SidebarToggle_Click(this, new RoutedEventArgs()), yt ? [K(VirtualKey.T)] : [K(VirtualKey.L)]),
            new("snapshot", "Take a snapshot", "Interface", () => _ = SnapshotAsync(), Both(K(VirtualKey.S, Shift))),
            new("pip", "Picture in picture", "Interface", TogglePictureInPicture, Yt(K(VirtualKey.I))),
            new("home", "Go home", "Interface", () => { ShowSection(Section.Home); SetMode(Mode.Library); }),
            new("shortcuts", "Keyboard shortcuts", "Interface", () => _ = ShowShortcutsAsync(), Yt(K(Slash, Shift))),
            new("settings", "Settings", "Interface", () => ShowSettings(), Both(K(VirtualKey.P, Ctrl))),
            new("about", "About VLC", "Interface", () => About_Click(this, new RoutedEventArgs()), Both(K(VirtualKey.F1, Shift))),
            // Windows quits with Alt + F4 (plan 1, note 20; Ctrl + Q is the Linux key); Closed saves the progress.
            new("quit", "Quit", "Interface", Close, Both(new KeyChord(VirtualKey.F4, Alt, BySystem: true))),
        ];
    }

    /// <summary>To the start of the next chapter, or of this one (the previous one when it began under 3 s ago). Without chapters, a long skip.</summary>
    private void JumpChapter(int direction)
    {
        var chapters = _engine.Chapters;
        if (chapters.Count < 2)
        {
            _engine.SkipBy(direction * SkipAmount("controls/long-skip", 300));
            return;
        }
        var now = _engine.Time;
        var target = direction > 0
            ? chapters.Select(c => c.Start).FirstOrDefault(start => start > now + 500, -1)
            : chapters.Select(c => c.Start).LastOrDefault(start => start < now - 3000, 0);
        if (target >= 0) _engine.SeekTo(target);
    }

    private static readonly double[] Speeds = [0.25, 0.5, 0.75, 1, 1.25, 1.5, 1.75, 2];

    /// <summary>YouTube's speed steps: 0.25 … 2 by a quarter.</summary>
    private void StepSpeed(int direction)
    {
        var rate = _engine.Rate;
        var next = direction > 0 ? Speeds.FirstOrDefault(s => s > rate + 0.01, Speeds[^1]) : Speeds.LastOrDefault(s => s < rate - 0.01, Speeds[0]);
        _engine.Rate = next;
    }

    private int _subtitlesOff = -1; // the track C turned off, to turn back on

    /// <summary>Subtitles off, or back to the track that was on (the first one if none was).</summary>
    private void ToggleSubtitles()
    {
        if (_engine.SubtitleTrack >= 0)
        {
            _subtitlesOff = _engine.SubtitleTrack;
            _engine.SetSubtitleTrack(-1);
        }
        else
        {
            var tracks = _engine.SubtitleTracks.Where(t => t.Id >= 0).ToList();
            if (tracks.Count == 0) return;
            _engine.SetSubtitleTrack(tracks.Any(t => t.Id == _subtitlesOff) ? _subtitlesOff : tracks[0].Id);
        }
        if (_panelKind == PanelKind.Tracks) _panel?.Refresh();
    }
}
