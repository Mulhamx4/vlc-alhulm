namespace VlcAlHulm.Player;

/// <summary>
/// A key as numbers: the Windows virtual-key code and modifier flags the app's KeyChord holds, without WinUI.
/// <paramref name="BySystem"/>: Windows does it (Alt + F4), so it is listed, not bound, and never changed.
/// </summary>
public readonly record struct KeyCode(int Key, int Modifiers, bool BySystem = false);

/// <summary>A command's id and keys, and whether the Keyboard Shortcuts dialog may change them.</summary>
public sealed record CommandKeys(string Id, KeyCode[] Keys, bool CanChange = true);

/// <summary>
/// Plan 5, C2 + C7: the rules behind changed shortcuts, kept per style as "id=modifiers:key;id=" (no key:
/// removed). A key given to one command leaves the command that had it; a command whose keys step through it
/// (0 … 9) or that Windows owns (Alt + F4) keeps its own keys but can still lose one to another command.
/// </summary>
public static class Shortcuts
{
    public static Dictionary<string, KeyCode?> Parse(string setting)
    {
        var keys = new Dictionary<string, KeyCode?>();
        foreach (var entry in setting.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = entry.Split('=', 2);
            if (parts.Length != 2) continue;
            var chord = parts[1].Split(':');
            keys[parts[0]] = chord.Length == 2 && int.TryParse(chord[0], out var modifiers) && int.TryParse(chord[1], out var key)
                ? new KeyCode(key, modifiers)
                : null;
        }
        return keys;
    }

    public static string Format(IReadOnlyDictionary<string, KeyCode?> custom) =>
        string.Join(";", custom.Select(p => p.Value is { } v ? $"{p.Key}={v.Modifiers}:{v.Key}" : $"{p.Key}="));

    /// <summary>The changed keys over the defaults, in the same order.</summary>
    public static List<CommandKeys> Apply(IReadOnlyList<CommandKeys> defaults, IReadOnlyDictionary<string, KeyCode?> custom)
    {
        if (custom.Count == 0) return [.. defaults];
        // Only keys that are applied take keys away: an entry for a command that can't change (only a hand-edited
        // setting has one) would otherwise leave its key on no command at all.
        var changeable = defaults.Where(c => c.CanChange).Select(c => c.Id).ToHashSet();
        var given = custom.Where(p => changeable.Contains(p.Key)).Select(p => p.Value).OfType<KeyCode>().ToHashSet();
        return defaults.Select(c => custom.TryGetValue(c.Id, out var key) && c.CanChange
            ? c with { Keys = key is { } k ? [k] : [] }
            : c with { Keys = c.Keys.Where(k => !given.Contains(k)).ToArray() }).ToList();
    }

    /// <summary>
    /// Gives <paramref name="id"/> one key (none: removes its keys). Returns the new changed keys and the id of
    /// the command that had that key (it loses it), from the keys as they are now (<paramref name="current"/>).
    /// </summary>
    public static (Dictionary<string, KeyCode?> Custom, string? TakenFrom) Assign(
        IReadOnlyList<CommandKeys> current, IReadOnlyDictionary<string, KeyCode?> custom, string id, KeyCode? key)
    {
        var from = key is { } k ? current.FirstOrDefault(c => c.Id != id && c.Keys.Contains(k))?.Id : null;
        var changed = new Dictionary<string, KeyCode?>(custom) { [id] = key };
        // A default key leaves its command by itself (Apply); a changed one is written as gone.
        if (from is not null && changed.ContainsKey(from)) changed[from] = null;
        return (changed, from);
    }

    /// <summary>What is wrong with a command list: an id used twice, or one key on two commands.</summary>
    public static List<string> Problems(IReadOnlyList<CommandKeys> commands)
    {
        var problems = commands.GroupBy(c => c.Id).Where(g => g.Count() > 1)
            .Select(g => $"the id '{g.Key}' is used {g.Count()} times").ToList();
        problems.AddRange(commands
            .SelectMany(c => c.Keys.Distinct().Select(k => (Key: (k.Key, k.Modifiers), c.Id)))
            .GroupBy(p => p.Key).Where(g => g.Count() > 1)
            .Select(g => $"the key {g.Key.Modifiers}:{g.Key.Key} is on {string.Join(", ", g.Select(p => p.Id))}"));
        return problems;
    }
}
