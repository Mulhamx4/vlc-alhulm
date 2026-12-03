using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using VlcAlHulm.Controls;
using VlcAlHulm.Engine;
using Windows.Storage.Pickers;

namespace VlcAlHulm;

/// <summary>The ··· menu of the title bar and the right-click menu of the video.</summary>
public sealed partial class MainWindow
{
    private const string NotInThisVlc = "Not available with this version of VLC";
    private bool _uiHidden;

    // ───────────────────────────── ··· menu (Figma "menu") ─────────────────────────────

    private void MoreButton_Click(object sender, RoutedEventArgs e) =>
        MenuSheet.ShowAt(Root, MoreButton, MainMenu(), 375);

    private List<MenuEntry> MainMenu() =>
    [
        .. OpenEntries(),
        new("Convert", "swap", "Ctrl + R", Enabled: false, Tooltip: "Not available yet"),
        new("Open Recent", "recent", Submenu: RecentMenu),
        MenuEntry.Separator,
        new("Profile (Default)", "profile", Submenu: () => [new("Default", Checked: true)]),
        new("Keyboard Shortcuts", "hotkeys", Invoke: () => _ = ShowShortcutsAsync()),
        new("Customize Player", "paint", Invoke: () => ShowSettings("interface")),
        new("Settings", "settings", "Ctrl + P", () => ShowSettings()),
        new("About VLC", "info", "Shift + F1", () => About_Click(this, new RoutedEventArgs())),
    ];

    private List<MenuEntry> OpenEntries() =>
    [
        new("Open File(s)", "file", "Ctrl + O", () => _ = PickAndPlayAsync()),
        new("Open Folder", "folder", "Ctrl + F", () => _ = OpenFolderAsync()),
        new("Open Network Stream", "streaming", "Ctrl + N", () => OpenNetwork_Click(this, new RoutedEventArgs())),
        new("Open Disc", "disc", "Ctrl + D", () => _ = OpenDiscAsync()),
        new("Open Capture Device", "capture-device", "Ctrl + C", () => Play("dshow://")),
    ];

    private List<MenuEntry> RecentMenu()
    {
        var items = _recent.Items.Take(10)
            .Select(path => new MenuEntry(DisplayName(path), Invoke: () => Play(path, File.Exists(path) ? QueueOf(path) : null)))
            .ToList();
        if (items.Count == 0) return [new("No recent media", Enabled: false)];
        items.Add(MenuEntry.Separator);
        items.Add(new("Clear Recent", Invoke: () =>
        {
            _recent.Clear();
            _progress.Clear();
            if (_section is Section.Home or Section.Recent) ShowSection(_section); else ApplyFilter();
        }));
        return items;
    }

    private static string DisplayName(string source) =>
        Uri.TryCreate(source, UriKind.Absolute, out var uri) && !uri.IsFile ? source : Path.GetFileName(source);

    // ───────────────────────────── Right-click menu (Figma "right-click menu") ─────────────────────────────

