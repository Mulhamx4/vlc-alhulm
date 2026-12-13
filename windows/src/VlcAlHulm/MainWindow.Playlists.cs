using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using VlcAlHulm.Controls;
using VlcAlHulm.Library;
using VlcAlHulm.Motion;
using VlcAlHulm.Settings;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;
using Path = System.IO.Path;

namespace VlcAlHulm;

/// <summary>The Playlists section, the "New Playlist" dialog, and the menus of library rows.</summary>
public sealed partial class MainWindow
{
    private const string PlaylistsRoot = "vlc-playlists:";
    private readonly PlaylistStore _playlists = new();
    private TaskCompletionSource<bool>? _dialogResult;

    /// <summary>Dialogs under the one on top (a message over the dialog that raised it); each comes back when the top one closes.</summary>
    private readonly Stack<(UIElement Dialog, TaskCompletionSource<bool> Result)> _dialogsBelow = new();

    // ───────────────────────────── Section ─────────────────────────────

    /// <summary>
    /// The Playlists list ("Create playlist" first, then the playlists) or one playlist's files.
    /// Called by NavigateTo for the vlc-playlists: / vlc-playlist:Name locations, so back and forward work.
    /// </summary>
    private void ShowPlaylistLocation(string location)
    {
        _folder = location;
        if (location.StartsWith(Glyphs.PlaylistPrefix, StringComparison.Ordinal)
            && _playlists.Find(location[Glyphs.PlaylistPrefix.Length..]) is { } playlist)
        {
            _entries = playlist.Items.Select(p => new MediaEntry(p, DisplayName(p), false)).ToList();
            SetCrumbs([("Playlists", PlaylistsRoot), (playlist.Name, location)]);
            ApplyFilter("This playlist is empty. Right-click a file anywhere in the library to add it.");
            return;
        }
        _folder = PlaylistsRoot;
        _entries =
        [
            new MediaEntry(Glyphs.CreatePlaylist, "Create playlist", false),
            .. _playlists.Items.Select(p => new MediaEntry(Glyphs.PlaylistPrefix + p.Name, p.Name, false)),
        ];
        SetCrumbs([("Playlists", PlaylistsRoot)]);
        ApplyFilter();
    }

    private Playlist? OpenPlaylist =>
        _folder.StartsWith(Glyphs.PlaylistPrefix, StringComparison.Ordinal) ? _playlists.Find(_folder[Glyphs.PlaylistPrefix.Length..]) : null;

    private void RefreshPlaylists()
    {
        if (_section == Section.Playlists) ShowPlaylistLocation(_folder);
    }

    // ───────────────────────────── Dialog host ─────────────────────────────

