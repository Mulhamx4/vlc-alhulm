using VlcAlHulm.Settings;

namespace VlcAlHulm.Tests;

public class SettingsStoreTests
{
    private static string Model => Path.Combine(AppContext.BaseDirectory, "Assets", "settings.json");

    private static SettingsStore Store(TestFolder folder) => new(folder.Path, Model);

    [Fact]
    public void The_shipped_model_loads_with_unique_ids()
    {
        using var folder = new TestFolder();
        var rows = Store(folder).Model.Groups.SelectMany(g => g.Categories).SelectMany(c => c.Sections).SelectMany(s => s.Rows).ToList();
        Assert.True(rows.Count > 200, $"{rows.Count} rows");
        var ids = rows.Where(r => r.Id.Length > 0).Select(r => r.Id).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
    }

    [Fact]
    public void An_unchanged_setting_reads_as_the_design_default()
    {
        using var folder = new TestFolder();
        var store = Store(folder);
        Assert.Equal("Errors only", store.String("global/log-details"));
        Assert.True(store.Bool("global/save-a-log"));
    }

    [Fact]
    public void A_change_is_saved_raised_and_read_back()
    {
        using var folder = new TestFolder();
        var store = Store(folder);
        var raised = new List<string>();
        store.Changed += (_, id) => raised.Add(id);
        store.Set("global/log-details", "Everything (debug)");
        store.Set("my/number", 0.25);
        Assert.Equal(["global/log-details", "my/number"], raised);
        var again = Store(folder);
        Assert.Equal("Everything (debug)", again.String("global/log-details"));
        Assert.Equal(0.25, again.Number("my/number"));
    }

    [Fact]
    public void Reset_brings_the_defaults_back_and_says_everything_changed()
    {
        using var folder = new TestFolder();
        var store = Store(folder);
        store.Set("global/save-a-log", false);
        string? raised = null;
        store.Changed += (_, id) => raised = id;
        store.Reset();
        Assert.Equal("*", raised);
        Assert.True(store.Bool("global/save-a-log"));
        Assert.True(Store(folder).Bool("global/save-a-log"));
    }

    [Fact]
    public void Wrong_kinds_read_as_empty_not_an_error()
    {
        using var folder = new TestFolder();
        var store = Store(folder);
        store.Set("x", "text");
        Assert.False(store.Bool("x"));
        Assert.Equal(7, store.Number("x", 7));
        Assert.Null(store.Numbers("x"));
        Assert.Equal("", store.String("never/set"));
    }

    [Fact]
    public void A_damaged_file_means_defaults()
    {
        using var folder = new TestFolder();
        File.WriteAllText(folder.File("settings.json"), "[1, 2");
        Assert.Equal("Errors only", Store(folder).String("global/log-details"));
    }
}

public class LogTests
{
    [Theory]
    [InlineData(@"C:\Users\someone\Videos\Private\clip.mp4", "clip.mp4")]
    [InlineData(@"\\server\share\films\clip.mkv", "clip.mkv")]
    [InlineData("file:///C:/Users/someone/Music/song.mp3", "song.mp3")]
    [InlineData("clip.mp4", "clip.mp4")]
    [InlineData(null, "")]
    public void A_path_is_written_as_its_file_name(string? path, string written) => Assert.Equal(written, Log.Name(path));

    [Fact]
    public void Messages_lose_their_folders_but_keep_line_numbers()
    {
        var before = LogToTemp.Text().Length;
        Log.Warn("test", @"Could not read C:\Users\someone\Secret place\a b.json:line 3");
        var added = LogToTemp.Text()[before..];
        Assert.Contains("WARN  [test] Could not read a b.json:line 3", added);
        Assert.DoesNotContain("Secret place", added);
        Assert.DoesNotContain("someone", added);
    }

    [Fact]
    public void Below_the_chosen_level_nothing_is_written()
    {
        Assert.True(Log.Wants(Log.Level.Warn));
        Assert.False(Log.Wants(Log.Level.Info));
        Assert.False(Log.Wants(Log.Level.Debug));
    }
}
