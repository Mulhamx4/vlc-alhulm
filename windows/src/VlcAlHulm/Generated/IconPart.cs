namespace VlcAlHulm.Generated;

/// <summary>How a part of an icon is coloured. See tools/gen_icons.py.</summary>
internal enum IconRole
{
    /// <summary>The icon's Foreground (grey by default, accent when active).</summary>
    Primary,
    /// <summary>The dim accent used by two-tone icons.</summary>
    Secondary,
    White,
    Divider,
}

/// <summary>One shape of a 24x24 icon from the Figma file.</summary>
internal sealed record IconPart(string Data, IconRole? Fill, IconRole? Stroke, double StrokeWidth, bool EvenOdd);
