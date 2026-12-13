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
        // Plan 1, Y5: a switch, on (knob at the end, with a play mark): "Autoplay" in Customize.
        all.TryAdd("autoplay", [Stroke("M8 6.75H16A5.25 5.25 0 0 1 16 17.25H8A5.25 5.25 0 0 1 8 6.75Z"), Fill("M16 9A3 3 0 1 1 15.99 9Z")]);
        all.TryAdd("folders", [Stroke("M12.25 8.75C12.75 9.5 13.6 9.75 14.5 9.75H18.75C19.99 9.75 21 10.76 21 12V17.75C21 19 20 20 18.75 20H7.75C6.5 20 5.5 19 5.5 17.75V9.25C5.5 8.15 6.4 7.25 7.5 7.25H10.1C11 7.25 11.75 8 12.25 8.75Z"), Stroke("M3 15.5V5.75C3 4.65 3.9 3.75 5 3.75H7.6C8.5 3.75 9.2 4.2 9.7 4.9")]); // plan 1 note 21: a folder of folders
        all.TryAdd("copy", [Stroke("M9 8.75C9 7.65 9.9 6.75 11 6.75H18.25C19.35 6.75 20.25 7.65 20.25 8.75V18.25C20.25 19.35 19.35 20.25 18.25 20.25H11C9.9 20.25 9 19.35 9 18.25Z"), Stroke("M15.25 6.5V5.75C15.25 4.65 14.35 3.75 13.25 3.75H5.75C4.65 3.75 3.75 4.65 3.75 5.75V15.25C3.75 16.35 4.65 17.25 5.75 17.25H8.75")]); // plan 1 note 18, Info sheet
        all.TryAdd("undo", [Stroke("M8.75 13.25L4.75 9.25L8.75 5.25M4.75 9.25H14.5A4.75 4.75 0 0 1 14.5 18.75H10.75")]); // plan 1 note 14, Customize Player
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

        // The ··· menu and the right-click menu (Figma "menu" 6062:13354, "right-click menu" 6065:13616).
        all.TryAdd("file", [Stroke("M7 3.75H13.5L18.25 8.5V19A1.25 1.25 0 0 1 17 20.25H7A1.25 1.25 0 0 1 5.75 19V5A1.25 1.25 0 0 1 7 3.75Z"),
                            Stroke("M13.5 3.75V8.5H18.25")]);
        all.TryAdd("disc", [Stroke("M12 3A9 9 0 1 1 11.99 3Z"), Stroke("M12 9.5A2.5 2.5 0 1 1 11.99 9.5Z"),
                            Stroke("M12 6A6 6 0 0 0 6 12M12 18A6 6 0 0 0 18 12")]);
        all.TryAdd("capture-device", [Stroke("M5.75 6.75H13.25A2 2 0 0 1 15.25 8.75V15.25A2 2 0 0 1 13.25 17.25H5.75A2 2 0 0 1 3.75 15.25V8.75A2 2 0 0 1 5.75 6.75Z"),
                                      Stroke("M15.25 10.5L20.25 7.75V16.25L15.25 13.5")]);
        all.TryAdd("swap", [Stroke("M4 8.5H19.5M19.5 8.5L16 5M20 15.5H4.5M4.5 15.5L8 19")]);
        all.TryAdd("profile", [Stroke("M12 4A3.75 3.75 0 1 1 11.99 4Z"), Stroke("M4.75 20.25C5.5 16.75 8.4 14.75 12 14.75S18.5 16.75 19.25 20.25")]);
        all.TryAdd("paint", [Stroke("M7.75 3.75H16.25A3 3 0 0 1 19.25 6.75V8.25A3 3 0 0 1 16.25 11.25H7.75A3 3 0 0 1 4.75 8.25V6.75A3 3 0 0 1 7.75 3.75Z"),
                             Stroke("M12 11.25V14.25M11 14.25H13A0.75 0.75 0 0 1 13.75 15V19.5A0.75 0.75 0 0 1 13 20.25H11A0.75 0.75 0 0 1 10.25 19.5V15A0.75 0.75 0 0 1 11 14.25Z")]);
        all.TryAdd("ui", [Stroke("M6.75 4.75H17.25A3 3 0 0 1 20.25 7.75V16.25A3 3 0 0 1 17.25 19.25H6.75A3 3 0 0 1 3.75 16.25V7.75A3 3 0 0 1 6.75 4.75Z"),
                          Stroke("M3.75 15H20.25")]);
        all.TryAdd("quit", [Stroke("M13.5 4.75H7.75A2 2 0 0 0 5.75 6.75V17.25A2 2 0 0 0 7.75 19.25H13.5"),
                            Stroke("M10.5 12H20.25M17 8.75L20.25 12L17 15.25")]);

        // The library's file and playlist menus (Figma "file context menu", "playlist context menu").
        all.TryAdd("heart", [Stroke("M12 19.25C12 19.25 4 14.75 4 9.25A4.25 4.25 0 0 1 12 7.25A4.25 4.25 0 0 1 20 9.25C20 14.75 12 19.25 12 19.25Z")]);
        all.TryAdd("watched", [Stroke("M3 12C5 7.75 8.25 5.75 12 5.75S19 7.75 21 12C19 16.25 15.75 18.25 12 18.25S5 16.25 3 12Z"),
                               Stroke("M9.5 12L11.25 13.75L14.75 10.25")]);
        // Grid / List inside the 2..22 safe area, like the Figma set (plan 1, note 13).
        // Plan 1, note 1: the volume icon's levels, volume.high's speaker with fewer waves, and a cross for mute.
        const string speaker = "M13 12V5.62954C13 4.88339 12.2124 4.40006 11.5471 4.73796L4.54713 8.29352C4.21146 8.46402 4 8.8086 4 9.1851V12V14.8149C4 15.1914 4.21146 15.536 4.54713 15.7065L11.5471 19.262C12.2124 19.5999 13 19.1166 13 18.3705V12Z";
        all.TryAdd("volume.mute", [Stroke(speaker), Stroke("M16.5 9.5L21.5 14.5M21.5 9.5L16.5 14.5")]);
        all.TryAdd("volume.low", [Stroke(speaker), Stroke("M16 11L16 13")]);
        all.TryAdd("volume.medium", [Stroke(speaker), Stroke("M16 11L16 13"), Stroke("M19 10L19 14")]);
        all.TryAdd("view.grid", [Stroke("M5 3H8A2 2 0 0 1 10 5V8A2 2 0 0 1 8 10H5A2 2 0 0 1 3 8V5A2 2 0 0 1 5 3ZM16 3H19A2 2 0 0 1 21 5V8A2 2 0 0 1 19 10H16A2 2 0 0 1 14 8V5A2 2 0 0 1 16 3ZM5 14H8A2 2 0 0 1 10 16V19A2 2 0 0 1 8 21H5A2 2 0 0 1 3 19V16A2 2 0 0 1 5 14ZM16 14H19A2 2 0 0 1 21 16V19A2 2 0 0 1 19 21H16A2 2 0 0 1 14 19V16A2 2 0 0 1 16 14Z")]);
        all.TryAdd("view.list", [Stroke("M5 4H7A2 2 0 0 1 9 6V8A2 2 0 0 1 7 10H5A2 2 0 0 1 3 8V6A2 2 0 0 1 5 4ZM5 14H7A2 2 0 0 1 9 16V18A2 2 0 0 1 7 20H5A2 2 0 0 1 3 18V16A2 2 0 0 1 5 14ZM12 7H21M12 17H21")]);
        // The small triangle between breadcrumbs (a font glyph before: every icon is now drawn).
        all.TryAdd("crumb", [Fill("M7 4L19 12L7 20Z")]);
        // "Customize Player" palette (2107:5604): items the icon set has no component for.
        all.TryAdd("speed", [Stroke("M5.6 18.4A9 9 0 1 1 18.4 18.4"), Stroke("M12 13L15.5 8.5"), Fill("M12 11.5A1.5 1.5 0 1 1 11.99 11.5Z")]);
        all.TryAdd("snapshot", [Stroke("M4 8.5V6.5A2 2 0 0 1 6 4.5H8M16 4.5H18A2 2 0 0 1 20 6.5V8.5M20 15.5V17.5A2 2 0 0 1 18 19.5H16M8 19.5H6A2 2 0 0 1 4 17.5V15.5"),
                                Stroke("M12 9A3 3 0 1 1 11.99 9Z")]);
        all.TryAdd("pip", [Stroke("M5 4.75H19A2.25 2.25 0 0 1 21.25 7V17A2.25 2.25 0 0 1 19 19.25H5A2.25 2.25 0 0 1 2.75 17V7A2.25 2.25 0 0 1 5 4.75Z"),
                           Fill("M12.5 11H18V16H12.5Z")]);
        all.TryAdd("zoom", [Stroke("M11 3.75A7.25 7.25 0 1 1 10.99 3.75Z"), Stroke("M16.25 16.25L20.5 20.5"), Stroke("M11 8V14M8 11H14")]);
        all.TryAdd("seekbar", [Stroke("M2.75 12H21.25"), Fill("M8 8H10.5V16H8Z")]);
        all.TryAdd("thumbnail", [Fill("M6 4H18A2 2 0 0 1 20 6V18A2 2 0 0 1 18 20H6A2 2 0 0 1 4 18V6A2 2 0 0 1 6 4Z")]);
        all.TryAdd("export", [Stroke("M12 14.5V3.75M8.25 7.5L12 3.75L15.75 7.5"),
                              Stroke("M8 10.75H6.75A1.5 1.5 0 0 0 5.25 12.25V18.75A1.5 1.5 0 0 0 6.75 20.25H17.25A1.5 1.5 0 0 0 18.75 18.75V12.25A1.5 1.5 0 0 0 17.25 10.75H16")]);
    }
}
