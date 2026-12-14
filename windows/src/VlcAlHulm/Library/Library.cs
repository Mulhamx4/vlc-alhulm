namespace VlcAlHulm.Library;

public enum MediaKind { Video, Music }

/// <summary>One row in the library grid: a sub-folder or a playable file.</summary>
public sealed record MediaEntry(string Path, string Name, bool IsFolder);

/// <summary>What a folder holds at its top level (plan 1 note 21): shown on its row before it is opened.</summary>
public sealed record FolderSummary(int Folders, int Videos, int Songs)
{
    public bool Empty => Folders + Videos + Songs == 0;
    public bool HasMedia => Videos + Songs > 0;
}

/// <summary>Lists the user's Videos / Music folders for the library view.</summary>
public static class Library
{
    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".webm", ".flv", ".m4v", ".mpg", ".mpeg",
        ".ts", ".m2ts", ".mts", ".3gp", ".ogv", ".vob", ".divx", ".rm", ".rmvb", ".asf",
    };

    private static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".flac", ".m4a", ".aac", ".wav", ".ogg", ".opus", ".wma", ".alac", ".aiff", ".ape", ".mka",
    };

    /// <summary>The media folder chosen during onboarding (setting "library/video-folder"); empty means Videos.</summary>
    public static string VideoFolder { get; set; } = "";

    public static string Root(MediaKind kind) =>
        kind == MediaKind.Video && VideoFolder.Length > 0 && Directory.Exists(VideoFolder) ? VideoFolder
        : Environment.GetFolderPath(kind == MediaKind.Music ? Environment.SpecialFolder.MyMusic : Environment.SpecialFolder.MyVideos);

    /// <summary>Counts the folder's own sub-folders, videos and songs, hidden and system entries left out;
    /// null when it can't be read.</summary>
    public static FolderSummary? Summarize(string folder)
    {
        try
        {
            var options = new EnumerationOptions { AttributesToSkip = FileAttributes.Hidden | FileAttributes.System, IgnoreInaccessible = true };
            int folders = 0, videos = 0, songs = 0;
            foreach (var item in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", options))
            {
                if (item is DirectoryInfo) folders++;
                else if (VideoExtensions.Contains(item.Extension)) videos++;
                else if (AudioExtensions.Contains(item.Extension)) songs++;
            }
            return new FolderSummary(folders, videos, songs);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Log.Debug("library", $"The folder {Log.Name(folder)} could not be read: {e.Message}");
            return null;
        }
    }

    public static bool IsVideo(string path) => VideoExtensions.Contains(Path.GetExtension(path));

    public static bool IsPlayable(string path) =>
        VideoExtensions.Contains(Path.GetExtension(path)) || AudioExtensions.Contains(Path.GetExtension(path));

    public static IReadOnlyList<MediaEntry> List(string folder, MediaKind kind)
    {
        var wanted = kind == MediaKind.Music ? AudioExtensions : VideoExtensions;
        try
        {
            var dir = new DirectoryInfo(folder);
            var folders = dir.EnumerateDirectories()
                .Where(d => !d.Attributes.HasFlag(FileAttributes.Hidden))
                .OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(d => new MediaEntry(d.FullName, d.Name, true));
            var files = dir.EnumerateFiles()
                .Where(f => wanted.Contains(f.Extension))
                .OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(f => new MediaEntry(f.FullName, f.Name, false));
            return folders.Concat(files).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Breadcrumb parts from the library root down to <paramref name="folder"/>.</summary>
    public static IReadOnlyList<(string Name, string Path)> Crumbs(string folder, MediaKind kind, string rootName)
    {
        var root = Root(kind);
        var parts = new List<(string, string)> { (rootName, root) };
        var relative = Path.GetRelativePath(root, folder);
        if (relative is "." || relative.StartsWith("..", StringComparison.Ordinal)) return parts;
        var current = root;
        foreach (var part in relative.Split(Path.DirectorySeparatorChar))
        {
            current = Path.Combine(current, part);
            parts.Add((part, current));
        }
        return parts;
    }
}