    /// <summary>
    /// Shows a dialog over the dimmed window; true when its action was chosen. A dialog opened while
    /// another is up goes on top of it, and the one below returns when it closes.
    /// </summary>
    private Task<bool> ShowDialogAsync(DialogFrame dialog)
    {
        if (DialogHost.Child is UIElement open && _dialogResult is { } openResult) _dialogsBelow.Push((open, openResult));
        var result = _dialogResult = new TaskCompletionSource<bool>();
        dialog.Done += (_, ok) =>
        {
            if (!ReferenceEquals(DialogHost.Child, dialog)) return;
            CloseTopDialog();
            result.TrySetResult(ok);
        };
        _dialogExit?.Stop();
        _dialogExit = null;
        var first = DialogOverlay.Visibility != Visibility.Visible;
        DialogHost.Child = dialog;
        DialogOverlay.Visibility = Visibility.Visible;
        DialogOverlay.IsHitTestVisible = true;
        // Plan 4, U3/U4: the dimmed window fades in, the dialog fades in from 96 %.
        var board = new Storyboard();
        if (first) MotionTokens.Add(board, DialogOverlay, "Opacity", 0, 1, MotionTokens.Normal, entering: true);
        else DialogOverlay.Opacity = 1;
        DialogHost.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);
        DialogHost.RenderTransform = new ScaleTransform();
        MotionTokens.Add(board, DialogHost, "Opacity", 0, 1, MotionTokens.Normal, entering: true);
        MotionTokens.Add(board, DialogHost, "(UIElement.RenderTransform).(ScaleTransform.ScaleX)", 0.96, 1, MotionTokens.Normal, entering: true);
        MotionTokens.Add(board, DialogHost, "(UIElement.RenderTransform).(ScaleTransform.ScaleY)", 0.96, 1, MotionTokens.Normal, entering: true);
        board.Begin();
        return result.Task;
    }

    private Storyboard? _dialogExit; // the last dialog fading out

    private void CloseTopDialog()
    {
        if (_dialogsBelow.TryPop(out var below))
        {
            DialogHost.Child = below.Dialog;
            _dialogResult = below.Result;
            (below.Dialog as DialogFrame)?.FocusFirst();
            return;
        }
        _dialogResult = null;
        Root.Focus(FocusState.Programmatic);
        // The last one fades out with the dimming (clicks pass through meanwhile), then the overlay goes.
        DialogOverlay.IsHitTestVisible = false;
        var board = _dialogExit = new Storyboard();
        MotionTokens.Add(board, DialogOverlay, "Opacity", 1, 0, MotionTokens.Fast, entering: false);
        board.Completed += (_, _) =>
        {
            if (!ReferenceEquals(_dialogExit, board)) return;
            _dialogExit = null;
            DialogOverlay.Visibility = Visibility.Collapsed;
            DialogOverlay.Opacity = 1;
            DialogHost.Child = null;
        };
        board.Begin();
    }

    private void DialogOverlay_Tapped(object sender, TappedRoutedEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, DialogOverlay)) CancelDialog();
    }

    private void CancelDialog()
    {
        var result = _dialogResult;
        CloseTopDialog();
        result?.TrySetResult(false);
    }

    // ───────────────────────────── New Playlist (Figma "new playlist") ─────────────────────────────

    private async Task<Playlist?> NewPlaylistAsync(IEnumerable<string>? files = null)
    {
        var chosen = new List<string>(files ?? []);
        string? thumbnail = null;

        var name = Ui.Field(Root, "", "e.g., Favorite Videos");
        name.Height = 37;

        // 112x112 picture box with a + in a 30px #161616 square.
        var pictureBox = new Grid();
        var picture = new Button
        {
            Style = Ui.S("PlainButton"), Width = 112, Height = 112, CornerRadius = new CornerRadius(6),
            Background = Ui.B(Root, "BG.B2"), BorderBrush = Ui.B(Root, "BG.A4"), BorderThickness = new Thickness(2),
            Content = pictureBox,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(picture, "Choose a picture");
        void ShowPicture()
        {
            pictureBox.Children.Clear();
            if (thumbnail is not null)
            {
                pictureBox.Children.Add(new Image { Source = new BitmapImage(new Uri(thumbnail)), Stretch = Stretch.UniformToFill });
            }
            else
            {
                pictureBox.Children.Add(PlusSquare(30, 30));
            }
        }
        ShowPicture();
        picture.Click += async (_, _) =>
        {
            var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.PicturesLibrary };
            foreach (var type in new[] { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp" }) picker.FileTypeFilter.Add(type);
            WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
            if (await picker.PickSingleFileAsync() is { } file) { thumbnail = file.Path; ShowPicture(); }
        };

        var details = new Grid { ColumnSpacing = 20 };
        details.ColumnDefinitions.Add(new ColumnDefinition());
        details.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var left = new StackPanel { Spacing = 20 };
        left.Children.Add(DialogFrame.Heading(Root, "Playlist Details", "The playlist will be saved and displayed with this title and thumbnail."));
        left.Children.Add(name);
        details.Children.Add(left);
        Grid.SetColumn(picture, 1);
        picture.VerticalAlignment = VerticalAlignment.Bottom;
        details.Children.Add(picture);

        // The drop box: #090909, 2px dashed #2D2D2D, radius 6.
        var dropText = Ui.Text(Root, "", "FG.A4");
        dropText.HorizontalAlignment = HorizontalAlignment.Center;
        dropText.TextAlignment = TextAlignment.Center;
        dropText.TextWrapping = TextWrapping.Wrap;
        dropText.TextTrimming = TextTrimming.None;
        void ShowFiles()
        {
            dropText.Text = chosen.Count == 0
                ? "Drag files into the box or click here to select files."
                : chosen.Count == 1 ? Path.GetFileName(chosen[0]) : $"{chosen.Count} files: {string.Join(", ", chosen.Take(4).Select(Path.GetFileName))}{(chosen.Count > 4 ? " …" : "")}";
            dropText.Foreground = Ui.B(Root, chosen.Count == 0 ? "FG.A4" : "FG.A2");
        }
        ShowFiles();
        var dropContent = new StackPanel { Spacing = 20, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24, 0, 24, 0) };
        dropContent.Children.Add(dropText);
        dropContent.Children.Add(PlusSquare(84, 30));
        var dropZone = new Grid { Height = 186, AllowDrop = true, Background = Ui.B(Root, "BG.B2") };
        dropZone.Children.Add(new Rectangle
        {
            RadiusX = 6, RadiusY = 6, StrokeThickness = 2, StrokeDashArray = [2, 2],
            // #2D2D2D in the (dark-only) design; the light theme's divider on the light drop zone.
            Stroke = Theme.Current == ElementTheme.Light ? Ui.B(Root, "Divider.Bright")
                : new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0x2D, 0x2D, 0x2D)),
        });
        var dropButton = new Button
        {
            Style = Ui.S("PlainButton"), Content = dropContent,
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(dropButton, "Select files");
        dropButton.Click += async (_, _) =>
        {
            var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.VideosLibrary };
            picker.FileTypeFilter.Add("*");
            WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
            foreach (var file in await picker.PickMultipleFilesAsync())
            {
                if (!chosen.Contains(file.Path, StringComparer.OrdinalIgnoreCase)) chosen.Add(file.Path);
            }
            ShowFiles();
        };
        dropZone.Children.Add(dropButton);
        dropZone.DragOver += (_, e) =>
        {
            if (e.DataView.Contains(StandardDataFormats.StorageItems)) e.AcceptedOperation = DataPackageOperation.Copy;
            e.Handled = true;
        };
        dropZone.Drop += async (_, e) =>
        {
            e.Handled = true;
            if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
            foreach (var item in await e.DataView.GetStorageItemsAsync())
            {
                IEnumerable<string> paths = item is StorageFolder folder
                    ? Directory.EnumerateFiles(folder.Path).Where(Library.Library.IsPlayable).OrderBy(p => p, StringComparer.CurrentCultureIgnoreCase)
                    : new[] { item.Path };
                foreach (var path in paths)
                {
                    if (!chosen.Contains(path, StringComparer.OrdinalIgnoreCase)) chosen.Add(path);
                }
            }
            ShowFiles();
        };

        var body = new StackPanel { Spacing = 20 };
        body.Children.Add(details);
        body.Children.Add(new Border { Height = 1, Background = Ui.B(Root, "Divider.Dim") });
        body.Children.Add(DialogFrame.Heading(Root, "Select Files", "These files will be added to the playlist."));
        body.Children.Add(dropZone);

        var dialog = new DialogFrame(Root, "New Playlist", body, "Save", 713);
        dialog.PrimaryEnabled = false;
        name.TextChanged += (_, _) => dialog.PrimaryEnabled = name.Text.Trim().Length > 0;
        dialog.Loaded += (_, _) => name.Focus(FocusState.Programmatic);

        if (!await ShowDialogAsync(dialog) || name.Text.Trim().Length == 0) return null;
        var playlist = _playlists.Create(name.Text, thumbnail, chosen);
        RefreshPlaylists();
        return playlist;
    }

    /// <summary>The design's add button: a + in a #161616 box, radius 5.</summary>
    private Border PlusSquare(double width, double height) => new()
    {
        Width = width, Height = height, CornerRadius = new CornerRadius(5),
        Background = Ui.B(Root, "FG.B1"),
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        Child = new VIcon { Glyph = "add", Size = 24, Foreground = Ui.B(Root, "FG.A3") },
    };

    // ───────────────────────────── Row menus (Figma "file context menu", "playlist context menu") ─────────────────────────────

    private void MediaItem_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if (sender is not Button { Tag: MediaEntry entry } row || entry.Path == Glyphs.CreatePlaylist) return;
        e.Handled = true;
        List<MenuEntry> menu;
        if (entry.Path.StartsWith(Glyphs.PlaylistPrefix, StringComparison.Ordinal))
        {
            if (_playlists.Find(entry.Name) is not { } playlist) return;
            menu = PlaylistMenu(playlist);
        }
        else if (entry.IsFolder)
        {
            menu = FolderMenu(entry.Path);
        }
        else
        {
            menu = FileMenu(entry.Path);
        }
        MenuSheet.ShowAt(Root, row, menu, 265, e.GetPosition(row), accentIcons: true);
    }

    private List<MenuEntry> FileMenu(string path)
    {
        var isFile = File.Exists(path);
        var watched = _recent.Contains(path);
        var favorites = _playlists.Find("Favorites");
        var favorite = favorites?.Items.Contains(path, StringComparer.OrdinalIgnoreCase) == true;
        var menu = new List<MenuEntry>
        {
            new("Play", "playback", Invoke: () => Play(path, Shown.Where(x => !x.IsFolder && !x.Path.StartsWith("vlc-", StringComparison.Ordinal)).Select(x => x.Path).ToList())),
            new(watched ? "Mark as Unwatched" : "Mark as Watched", "watched", Invoke: () =>
            {
                if (watched) _recent.Remove(path); else _recent.Add(path);
                if (_section is Section.Home or Section.Recent) ShowSection(_section); else ApplyFilter();
            }),
            new(favorite ? "Remove from Favorites" : "Favorite", "heart", Invoke: () =>
            {
                var list = favorites ?? _playlists.Create("Favorites", null, []);
                if (favorite) _playlists.RemoveFile(list, path); else _playlists.AddFiles(list, [path]);
                RefreshPlaylists();
            }),
            new("Stream", "streaming", Enabled: false, Tooltip: "Not available yet"),
            new("Convert", "swap", Enabled: false, Tooltip: "Not available yet"),
            new("Add to Queue", "queue", Invoke: () => AddToQueue([path])),
            new("Add to Playlist", "playlist", Submenu: () => AddToPlaylistMenu([path])),
            new("Show in File Explorer", "folder", Enabled: isFile, Invoke: () =>
                System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{path}\"")),
            new("Go to Source", "arrow.right", Enabled: isFile, Invoke: () => GoToSource(path)),
            new("Add Subtitle Tracks", "subtitles", Enabled: isFile && Library.Library.IsVideo(path),
                Invoke: () => _ = EditTracksAsync(false, Path.GetDirectoryName(path)!, path)),
            new("Add Audio Tracks", "audio", Enabled: isFile && Library.Library.IsVideo(path),
                Invoke: () => _ = EditTracksAsync(true, Path.GetDirectoryName(path)!, path)),
            new("Properties & Metadata", "info", Invoke: () => _ = ShowPropertiesAsync(path)),
        };
        if (OpenPlaylist is { } open)
        {
            menu.Add(MenuEntry.Separator);
            menu.Add(new("Remove from Playlist", "remove", Invoke: () => { _playlists.RemoveFile(open, path); RefreshPlaylists(); }));
        }
        return menu;
    }

    private List<MenuEntry> FolderMenu(string folder)
    {
        List<string> Files() => Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder).Where(Library.Library.IsPlayable).OrderBy(p => Path.GetFileName(p), StringComparer.CurrentCultureIgnoreCase).ToList()
            : [];
        return
        [
            new("Play", "playback", Invoke: () => { if (Files() is [var first, ..] files) Play(first, files); }),
            new("Add to Queue", "queue", Invoke: () => AddToQueue(Files())),
            new("Add to Playlist", "playlist", Submenu: () => AddToPlaylistMenu(Files())),
            new("Edit Subtitle Tracks", "subtitles", Invoke: () => _ = EditTracksAsync(false, folder)),
            new("Edit Audio Tracks", "audio", Invoke: () => _ = EditTracksAsync(true, folder)),
            new("Show in File Explorer", "folder", Invoke: () => System.Diagnostics.Process.Start("explorer.exe", $"\"{folder}\"")),
        ];
    }

    private List<MenuEntry> PlaylistMenu(Playlist playlist) =>
    [
        new("Play", "playback", Enabled: playlist.Items.Count > 0, Invoke: () => Play(playlist.Items[0], [.. playlist.Items])),
        new("Shuffle", "shuffle.right", Enabled: playlist.Items.Count > 0, Invoke: () =>
        {
            var order = playlist.Items.OrderBy(_ => Random.Shared.Next()).ToList();
            Play(order[0], order);
        }),
        new("Export Playlist", "export", Enabled: playlist.Items.Count > 0, Invoke: () => _ = ExportPlaylistAsync(playlist)),
        new("Add to Queue", "queue", Enabled: playlist.Items.Count > 0, Invoke: () => AddToQueue(playlist.Items)),
        new("Rename", "pencil", Invoke: () => _ = RenamePlaylistAsync(playlist)),
        new("Delete", "remove", Invoke: () => _ = DeletePlaylistAsync(playlist)),
        new("Properties & Metadata", "info", Invoke: () => _ = ShowMessageAsync(playlist.Name,
            $"{playlist.Items.Count} item{(playlist.Items.Count == 1 ? "" : "s")}\nCreated {playlist.Created.ToLocalTime():g}")),
    ];

    private List<MenuEntry> AddToPlaylistMenu(IReadOnlyList<string> files)
    {
        var menu = _playlists.Items
            .Select(p => new MenuEntry(p.Name, Invoke: () => { _playlists.AddFiles(p, files); RefreshPlaylists(); }))
            .ToList();
        if (menu.Count > 0) menu.Add(MenuEntry.Separator);
        menu.Add(new("New Playlist…", Invoke: () => _ = NewPlaylistAsync(files)));
        return menu;
    }

    // ───────────────────────────── Actions ─────────────────────────────

    /// <summary>Appends to the play queue; starts playing when nothing is.</summary>
    private void AddToQueue(IReadOnlyList<string> files)
    {
        if (files.Count == 0) return;
        if (_engine.CurrentSource is null)
        {
            Play(files[0], [.. files]);
            return;
        }
        foreach (var file in files)
        {
            if (!_queue.Contains(file, StringComparer.OrdinalIgnoreCase)) _queue.Add(file);
        }
        if (_panelKind == PanelKind.Queue) _panel?.Refresh();
        ShowAvailability();
    }

    /// <summary>Shows the file's folder in the Videos or Music library.</summary>
    private void GoToSource(string path)
    {
        if (Path.GetDirectoryName(path) is not { } folder) return;
        var music = Glyphs.ForEntry(false, path) == "music";
        ShowSection(music ? Section.Music : Section.Videos);
        if (!string.Equals(folder, _folder, StringComparison.OrdinalIgnoreCase)) NavigateTo(folder);
        SetMode(Mode.Library);
    }

    private async Task ShowPropertiesAsync(string path)
    {
        if (!File.Exists(path))
        {
            await ShowMessageAsync(DisplayName(path), path);
            return;
        }
        var info = new FileInfo(path);
        var lines = new List<string>
        {
            $"Location: {info.DirectoryName}",
            $"Size: {FormatSize(info.Length)}",
            $"Modified: {info.LastWriteTime:g}",
        };
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(path);
            if (Glyphs.ForEntry(false, path) == "music")
            {
                var music = await file.Properties.GetMusicPropertiesAsync();
                if (music.Title.Length > 0) lines.Add($"Title: {music.Title}");
                if (music.Artist.Length > 0) lines.Add($"Artist: {music.Artist}");
                if (music.Album.Length > 0) lines.Add($"Album: {music.Album}");
                if (music.Duration > TimeSpan.Zero) lines.Add($"Duration: {music.Duration:hh\\:mm\\:ss}");
                if (music.Bitrate > 0) lines.Add($"Bitrate: {music.Bitrate / 1000} kbps");
            }
            else
            {
                var video = await file.Properties.GetVideoPropertiesAsync();
                if (video.Title.Length > 0) lines.Add($"Title: {video.Title}");
                if (video.Duration > TimeSpan.Zero) lines.Add($"Duration: {video.Duration:hh\\:mm\\:ss}");
                if (video.Width > 0) lines.Add($"Resolution: {video.Width} × {video.Height}");
                if (video.Bitrate > 0) lines.Add($"Bitrate: {video.Bitrate / 1000} kbps");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            // The shell has no properties for this file; the file system ones above are enough.
        }
        await ShowMessageAsync(info.Name, string.Join('\n', lines));
    }

    private static string FormatSize(long bytes) => bytes switch
    {
        >= 1L << 30 => $"{bytes / (double)(1L << 30):0.##} GB",
        >= 1L << 20 => $"{bytes / (double)(1L << 20):0.#} MB",
        >= 1L << 10 => $"{bytes / 1024d:0} KB",
        _ => $"{bytes} bytes",
    };

    private async Task ExportPlaylistAsync(Playlist playlist)
    {
        var picker = new FileSavePicker { SuggestedFileName = playlist.Name, SuggestedStartLocation = PickerLocationId.MusicLibrary };
        picker.FileTypeChoices.Add("M3U playlist", [".m3u8", ".m3u"]);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        if (await picker.PickSaveFileAsync() is not { } file) return;
        try
        {
            PlaylistStore.Export(playlist, file.Path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await ShowMessageAsync("Export Playlist", $"The playlist couldn't be saved: {e.Message}");
        }
    }

    private async Task RenamePlaylistAsync(Playlist playlist)
    {
        var box = Ui.Field(Root, playlist.Name);
        var body = new StackPanel { Spacing = 20 };
        body.Children.Add(DialogFrame.Heading(Root, "Playlist Name", "The playlist will be shown with this title."));
        body.Children.Add(box);
        var dialog = new DialogFrame(Root, "Rename Playlist", body, "Save", 560);
        box.TextChanged += (_, _) => dialog.PrimaryEnabled = box.Text.Trim().Length > 0;
        dialog.Loaded += (_, _) => { box.Focus(FocusState.Programmatic); box.SelectAll(); };
        if (!await ShowDialogAsync(dialog) || box.Text.Trim().Length == 0) return;
        var wasOpen = OpenPlaylist == playlist;
        _playlists.Rename(playlist, box.Text);
        if (wasOpen) _folder = Glyphs.PlaylistPrefix + playlist.Name;
        RefreshPlaylists();
    }

    private async Task DeletePlaylistAsync(Playlist playlist)
    {
        if (!await ConfirmAsync($"Delete \"{playlist.Name}\"?", "The playlist is removed. Its files stay where they are.", "Delete")) return;
        _playlists.Delete(playlist);
        if (_section == Section.Playlists) ShowPlaylistLocation(PlaylistsRoot);
    }
}