    private void Video_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if (_engine.CurrentSource is null) return;
        e.Handled = true;
        MenuSheet.ShowAt(Root, VideoHost, ContextMenu(), 292, e.GetPosition(VideoHost));
    }

    private List<MenuEntry> ContextMenu()
    {
        var playing = _engine.State == PlaybackState.Playing;
        return
        [
            new(playing ? "Pause" : "Play", playing ? "pause" : "playback", "Space", _engine.PlayPause),
            new("Stop", "stop", "S", _engine.Stop),
            new("Previous Item", "previous", "P", () => PlayNeighbour(-1)),
            new("Next Item", "next", "N", () => PlayNeighbour(+1)),
            new("Record", "record", "R", Enabled: false, Tooltip: NotInThisVlc),
            MenuEntry.Separator,
            new(_uiHidden ? "Show UI" : "Hide UI", "ui", "Ctrl + \\", ToggleHideUi),
            MenuEntry.Separator,
            new("Playback", "playback", Submenu: PlaybackMenu),
            new("Video", "video", Submenu: VideoMenu),
            new("Audio", "audio", Submenu: AudioMenu),
            new("Subtitle", "subtitles", Submenu: SubtitleMenu),
            MenuEntry.Separator,
            new("More Settings", "settings", Submenu: () =>
            [
                new("Playback", Invoke: () => ShowPanel(PanelKind.Settings, "playback")),
                new("Video", Invoke: () => ShowPanel(PanelKind.Settings, "video")),
                new("Audio", Invoke: () => ShowPanel(PanelKind.Settings, "audio")),
                new("Subtitles", Invoke: () => ShowPanel(PanelKind.Settings, "subtitles")),
                MenuEntry.Separator,
                new("Advanced Settings", Shortcut: "Ctrl + P", Invoke: () => ShowSettings()),
            ]),
            new("Playlist", "playlist", Submenu: () =>
            [
                new("Queue", Invoke: () => ShowPanel(PanelKind.Queue, "queue")),
                new("Bookmarks", Invoke: () => ShowPanel(PanelKind.Queue, "bookmarks")),
                new("Chapters", Invoke: () => ShowPanel(PanelKind.Queue, "chapters")),
                MenuEntry.Separator,
                new("Shuffle", Checked: _shuffle, Invoke: () => { _shuffle = !_shuffle; if (_panelKind == PanelKind.Queue) _panel?.Refresh(); }),
            ]),
            new("Open Media", "file", Submenu: OpenEntries),
            new("Quit VLC", "quit", "Ctrl + Q", Close),
        ];
    }

    private List<MenuEntry> PlaybackMenu()
    {
        var rate = _engine.Rate;
        var repeat = _settings.String("playback/repeat");
        var menu = new List<MenuEntry>();
        foreach (var speed in new[] { 0.25, 0.5, 0.75, 1, 1.25, 1.5, 1.75, 2 })
        {
            menu.Add(new($"{speed:0.##}x", Checked: Math.Abs(rate - speed) < 0.01, Invoke: () => _engine.Rate = speed));
        }
        menu.Add(MenuEntry.Separator);
        foreach (var option in _settings.Row("playback/repeat")?.Options ?? ["Off", "Current item", "All"])
        {
            menu.Add(new($"Repeat: {option}", Checked: option == repeat, Invoke: () => _settings.Set("playback/repeat", option)));
        }
        return menu;
    }

    private List<MenuEntry> VideoMenu() =>
    [
        new(_fullscreen ? "Leave Full Screen" : "Full Screen", Shortcut: "F", Invoke: () => SetFullscreen(!_fullscreen)),
        MenuEntry.Separator,
        new("Video Track", Submenu: () => TrackEntries(_engine.VideoTracks, _engine.VideoTrack, _engine.SetVideoTrack)),
        new("Aspect Ratio", Submenu: () => OptionEntries("video/aspect-ratio")),
        new("Zoom", Submenu: () => OptionEntries("video/zoom")),
        new("Crop", Submenu: () => OptionEntries("video/crop")),
    ];

    private List<MenuEntry> AudioMenu()
    {
        var menu = TrackEntries(_engine.AudioTracks, _engine.AudioTrack, _engine.SetAudioTrack);
        menu.Add(MenuEntry.Separator);
        menu.Add(new("Mute", Shortcut: "M", Checked: _engine.Mute, Invoke: ToggleMute));
        menu.Add(new("Audio Device", Submenu: () =>
        {
            var current = _engine.AudioDevice;
            return _engine.AudioDevices
                .Select(d => new MenuEntry(d.Name, Checked: d.Key == current, Invoke: () => _engine.SetAudioDevice(d.Key)))
                .ToList();
        }));
        return menu;
    }

    private List<MenuEntry> SubtitleMenu()
    {
        var menu = TrackEntries(_engine.SubtitleTracks, _engine.SubtitleTrack, _engine.SetSubtitleTrack);
        menu.Add(MenuEntry.Separator);
        menu.Add(new("Add Subtitle File…", Invoke: () => _ = AddSubtitleAsync()));
        return menu;
    }

    /// <summary>Embedded tracks with the chosen one ticked; libvlc's "Disable" reads "None".</summary>
    private static List<MenuEntry> TrackEntries(IReadOnlyList<MediaTrack> tracks, int current, Action<int> pick)
    {
        if (tracks.Count == 0) return [new("No tracks", Enabled: false)];
        return tracks
            .Select(t => new MenuEntry(t.Name == "Disable" ? "None" : t.Name, Checked: t.Id == current, Invoke: () => pick(t.Id)))
            .ToList();
    }

    /// <summary>The choices of a Settings › Video dropdown; picking one stores it, and the store applies it.</summary>
    private List<MenuEntry> OptionEntries(string id)
    {
        var value = _settings.String(id);
        return (_settings.Row(id)?.Options ?? [])
            .Select(option => new MenuEntry(option, Checked: option == value, Invoke: () => _settings.Set(id, option)))
            .ToList();
    }

    // ───────────────────────────── Actions ─────────────────────────────

    /// <summary>"Hide UI": the video alone, without the bar and the sidebar, until shown again (Ctrl + \ or Esc).</summary>
    private void ToggleHideUi()
    {
        _uiHidden = !_uiHidden;
        SetMode(_mode);
    }

    private async Task OpenFolderAsync()
    {
        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.VideosLibrary };
        picker.FileTypeFilter.Add("*");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        if (await picker.PickSingleFolderAsync() is not { } folder) return;
        var files = Directory.EnumerateFiles(folder.Path)
            .Where(Library.Library.IsPlayable)
            .OrderBy(p => Path.GetFileName(p), StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        if (files.Count == 0) await ShowMessageAsync("Open Folder", $"There is nothing VLC can play in \"{folder.Name}\".");
        else Play(files[0], files);
    }

    /// <summary>The first disc drive with a disc: Blu-ray, DVD or audio CD, by what is on it.</summary>
    private async Task OpenDiscAsync()
    {
        var drive = DriveInfo.GetDrives().FirstOrDefault(d => d.DriveType == DriveType.CDRom && d.IsReady);
        if (drive is null)
        {
            await ShowMessageAsync("Open Disc", "There is no disc in a disc drive.");
            return;
        }
        var root = drive.RootDirectory.FullName;
        var path = root.Replace('\\', '/');
        var scheme = Directory.Exists(Path.Combine(root, "BDMV")) ? "bluray"
                   : Directory.Exists(Path.Combine(root, "VIDEO_TS")) ? "dvd"
                   : "cdda";
        Play($"{scheme}:///{path}");
    }
}
