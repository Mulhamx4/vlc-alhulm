using System.Text.Json;
using VlcAlHulm.Text;

namespace VlcAlHulm.Tests;

public class TranslatorTests
{
    private static readonly Translator Small = new(new Dictionary<string, string>
    {
        ["Search"] = "بحث",
        ["All"] = "الكل",
        ["Repeat: {0}"] = "التكرار: {0}",
        ["{n} items"] = "{n} عنصر",
        ["Player items"] = "عناصر المشغل",
        ["Open"] = "فتح",
        ["Close"] = "إغلاق",
        ["Can't open:\n{0}"] = "تعذّر فتح:\n{0}",
    });

    private static string RealFile => Path.Combine(AppContext.BaseDirectory, "Assets", "strings.ar.json");

    [Fact]
    public void An_exact_line_is_translated() => Assert.Equal("بحث", Small.Translate("Search"));

    [Fact]
    public void Text_with_no_line_stays_as_it_is()
    {
        Assert.Equal("Something new", Small.Translate("Something new"));
        Assert.Equal("", Small.Translate(""));
    }

    [Fact]
    public void Trailing_dots_use_the_key_without_them()
    {
        Assert.Equal("بحث…", Small.Translate("Search…"));
        Assert.Equal("بحث...", Small.Translate("Search..."));
    }

    [Fact]
    public void A_part_that_is_a_key_is_translated_inside_a_pattern()
    {
        Assert.Equal("التكرار: الكل", Small.Translate("Repeat: All"));
        Assert.Equal("التكرار: One", Small.Translate("Repeat: One")); // not a key: kept
    }

    [Fact]
    public void A_number_pattern_takes_only_numbers()
    {
        Assert.Equal("12 عنصر", Small.Translate("12 items"));
        Assert.Equal("1,204 عنصر", Small.Translate("1,204 items"));
        Assert.Equal("عناصر المشغل", Small.Translate("Player items"));
        Assert.Equal("Many items", Small.Translate("Many items"));
    }

    [Fact]
    public void Lines_are_translated_one_by_one()
    {
        Assert.Equal("فتح\nإغلاق\nOther", Small.Translate("Open\nClose\nOther"));
    }

    [Fact]
    public void A_key_that_spans_lines_is_found_as_a_whole()
    {
        Assert.Equal("تعذّر فتح:\nclip.mkv", Small.Translate("Can't open:\nclip.mkv"));
    }

    [Fact]
    public void A_missing_file_gives_no_translation() =>
        Assert.Equal("Search", Translator.FromFile(Path.Combine(Path.GetTempPath(), "no-such-strings.json")).Translate("Search"));

    [Fact]
    public void The_shipped_table_translates_its_own_keys()
    {
        var lines = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(RealFile))!;
        var arabic = Translator.FromFile(RealFile);
        Assert.All(lines.Where(p => !p.Key.Contains('{')), p => Assert.Equal(p.Value, arabic.Translate(p.Key)));
        Assert.All(lines, p => Assert.False(string.IsNullOrWhiteSpace(p.Value), $"empty Arabic for '{p.Key}'"));
    }

    [Fact]
    public void The_shipped_table_has_the_could_not_open_message()
    {
        var arabic = Translator.FromFile(RealFile);
        var shown = arabic.Translate("VLC couldn't open:\nclip.mkv");
        Assert.NotEqual("VLC couldn't open:", shown.Split('\n')[0]);
        Assert.EndsWith("\nclip.mkv", shown);
    }
}
