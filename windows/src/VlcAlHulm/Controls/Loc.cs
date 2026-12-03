using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace VlcAlHulm.Controls;

/// <summary>
/// Settings › General › "Interface language". The UI is written in English; in Arabic the text the
/// user sees is swapped on screen from Assets/strings.ar.json (English → Arabic). Stored values and
/// the comparisons the code makes stay English, so only what is displayed changes.
///
/// <see cref="Apply"/> walks a tree (and the open popups: menus, flyouts, dialogs) and translates
/// TextBlock text, tooltips, placeholders and automation names. It remembers what it wrote, so text
/// the code sets again is translated again, and switching back to English restores every original.
/// A key may hold {0}, {1} … for the parts that vary ("{0} items"); those parts are translated too
/// when they are themselves keys ("Repeat: {0}" with "All").
/// </summary>
internal static class Loc
{
    public const string ArabicName = "العربية";

    public static bool Arabic { get; private set; }

    private static Dictionary<string, string> _exact = [];
    private static List<(Regex Pattern, string Target)> _patterns = [];

    /// <summary>
    /// The English and the shown text per slot (text, placeholder, name, tooltip), kept on the element
    /// itself: a table keyed on the C# wrappers loses them when WinRT hands out a new wrapper.
    /// </summary>
    private static readonly DependencyProperty[] EnglishOf = Slots("English");
    private static readonly DependencyProperty[] ShownOf = Slots("Shown");

    private static DependencyProperty[] Slots(string name) => Enumerable.Range(0, 4)
        .Select(i => DependencyProperty.RegisterAttached($"Loc{name}{i}", typeof(string), typeof(Loc), new PropertyMetadata(null)))
        .ToArray();

    public static void Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Assets", "strings.ar.json");
        if (!File.Exists(path)) return;
        var all = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? [];
        static bool IsPattern(string key) => key.Contains("{0}") || key.Contains("{n}");
        _exact = all.Where(p => !IsPattern(p.Key)).ToDictionary(p => p.Key, p => p.Value);
        // {0} … {3} stand for any text, {n} for a number ("{n} items" must not catch "Player items").
        _patterns = all.Where(p => IsPattern(p.Key))
            .OrderByDescending(p => p.Key.Length)
            .Select(p => (new Regex("^" + Regex.Replace(Regex.Escape(p.Key), @"\\\{(\d|n)}",
                              m => m.Groups[1].Value == "n" ? @"(?<n>\d[\d.,:]*)" : $"(?<a{m.Groups[1].Value}>.+?)") + "$",
                              RegexOptions.Singleline), p.Value))
            .ToList();
    }

    public static void SetArabic(bool arabic) => Arabic = arabic;

    /// <summary>The text as shown in the current language (line by line).</summary>
    public static string T(string english)
    {
        if (!Arabic || english.Length == 0) return english;
        return english.Contains('\n') ? string.Join("\n", english.Split('\n').Select(Line)) : Line(english);
    }

    private static string Line(string english)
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
        return english;
    }

    /// <summary>Translates (or restores) <paramref name="root"/>, its subtree and the window's open popups.</summary>
    public static void Apply(FrameworkElement root)
    {
        Walk(root);
        if (root.XamlRoot is null) return;
        foreach (var popup in VisualTreeHelper.GetOpenPopupsForXamlRoot(root.XamlRoot))
        {
            if (popup.Child is not FrameworkElement child) continue;
            // Mirror what is inside the popup, not the popup's own root: flipping the root would also
            // flip where it opens (a menu under the "···" button would open off the window's left edge).
            var direction = Arabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(child); i++)
            {
                if (VisualTreeHelper.GetChild(child, i) is FrameworkElement inner && inner.FlowDirection != direction)
                {
                    inner.FlowDirection = direction;
                }
            }
            Walk(child);
        }
    }

    private static void Walk(DependencyObject node)
    {
        // Names of the user's own files and folders are not text to translate.
        if (node is FrameworkElement { DataContext: Library.MediaEntry }) return;

        switch (node)
        {
            case TextBlock text:
                Swap(text, 0, text.Text, v => text.Text = v);
                break;
            case TextBox box:
                Swap(box, 1, box.PlaceholderText, v => box.PlaceholderText = v);
                break;
            case Image image:
                image.FlowDirection = FlowDirection.LeftToRight; // pictures are never mirrored
                break;
        }
        if (node is UIElement element)
        {
            Swap(element, 2, AutomationProperties.GetName(element), v => AutomationProperties.SetName(element, v));
            if (ToolTipService.GetToolTip(element) is string tip) Swap(element, 3, tip, v => ToolTipService.SetToolTip(element, v));
        }

        var count = VisualTreeHelper.GetChildrenCount(node);
        for (var i = 0; i < count; i++) Walk(VisualTreeHelper.GetChild(node, i));
    }

    private static void Swap(DependencyObject owner, int slot, string? current, Action<string> set)
    {
        if (string.IsNullOrEmpty(current)) return;
        var kept = owner.GetValue(EnglishOf[slot]) as string;
        // Unchanged since we wrote it: the English we kept still applies; otherwise the code set new text.
        var english = kept is not null && owner.GetValue(ShownOf[slot]) as string == current ? kept : current;
        var shown = T(english);
        if (shown == english && kept is null) return;
        owner.SetValue(EnglishOf[slot], english);
        owner.SetValue(ShownOf[slot], shown);
        if (shown != current) set(shown);
    }
}
