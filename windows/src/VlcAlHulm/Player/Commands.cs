using VlcAlHulm.Engine;
using Windows.System;

namespace VlcAlHulm.Player;

/// <summary>
/// A key with its modifiers, written the way menus, dialogs and the onboarding show it.
/// <paramref name="BySystem"/>: the system already does it (Alt + F4 closes the window), so it is listed, not bound.
/// </summary>
public readonly record struct KeyChord(VirtualKey Key, VirtualKeyModifiers Modifiers = VirtualKeyModifiers.None, bool BySystem = false)
{
    private const VirtualKey Comma = (VirtualKey)188, Period = (VirtualKey)190, Slash = (VirtualKey)191, Backslash = (VirtualKey)220;

    /// <summary>As numbers, for Core's Shortcuts rules.</summary>
    public KeyCode Code => new((int)Key, (int)Modifiers, BySystem);

    public static KeyChord From(KeyCode code) => new((VirtualKey)code.Key, (VirtualKeyModifiers)code.Modifiers, code.BySystem);

    /// <summary>"Ctrl + O", "Shift + ←", "&lt;" (Shift + comma reads as the character it types).</summary>
    public override string ToString() => string.Join(" + ", Caps(upper: false));

    /// <summary>The keycaps one by one: ["SHIFT", "S"] for the onboarding, ["Shift", "S"] otherwise.</summary>
    public string[] Caps(bool upper = true)
    {
        // Shift + , . / read as the characters they type.
        if (Modifiers == VirtualKeyModifiers.Shift && Key is Comma or Period or Slash) return [Key == Comma ? "<" : Key == Period ? ">" : "?"];
        var caps = new List<string>();
        if (Modifiers.HasFlag(VirtualKeyModifiers.Control)) caps.Add(upper ? "CTRL" : "Ctrl");
        if (Modifiers.HasFlag(VirtualKeyModifiers.Menu)) caps.Add(upper ? "ALT" : "Alt");
        if (Modifiers.HasFlag(VirtualKeyModifiers.Shift)) caps.Add(upper ? "SHIFT" : "Shift");
        caps.Add(Key switch
        {
            VirtualKey.Left => "←",
            VirtualKey.Right => "→",
            VirtualKey.Up => "↑",
            VirtualKey.Down => "↓",
            VirtualKey.Space => "Space",
            VirtualKey.Escape => "esc",
            Comma => ",",
            Period => ".",
            Backslash => "\\",
            Slash => "/",
            (VirtualKey)186 => ";",
            (VirtualKey)187 => "=",
            (VirtualKey)189 => "-",
            (VirtualKey)192 => "`",
            (VirtualKey)219 => "[",
            (VirtualKey)221 => "]",
            (VirtualKey)222 => "'",
            VirtualKey.Back => "Backspace",
            >= VirtualKey.Number0 and <= VirtualKey.Number9 => ((int)(Key - VirtualKey.Number0)).ToString(),
            _ => Key.ToString(),
        });
        return [.. caps];
    }
}

/// <summary>
/// What a command shows over the video once it ran (plan 1 note 12, plan 4 U12): an icon, then a short
/// value or name ("+10", "1.5×", "Arabic"), and a thin bar for a level (0..1, the volume).
/// </summary>
public readonly record struct Feedback(string Glyph, string? Text = null, double? Bar = null);

/// <summary>
/// One thing the player does (plan 1, F0.1). The key bindings, the Keyboard Shortcuts dialog, the
/// onboarding's shortcut list, the menus' shortcut captions and the customizable bar items all read it
/// from <c>MainWindow.Commands</c>, so a command and its keys are written once.
/// </summary>
/// <param name="Id">Stable id ("snapshot", "skip.forward.short").</param>
/// <param name="Name">What the Keyboard Shortcuts dialog calls it.</param>
/// <param name="Section">Its section in that dialog.</param>
/// <param name="Run">What it does.</param>
/// <param name="Keys">Its keys, the main one first; none for commands only a button or menu runs.</param>
public sealed record PlayerCommand(string Id, string Name, string Section, Action Run, params KeyChord[] Keys)
{
    /// <summary>
    /// For a command whose keys each do one step of it (0 … 9 jump to 0% … 90%): run with the key's
    /// index instead of <see cref="Run"/>.
    /// </summary>
    public Action<int>? RunKey { get; init; }

    /// <summary>
    /// Its on-screen feedback, from the state before it ran (play / pause shows what it turned into)
    /// and the index of the key pressed; none for commands that open a window or a panel.
    /// </summary>
    public Func<PlaybackState, int, Feedback?>? Shows { get; init; }

    /// <summary>The caption menus show: the main key.</summary>
    public string? MainKey => Keys.Length > 0 ? Keys[0].ToString() : null;

    /// <summary>Every key, as the Keyboard Shortcuts dialog lists them ("F  /  F11").</summary>
    public string AllKeys => RunKey is not null && Keys.Length > 2
        ? $"{Keys[0]} … {Keys[^1]}"
        : string.Join("  /  ", Keys.Select(k => k.ToString()));
}
