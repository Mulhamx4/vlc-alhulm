using VlcAlHulm.Generated;

namespace VlcAlHulm.Controls;

/// <summary>
/// Icons the Figma file draws as loose vectors (the settings sidebar, the info
/// marks, the search field) rather than as components in the icon set, so
/// tools/gen_icons.py doesn't export them. Redrawn here on the same 24px grid
/// and 1.5px stroke, from the node positions in design/figma/nodes.
/// </summary>
internal static class ExtraIcons
{
    private static IconPart Stroke(string data, double width = 1.5) => new(data, null, IconRole.Primary, width, false);
    private static IconPart Fill(string data) => new(data, IconRole.Primary, null, 0, false);

    public static void Register()
    {
        var all = IconData.All;
        // "Vector 74", 12x19.8 at (6,2): the pointer of "Interface".
        all.TryAdd("cursor", [Stroke("M6.75 2.75V19.25L10.6 15.4L13.4 21.25L15.75 20.15L13 14.35H18.25Z")]);
        // "Vector 108", 16x20 at (4,2): "Privacy".
        all.TryAdd("shield", [Stroke("M12 2.75L4.75 5.4V11.1C4.75 15.9 7.9 19.6 12 21.25C16.1 19.6 19.25 15.9 19.25 11.1V5.4Z")]);
        // "Vector 16", 8x12 at (8,6): "Playback".
        all.TryAdd("triangle", [Stroke("M8.75 6.75V17.25L16.25 12Z")]);
        all.TryAdd("triangle.active", [Fill("M8 6V18L17 12Z"), Stroke("M8.75 6.75V17.25L16.25 12Z")]);
        // Five bars at x = 4, 8, 12, 16, 20: "Audio".
        all.TryAdd("waveform", [Stroke("M4 11V13M8 8V16M12 3V21M16 6V18M20 9V15")]);
        // 22x16 rounded box with two lines: "Subtitles".
        all.TryAdd("captions", [Stroke("M5 4H19A4 4 0 0 1 23 8V16A4 4 0 0 1 19 20H5A4 4 0 0 1 1 16V8A4 4 0 0 1 5 4Z"),
                                Stroke("M5 13H19M5 16H19")]);
        // 18x18 ring around an 8x8 dot: "Recording".
        all.TryAdd("record", [Stroke("M12 3A9 9 0 1 1 11.99 3Z"), Fill("M12 8A4 4 0 1 1 11.99 8Z")]);
        // Puzzle piece, 18x14 at (3,5): "Extensions".
        const string puzzle = "M4 7.5A1.5 1.5 0 0 1 5.5 6H9V5.5A2 2 0 0 1 13 5.5V6H16.5A1.5 1.5 0 0 1 18 7.5V10H18.5A2 2 0 0 1 " +
                              "18.5 14H18V16.5A1.5 1.5 0 0 1 16.5 18H13V17.5A2 2 0 0 0 9 17.5V18H5.5A1.5 1.5 0 0 1 4 16.5V14H4.5A2 2 0 0 0 4.5 10H4Z";
        all.TryAdd("extension", [Stroke(puzzle)]);
        all.TryAdd("extension.active", [Fill(puzzle), Stroke(puzzle)]);
        // The 18px "i" marks next to setting names (drawn at 24 and shown at 18).
        all.TryAdd("info", [Stroke("M12 2A10 10 0 1 1 11.99 2Z", 1.5), Stroke("M12 11V16.5", 2), Stroke("M12 7.5V7.51", 2)]);
        // "Ellipse 5", 15x15 at (4,4), and its handle: the search field.
        all.TryAdd("search", [Stroke("M11.5 4A7.5 7.5 0 1 1 11.49 4Z"), Stroke("M17 17L21 21")]);

        // Player panels ("Controls" variants): the chosen-track tick, queue tools and tabs.
        all.TryAdd("tick", [Stroke("M4.5 12.5L9.5 17.5L19.5 6.5", 2)]);
        all.TryAdd("pencil", [Stroke("M14.5 5.5L18.5 9.5M4 20L5 15.5L15.75 4.75A2 2 0 0 1 18.6 4.75L19.25 5.4A2 2 0 0 1 19.25 8.25L8.5 19Z")]);
        all.TryAdd("handle", [Stroke("M5 9.5H19M5 14.5H19")]);
        all.TryAdd("sort", [Stroke("M7 4V20M7 20L3.5 16.5M7 20L10.5 16.5M17 20V4M17 4L13.5 7.5M17 4L20.5 7.5")]);
        const string bookmark = "M6.75 3.75H17.25V20.25L12 16.25L6.75 20.25Z";
        all.TryAdd("bookmark", [Stroke(bookmark)]);
        all.TryAdd("bookmark.active", [Fill(bookmark), Stroke(bookmark)]);
        all.TryAdd("chapters", [Fill("M3 8L7 10.5L3 13Z"), Stroke("M10 6H21M10 10.5H21M10 15H21M3 19.5H21")]);
        all.TryAdd("chapters.active", [Fill("M3 8L7 10.5L3 13Z"), Stroke("M10 6H21M10 10.5H21M10 15H21M3 19.5H21", 2)]);
        all.TryAdd("queue", [Stroke("M5 4.75H19A1.25 1.25 0 0 1 19 9.75H5A1.25 1.25 0 0 1 5 4.75Z"), Stroke("M4 14H20M4 19H20")]);
        all.TryAdd("queue.active", [Fill("M5 4.75H19A1.25 1.25 0 0 1 19 9.75H5A1.25 1.25 0 0 1 5 4.75Z"), Stroke("M4 14H20M4 19H20")]);
    }
}
