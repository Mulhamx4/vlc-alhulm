using System.Text.Json;
using System.Text.RegularExpressions;

namespace VlcAlHulm.Text;

/// <summary>
/// Plan 5, C7: the lookup behind Settings › General › "Interface language", without WinUI. The app's text is
/// English; a table (Assets/strings.ar.json) gives each line's Arabic. A key may hold {0} … {3} for parts that
/// vary, translated too when they are keys themselves ("Repeat: {0}" with "All"), and {n} for a number
/// ("{n} items" must not catch "Player items"). A line ending in dots ("Search…") uses the key without them.
/// The app's Loc puts the result on screen.
/// </summary>
public sealed class Translator
{
    private readonly Dictionary<string, string> _exact;
    private readonly List<(Regex Pattern, string Target)> _patterns;

    /// <summary>No lines: every text is returned as it is.</summary>
    public static Translator Empty { get; } = new(new Dictionary<string, string>());

    public Translator(IReadOnlyDictionary<string, string> lines)
    {
        static bool IsPattern(string key) => key.Contains("{0}") || key.Contains("{n}");
        _exact = lines.Where(p => !IsPattern(p.Key)).ToDictionary(p => p.Key, p => p.Value);
        // Longest first, so the most specific pattern wins.
        _patterns = lines.Where(p => IsPattern(p.Key))
            .OrderByDescending(p => p.Key.Length)
            .Select(p => (new Regex("^" + Regex.Replace(Regex.Escape(p.Key), @"\\\{(\d|n)}",
                              m => m.Groups[1].Value == "n" ? @"(?<n>\d[\d.,:]*)" : $"(?<a{m.Groups[1].Value}>.+?)") + "$",
                              RegexOptions.Singleline), p.Value))
            .ToList();
    }

    /// <summary>The table in <paramref name="path"/>, or <see cref="Empty"/> when there is no such file.</summary>
    public static Translator FromFile(string path) => File.Exists(path)
        ? new Translator(JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? [])
        : Empty;

    /// <summary>
    /// The translation of <paramref name="english"/>: as a whole when the table has it (a key may span lines,
    /// as "VLC couldn't open:\n{0}" does), otherwise line by line; a line with no translation stays as it is.
    /// </summary>
    public string Translate(string english)
    {
        if (english.Length == 0) return english;
        if (!english.Contains('\n')) return Line(english);
        return Find(english) ?? string.Join("\n", english.Split('\n').Select(Line));
    }

    private string Line(string english) => Find(english) ?? english;

    private string? Find(string english)
    {
        if (_exact.TryGetValue(english, out var exact)) return exact;
        // "Add Subtitle File…", "Search…": the key without its trailing dots.
        var trimmed = english.TrimEnd('…', '.', ' ');
        if (trimmed.Length != english.Length && trimmed.Length > 0 && _exact.TryGetValue(trimmed, out var stem))
        {
            return stem + english[trimmed.Length..];
        }
        foreach (var (pattern, target) in _patterns)
        {
            var match = pattern.Match(english);
            if (!match.Success) continue;
            var result = match.Groups["n"].Success ? target.Replace("{n}", match.Groups["n"].Value) : target;
            for (var i = 0; i < 4; i++)
            {
                var group = match.Groups["a" + i];
                if (group.Success) result = result.Replace("{" + i + "}", _exact.GetValueOrDefault(group.Value, group.Value));
            }
            return result;
        }
        return null;
    }
}
