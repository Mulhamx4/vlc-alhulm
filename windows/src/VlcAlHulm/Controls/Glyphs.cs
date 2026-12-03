namespace VlcAlHulm.Controls;

/// <summary>Picks icon names for x:Bind in XAML.</summary>
public static class Glyphs
{
    private static readonly HashSet<string> Audio = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".flac", ".m4a", ".aac", ".wav", ".ogg", ".opus", ".wma", ".alac", ".aiff", ".ape", ".mka",
    };

    public static string ForEntry(bool isFolder, string path) =>
        isFolder ? "folder" : Audio.Contains(System.IO.Path.GetExtension(path)) ? "music" : "video";
}
