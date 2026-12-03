using Microsoft.UI.Xaml;
using VlcAlHulm.Controls;
using Windows.Storage.Pickers;

namespace VlcAlHulm;

/// <summary>The library toolbar's "More" menu (Figma "folder context menu" 2139:8935).</summary>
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
}
