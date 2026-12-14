namespace VlcAlHulm.Library;

/// <summary>Tags read from music files for the Artist / Album / Track / Disc orders.</summary>
public readonly record struct MusicTags(string Artist, string Album, uint Track, uint Disc);

/// <summary>
/// The library's Sort menu (plan 5, C7: in Core, with tests). Folders always come first, then the files in the
/// chosen order, the name breaking ties. Files without a tag (or whose tags are not read yet) go after the
/// ones with it. A music-only order falls back to Title A-Z outside Music.
/// </summary>
public static class LibrarySort
{
    public const string Default = "Title A-Z";

    public static readonly string[] VideoOrders =
        ["Unwatched First", "Watched First", "Newest First", "Oldest First", "Title A-Z", "Title Z-A", "URI Ascending", "URI Descending"];

    public static readonly string[] MusicOrders =
    [
        "Unwatched First", "Watched First", "Newest First", "Oldest First", "Title A-Z", "Title Z-A",
        "Artist A-Z", "Artist Z-A", "Album A-Z", "Album Z-A", "Track Number Ascending", "Track Number Descending",
        "URI Ascending", "URI Descending", "Disc Number Ascending", "Disc Number Descending",
    ];

    /// <summary>The saved order if the section offers it, otherwise Title A-Z.</summary>
    public static string Pick(string saved, bool music) => (music ? MusicOrders : VideoOrders).Contains(saved) ? saved : Default;

    /// <param name="watched">Whether a file was played (Recent).</param>
    /// <param name="modified">A file's or folder's modified time.</param>
    /// <param name="tags">A music file's tags; default when not read.</param>
    public static IEnumerable<MediaEntry> Sort(IEnumerable<MediaEntry> items, string order,
        Func<string, bool> watched, Func<MediaEntry, DateTime> modified, Func<MediaEntry, MusicTags> tags)
    {
        var byName = StringComparer.CurrentCultureIgnoreCase;
        // default(MusicTags) has null strings: a file whose tags are not read yet sorts as untagged.
        string Artist(MediaEntry e) => tags(e).Artist ?? "";
        string Album(MediaEntry e) => tags(e).Album ?? "";
        var folders = items.OrderBy(e => !e.IsFolder);
        IOrderedEnumerable<MediaEntry> sorted = order switch
        {
            "Unwatched First" => folders.ThenBy(e => !e.IsFolder && watched(e.Path)),
            "Watched First" => folders.ThenBy(e => e.IsFolder || !watched(e.Path)),
            "Newest First" => folders.ThenByDescending(modified),
            "Oldest First" => folders.ThenBy(modified),
            "Title Z-A" => folders.ThenByDescending(e => e.Name, byName),
            "Artist A-Z" => folders.ThenBy(e => Artist(e).Length == 0).ThenBy(Artist, byName),
            "Artist Z-A" => folders.ThenBy(e => Artist(e).Length == 0).ThenByDescending(Artist, byName),
            "Album A-Z" => folders.ThenBy(e => Album(e).Length == 0).ThenBy(Album, byName),
            "Album Z-A" => folders.ThenBy(e => Album(e).Length == 0).ThenByDescending(Album, byName),
            "Track Number Ascending" => folders.ThenBy(e => tags(e).Track == 0).ThenBy(e => tags(e).Track),
            "Track Number Descending" => folders.ThenBy(e => tags(e).Track == 0).ThenByDescending(e => tags(e).Track),
            "Disc Number Ascending" => folders.ThenBy(e => tags(e).Disc == 0).ThenBy(e => tags(e).Disc).ThenBy(e => tags(e).Track),
            "Disc Number Descending" => folders.ThenBy(e => tags(e).Disc == 0).ThenByDescending(e => tags(e).Disc).ThenBy(e => tags(e).Track),
            "URI Ascending" => folders.ThenBy(e => e.Path, StringComparer.OrdinalIgnoreCase),
            "URI Descending" => folders.ThenByDescending(e => e.Path, StringComparer.OrdinalIgnoreCase),
            _ => folders,
        };
        return order == "Title Z-A" ? sorted : sorted.ThenBy(e => e.Name, byName);
    }
}
