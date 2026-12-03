namespace VlcAlHulm.Controls;

/// <summary>Picks icon names for x:Bind in XAML.</summary>
public static class Glyphs
{
    private static readonly HashSet<string> Audio = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".flac", ".m4a", ".aac", ".wav", ".ogg", ".opus", ".wma", ".alac", ".aiff", ".ape", ".mka",
    };

    /// <summary>Library rows that aren't files: a saved playlist, and the "Create playlist" row.</summary>
    public const string PlaylistPrefix = "vlc-playlist:";
    public const string CreatePlaylist = "vlc-action:create-playlist";

    public static string ForEntry(bool isFolder, string path) =>
        path == CreatePlaylist ? "add"
        : path.StartsWith(PlaylistPrefix, StringComparison.Ordinal) ? "playlist"
        : isFolder ? "folder"
        : Audio.Contains(System.IO.Path.GetExtension(path)) ? "music" : "video";
}
