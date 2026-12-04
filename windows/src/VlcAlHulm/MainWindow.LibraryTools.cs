using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using VlcAlHulm.Controls;
using VlcAlHulm.Library;
using Windows.Storage;
using Windows.Storage.Pickers;

namespace VlcAlHulm;

/// <summary>
/// The library toolbar: "View Options" (Figma 858:3290), "Sorting Options" (856:2215) and the "More" menu
/// ("folder context menu" 2139:8935).
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>In a library folder: the folder menu; in an open playlist: the playlist's menu.</summary>
    private void More_Click(object sender, RoutedEventArgs e)
    {
        var button = (FrameworkElement)sender;
        if (_section is Section.Videos or Section.Music && Directory.Exists(_folder))
        {
            MenuSheet.ShowAt(Root, button, LocationMenu(_folder), 265, accentIcons: true);
        }
        else if (OpenPlaylist is { } playlist)
        {
            MenuSheet.ShowAt(Root, button, PlaylistMenu(playlist), 265, accentIcons: true);
        }
    }

    private List<MenuEntry> LocationMenu(string folder) =>
    [
        new("Add File", "add", Invoke: () => _ = AddToFolderAsync(folder, folders: false)),
        new("Add Folder", "folder", Invoke: () => _ = AddToFolderAsync(folder, folders: true)),
        new("Edit Subtitle Tracks", "subtitles", Invoke: () => _ = EditTracksAsync(false, folder)),
        new("Edit Audio Tracks", "audio", Invoke: () => _ = EditTracksAsync(true, folder)),
        new("Resync", "refresh", Invoke: () => Resync(folder)),
        new("Info", "info", Invoke: () => _ = ShowFolderInfoAsync(folder)),
    ];

    /// <summary>
    /// Copies the picked files (or one folder) into the library folder. Nothing is overwritten:
    /// a name that is taken gets " (2)", " (3)" … as File Explorer does.
    /// </summary>
    private async Task AddToFolderAsync(string folder, bool folders)
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        List<string> sources;
        if (folders)
        {
            var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.ComputerFolder };
            picker.FileTypeFilter.Add("*");
            WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
            if (await picker.PickSingleFolderAsync() is not { } picked) return;
            sources = [picked.Path];
        }
        else
        {
            var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.ComputerFolder };
            picker.FileTypeFilter.Add("*");
            WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
            var picked = await picker.PickMultipleFilesAsync();
            if (picked.Count == 0) return;
            sources = picked.Select(f => f.Path).ToList();
        }
        if (folders && (string.Equals(sources[0], folder, StringComparison.OrdinalIgnoreCase)
            || folder.StartsWith(sources[0].TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)))
        {
            await ShowMessageAsync("Add Folder", "A folder can't be copied into itself.");
            return;
        }
        try
        {
            await Task.Run(() =>
            {
                foreach (var source in sources)
                {
                    if (folders) CopyFolder(source, FreeName(Path.Combine(folder, Path.GetFileName(source.TrimEnd('\\')))));
                    else File.Copy(source, FreeName(Path.Combine(folder, Path.GetFileName(source))));
                }
            });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await ShowMessageAsync(folders ? "Add Folder" : "Add File", $"Copying stopped: {e.Message}");
        }
        if (string.Equals(_folder, folder, StringComparison.OrdinalIgnoreCase)) Resync(folder);
    }

    private static void CopyFolder(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.EnumerateFiles(source)) File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
        foreach (var dir in Directory.EnumerateDirectories(source)) CopyFolder(dir, Path.Combine(target, Path.GetFileName(dir)));
    }

    /// <summary>"Movie.mp4", or "Movie (2).mp4" … when that name is taken.</summary>
    private static string FreeName(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path)) return path;
        var dir = Path.GetDirectoryName(path)!;
        var isDir = Directory.Exists(path);
        var stem = isDir ? Path.GetFileName(path) : Path.GetFileNameWithoutExtension(path);
        var ext = isDir ? "" : Path.GetExtension(path);
        for (var i = 2; ; i++)
        {
            var candidate = Path.Combine(dir, $"{stem} ({i}){ext}");
            if (!File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
        }
    }

    /// <summary>Reads the folder again and drops its cached pictures (files changed outside the app).</summary>
    private void Resync(string folder)
    {
        foreach (var key in _thumbnails.Keys.Where(k => k.StartsWith(folder, StringComparison.OrdinalIgnoreCase)).ToList()) _thumbnails.Remove(key);
        if (string.Equals(_folder, folder, StringComparison.OrdinalIgnoreCase)) NavigateTo(folder, record: false);
    }

    private async Task ShowFolderInfoAsync(string folder)
    {
        var (videos, music, bytes) = await Task.Run(() =>
        {
            int v = 0, m = 0;
            long size = 0;
            foreach (var file in Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
            {
                if (Library.Library.IsVideo(file)) v++;
                else if (Library.Library.IsPlayable(file)) m++;
                else continue;
                try { size += new FileInfo(file).Length; } catch (IOException) { }
            }
            return (v, m, size);
        });
        var info = new DirectoryInfo(folder);
        await ShowMessageAsync(info.Name.Length > 0 ? info.Name : folder, string.Join('\n',
            $"Location: {folder}",
            $"Videos: {videos}",
            $"Audio: {music}",
            $"Media size: {FormatSize(bytes)}",
            $"Modified: {info.LastWriteTime:g}"));
    }

    // ───────────────────────────── View ─────────────────────────────

    private bool GridView => _settings.String("library/view") == "Grid View";

    private void View_Click(object sender, RoutedEventArgs e) => MenuSheet.ShowAt(Root, (FrameworkElement)sender,
    [
        new("Grid View", "view.grid", Checked: GridView, Invoke: () => SetView("Grid View")),
        new("List View", "view.list", Checked: !GridView, Invoke: () => SetView("List View")),
    ], 265);

    private void SetView(string view)
    {
        _settings.Set("library/view", view);
        ApplyView();
    }

    /// <summary>
    /// List View: 406px rows with a 32px picture; Grid View: 272x189 cards with a 252x142 picture.
    /// The view button shows the current view (plan 1, note 16).
    /// </summary>
    private void ApplyView()
    {
        var grid = GridView;
        ViewIcon.Glyph = grid ? "view.grid" : "view.list";
        MediaGrid.Layout = (Layout)MediaGrid.Resources[grid ? "GridLayout" : "ListLayout"];
        MediaGrid.ItemTemplate = (DataTemplate)MediaGrid.Resources[grid ? "GridItem" : "ListItem"];
    }

    // ───────────────────────────── Sorting ─────────────────────────────

    /// <summary>Tags read from music files for the Artist / Album / Track / Disc orders.</summary>
    private readonly record struct MusicTags(string Artist, string Album, uint Track, uint Disc);

    private readonly Dictionary<string, MusicTags> _tags = new(StringComparer.OrdinalIgnoreCase);
    private bool _loadingTags;

    private static readonly string[] VideoSorts =
        ["Unwatched First", "Watched First", "Newest First", "Oldest First", "Title A-Z", "Title Z-A", "URI Ascending", "URI Descending"];

    private static readonly string[] MusicSorts =
    [
        "Unwatched First", "Watched First", "Newest First", "Oldest First", "Title A-Z", "Title Z-A",
        "Artist A-Z", "Artist Z-A", "Album A-Z", "Album Z-A", "Track Number Ascending", "Track Number Descending",
        "URI Ascending", "URI Descending", "Disc Number Ascending", "Disc Number Descending",
    ];

    /// <summary>The chosen order, kept in settings.json; a music-only order falls back to Title in Videos.</summary>
    private string SortOrder
    {
        get
        {
            var sort = _settings.String("library/sort");
            return (_section == Section.Music ? MusicSorts : VideoSorts).Contains(sort) ? sort : "Title A-Z";
        }
    }

    private void Sort_Click(object sender, RoutedEventArgs e)
    {
        var current = SortOrder;
        MenuSheet.ShowAt(Root, (FrameworkElement)sender,
            (_section == Section.Music ? MusicSorts : VideoSorts)
                .Select(s => new MenuEntry(s, Checked: s == current, Invoke: () => SetSortOrder(s)))
                .ToList(), 265);
    }

    private void SetSortOrder(string sort)
    {
        _settings.Set("library/sort", sort);
        ApplyFilter();
    }

    /// <summary>Folders first, then the files in the chosen order (the name breaks ties).</summary>
    private IEnumerable<MediaEntry> Sorted(IEnumerable<MediaEntry> items)
    {
        var sort = SortOrder;
        var byName = StringComparer.CurrentCultureIgnoreCase;
        var folders = items.OrderBy(e => !e.IsFolder);
        IOrderedEnumerable<MediaEntry> sorted = sort switch
        {
            "Unwatched First" => folders.ThenBy(e => !e.IsFolder && _recent.Contains(e.Path)),
            "Watched First" => folders.ThenBy(e => e.IsFolder || !_recent.Contains(e.Path)),
            "Newest First" => folders.ThenByDescending(e => Modified(e)),
            "Oldest First" => folders.ThenBy(e => Modified(e)),
            "Title Z-A" => folders.ThenByDescending(e => e.Name, byName),
            "Artist A-Z" => folders.ThenBy(e => Tag(e).Artist.Length == 0).ThenBy(e => Tag(e).Artist, byName),
            "Artist Z-A" => folders.ThenBy(e => Tag(e).Artist.Length == 0).ThenByDescending(e => Tag(e).Artist, byName),
            "Album A-Z" => folders.ThenBy(e => Tag(e).Album.Length == 0).ThenBy(e => Tag(e).Album, byName),
            "Album Z-A" => folders.ThenBy(e => Tag(e).Album.Length == 0).ThenByDescending(e => Tag(e).Album, byName),
            "Track Number Ascending" => folders.ThenBy(e => Tag(e).Track == 0).ThenBy(e => Tag(e).Track),
            "Track Number Descending" => folders.ThenBy(e => Tag(e).Track == 0).ThenByDescending(e => Tag(e).Track),
            "Disc Number Ascending" => folders.ThenBy(e => Tag(e).Disc == 0).ThenBy(e => Tag(e).Disc).ThenBy(e => Tag(e).Track),
            "Disc Number Descending" => folders.ThenBy(e => Tag(e).Disc == 0).ThenByDescending(e => Tag(e).Disc).ThenBy(e => Tag(e).Track),
            "URI Ascending" => folders.ThenBy(e => e.Path, StringComparer.OrdinalIgnoreCase),
            "URI Descending" => folders.ThenByDescending(e => e.Path, StringComparer.OrdinalIgnoreCase),
            _ => folders,
        };
        return sort == "Title Z-A" ? sorted : sorted.ThenBy(e => e.Name, byName);
    }

    private static DateTime Modified(MediaEntry entry) =>
        entry.IsFolder ? Directory.GetLastWriteTime(entry.Path) : File.GetLastWriteTime(entry.Path);

    private MusicTags Tag(MediaEntry entry) => _tags.TryGetValue(entry.Path, out var tags) ? tags : default;

    /// <summary>Reads the tags of the shown music files that aren't known yet, then sorts again.</summary>
    private async Task LoadTagsAsync()
    {
        var missing = _entries.Where(e => !e.IsFolder && !_tags.ContainsKey(e.Path) && File.Exists(e.Path)).ToList();
        if (missing.Count == 0 || _loadingTags) return;
        _loadingTags = true;
        foreach (var entry in missing)
        {
            var tags = new MusicTags("", "", 0, 0);
            try
            {
                var file = await StorageFile.GetFileFromPathAsync(entry.Path);
                var music = await file.Properties.GetMusicPropertiesAsync();
                var extra = await file.Properties.RetrievePropertiesAsync(["System.Music.PartOfSet"]);
                var disc = extra.TryGetValue("System.Music.PartOfSet", out var set) && set is string part
                    && uint.TryParse(part.Split('/')[0], out var d) ? d : 0;
                var artist = music.Artist.Length > 0 ? music.Artist : music.AlbumArtist;
                tags = new MusicTags(artist ?? "", music.Album ?? "", music.TrackNumber, disc);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or ArgumentException)
            {
                // Untagged or unreadable: sorted after the tagged files.
            }
            _tags[entry.Path] = tags;
        }
        _loadingTags = false;
        ApplyFilter();
    }
}
