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
    private const VirtualKey Comma = (VirtualKey)188, Period = (VirtualKey)190, Backslash = (VirtualKey)220;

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

    private List<PlayerCommand> BuildCommands()
    {
        static KeyChord K(VirtualKey key, VirtualKeyModifiers modifiers = VirtualKeyModifiers.None) => new(key, modifiers);
        Action Skip(string setting, double fallback, int sign) => () => _engine.SkipBy(sign * SkipAmount(setting, fallback));
        Action Seconds(int seconds) => () => _engine.SkipBy(TimeSpan.FromSeconds(seconds));

        return
        [
            new("fullscreen", "Toggle fullscreen", "Basic", () => SetFullscreen(!_fullscreen), K(VirtualKey.F), K(VirtualKey.F11)),
            new("escape", "Exit fullscreen / close panel", "Basic", () =>
            {
                if (_panelKind != PanelKind.None) HidePanel();
                else if (_fullscreen) SetFullscreen(false);
                else if (_uiHidden) ToggleHideUi();
            }, K(VirtualKey.Escape)),
            new("hide-ui", "Hide / show interface", "Basic", ToggleHideUi, K(Backslash, Ctrl)),

            new("play-pause", "Play / pause", "Playback", () => _engine.PlayPause(), K(VirtualKey.Space)),
            new("stop", "Stop playback", "Playback", () => _engine.Stop(), K(VirtualKey.S)),
            new("next", "Next item", "Playback", () => PlayNeighbour(+1), K(VirtualKey.N), K(Period, Shift)),
            new("previous", "Previous item", "Playback", () => PlayNeighbour(-1), K(VirtualKey.P), K(Comma, Shift)),
            new("frame.next", "Next frame", "Playback", () => _engine.StepFrame(+1), K(Period)),
            new("frame.previous", "Previous frame", "Playback", () => _engine.StepFrame(-1), K(Comma)),
            new("skip.back.short", "Short skip back", "Playback", Skip("controls/short-skip", 10, -1), K(VirtualKey.Left)),
            new("skip.forward.short", "Short skip forward", "Playback", Skip("controls/short-skip", 10, +1), K(VirtualKey.Right)),
            new("skip.back.very-short", "Very short skip back", "Playback", Skip("controls/very-short-skip", 3, -1), K(VirtualKey.Left, Shift)),
            new("skip.forward.very-short", "Very short skip forward", "Playback", Skip("controls/very-short-skip", 3, +1), K(VirtualKey.Right, Shift)),
            new("skip.back.medium", "Medium skip back", "Playback", Skip("controls/medium-skip", 60, -1), K(VirtualKey.Left, Alt)),
            new("skip.forward.medium", "Medium skip forward", "Playback", Skip("controls/medium-skip", 60, +1), K(VirtualKey.Right, Alt)),
            new("skip.back.long", "Long skip back", "Playback", Skip("controls/long-skip", 300, -1), K(VirtualKey.Left, Ctrl)),
            new("skip.forward.long", "Long skip forward", "Playback", Skip("controls/long-skip", 300, +1), K(VirtualKey.Right, Ctrl)),
            new("forward10", "Forward 10 seconds", "Playback", Seconds(10)),
            new("backward10", "Backward 10 seconds", "Playback", Seconds(-10)),
            new("forward15", "Forward 15 seconds", "Playback", Seconds(15)),
            new("backward15", "Backward 15 seconds", "Playback", Seconds(-15)),
            new("replay", "Replay", "Playback", () =>
            {
                if (_engine.State is PlaybackState.Ended or PlaybackState.Idle) { _engine.PlayPause(); return; }
                _engine.SeekTo(0);
                if (_engine.State == PlaybackState.Paused) _engine.PlayPause();
            }),
            new("shuffle", "Shuffle", "Playback", ToggleShuffle),

            new("volume.up", "Volume up", "Audio", () => ChangeVolume(0.05), K(VirtualKey.Up)),
            new("volume.down", "Volume down", "Audio", () => ChangeVolume(-0.05), K(VirtualKey.Down)),
            new("mute", "Mute", "Audio", ToggleMute, K(VirtualKey.M)),
            new("audio-track", "Cycle audio track", "Audio", () => CycleTrack(subtitles: false), K(VirtualKey.B)),

            new("subtitle-track", "Cycle subtitle track", "Subtitles", () => CycleTrack(subtitles: true), K(VirtualKey.V)),

            new("open.file", "Open file(s)", "Open Media", () => _ = PickAndPlayAsync(), K(VirtualKey.O, Ctrl)),
            new("open.folder", "Open folder", "Open Media", () => _ = OpenFolderAsync(), K(VirtualKey.F, Ctrl)),
            new("open.network", "Open network stream", "Open Media", () => OpenNetwork_Click(this, new RoutedEventArgs()), K(VirtualKey.N, Ctrl)),
            new("open.disc", "Open disc", "Open Media", () => _ = OpenDiscAsync(), K(VirtualKey.D, Ctrl)),
            new("open.capture", "Open capture device", "Open Media", () => Play("dshow://"), K(VirtualKey.C, Ctrl)),

            new("queue", "Show / hide queue", "Interface", () => TogglePanel(PanelKind.Queue, "queue"), K(VirtualKey.Q)),
            new("sidebar", "Show / hide sidebar", "Interface", () => SidebarToggle_Click(this, new RoutedEventArgs()), K(VirtualKey.L)),
            new("snapshot", "Take a snapshot", "Interface", () => _ = SnapshotAsync(), K(VirtualKey.S, Shift)),
            new("pip", "Picture in picture", "Interface", TogglePictureInPicture),
            new("home", "Go home", "Interface", () => { ShowSection(Section.Home); SetMode(Mode.Library); }),
            new("settings", "Settings", "Interface", () => ShowSettings(), K(VirtualKey.P, Ctrl)),
            new("about", "About VLC", "Interface", () => About_Click(this, new RoutedEventArgs()), K(VirtualKey.F1, Shift)),
            new("quit", "Quit", "Interface", Close, K(VirtualKey.Q, Ctrl)),
        ];
    }
}
