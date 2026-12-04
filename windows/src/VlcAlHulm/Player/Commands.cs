using Windows.System;

namespace VlcAlHulm.Player;

/// <summary>A key with its modifiers, written the way menus, dialogs and the onboarding show it.</summary>
public readonly record struct KeyChord(VirtualKey Key, VirtualKeyModifiers Modifiers = VirtualKeyModifiers.None)
{
    private const VirtualKey Comma = (VirtualKey)188, Period = (VirtualKey)190, Backslash = (VirtualKey)220;

    /// <summary>"Ctrl + O", "Shift + ←", "&lt;" (Shift + comma reads as the character it types).</summary>
    public override string ToString() => string.Join(" + ", Caps(upper: false));

    /// <summary>The keycaps one by one: ["SHIFT", "S"] for the onboarding, ["Shift", "S"] otherwise.</summary>
    public string[] Caps(bool upper = true)
    {
        if (Modifiers == VirtualKeyModifiers.Shift && Key is Comma or Period) return [Key == Comma ? "<" : ">"];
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
            _ => Key.ToString(),
        });
        return [.. caps];
    }
}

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
    /// <summary>The caption menus show: the main key.</summary>
    public string? MainKey => Keys.Length > 0 ? Keys[0].ToString() : null;

    /// <summary>Every key, as the Keyboard Shortcuts dialog lists them ("F  /  F11").</summary>
    public string AllKeys => string.Join("  /  ", Keys.Select(k => k.ToString()));
}
