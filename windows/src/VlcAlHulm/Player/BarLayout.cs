namespace VlcAlHulm.Player;

/// <summary>
/// What the player's bars show (Figma "Player - customize" 2107:5604): the title bar after the logo,
/// a row above the controls (empty by default) and the controls row. Each is an ordered list of item ids;
/// "spacer" takes the free room and "divider" is a thin line, and those two may repeat.
/// Stored per profile ("player/bars", "player/bars-music", "player/bars-stream"): the three lists
/// comma-separated, joined by "|".
/// </summary>
internal sealed class BarLayout
{
    public const string Spacer = "spacer";
    public const string Divider = "divider";
    public static readonly string[] StripNames = ["Title Bar", "Top Row", "Controls Bar"];

    private readonly List<string>[] _strips;

    private BarLayout(List<string> title, List<string> top, List<string> bottom) => _strips = [title, top, bottom];

    /// <summary>The design's "Player" frame.</summary>
    public static BarLayout Default => new(
        ["menu", "sidebar", Divider, "location", Spacer, "filename", Spacer, "fullscreen"],
        [],
        ["previous", "play", "next", "seek", "volume", "audio", "subtitles", "snapshot", "autoplay", "settings", "queue"]); // plan 1: note 6 Snapshot, Y5 Autoplay

    /// <summary>A profile's layout as the app ships it (plan 1 note 10): Music trades the video tools for
    /// shuffle and repeat, Stream drops what a live stream can't use.</summary>
    public static BarLayout For(string profile) => profile switch
    {
        "Music" => new(
            ["menu", "sidebar", Divider, "location", Spacer, "filename", "artist", Spacer, "fullscreen"],
            [],
            ["previous", "play", "next", "seek", "volume", "shuffle", "repeat", "autoplay", "settings", "queue"]),
        "Stream" => new(
            ["menu", "sidebar", Divider, "location", Spacer, "filename", Spacer, "fullscreen"],
            [],
            ["play", "stop", "seek", "volume", "audio", "subtitles", "snapshot", "settings", "queue"]),
        _ => Default,
    };

    public static bool Repeats(string id) => id is Spacer or Divider;

    public List<string> this[int strip] => _strips[strip];

    public bool Contains(string id) => _strips.Any(s => s.Contains(id));

    public BarLayout Clone() => new([.. _strips[0]], [.. _strips[1]], [.. _strips[2]]);

    public string Serialize() => string.Join("|", _strips.Select(s => string.Join(",", s)));

    public bool SameAs(BarLayout other) => Serialize() == other.Serialize();

    /// <summary>Unknown ids and second copies of an item are dropped; anything unreadable gives the default.</summary>
    public static BarLayout Parse(string text, IReadOnlySet<string> known)
    {
        var parts = text.Split('|');
        if (parts.Length != 3) return Default;
        var seen = new HashSet<string>();
        List<string> Read(string part) => part.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(id => known.Contains(id) && (Repeats(id) || seen.Add(id)))
            .ToList();
        return new BarLayout(Read(parts[0]), Read(parts[1]), Read(parts[2]));
    }

    /// <summary>Moves the item at (fromStrip, fromIndex) so it lands before the item now at (toStrip, toIndex).</summary>
    public void Move(int fromStrip, int fromIndex, int toStrip, int toIndex)
    {
        var id = _strips[fromStrip][fromIndex];
        _strips[fromStrip].RemoveAt(fromIndex);
        if (fromStrip == toStrip && fromIndex < toIndex) toIndex--;
        _strips[toStrip].Insert(Math.Clamp(toIndex, 0, _strips[toStrip].Count), id);
    }

    public void Insert(string id, int strip, int index)
    {
        if (!Repeats(id) && Contains(id)) return;
        _strips[strip].Insert(Math.Clamp(index, 0, _strips[strip].Count), id);
    }

    public void RemoveAt(int strip, int index) => _strips[strip].RemoveAt(index);
}
