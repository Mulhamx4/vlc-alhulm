using VlcAlHulm.Library;
using MediaLibrary = VlcAlHulm.Library.Library;

namespace VlcAlHulm.Tests;

public class ProgressStoreTests
{
    [Fact]
    public void A_position_is_kept_and_read_back_from_the_file()
    {
        using var folder = new TestFolder();
        new ProgressStore(folder.Path).Set(@"C:\v\a.mp4", 0.42);
        var again = new ProgressStore(folder.Path);
        Assert.Equal(0.42, again.Get(@"c:\V\A.MP4")); // paths match whatever their case
        Assert.Equal(0.42, again.ResumeAt(@"C:\v\a.mp4"));
    }

    [Fact]
    public void Past_ninety_percent_a_file_is_watched_and_starts_from_the_beginning()
    {
        using var folder = new TestFolder();
        var store = new ProgressStore(folder.Path);
        store.Set("a", 0.93);
        Assert.Equal(1, store.Get("a"));
        Assert.Equal(0, store.ResumeAt("a"));
        Assert.DoesNotContain("a", store.InProgress());
        store.Set("a", 0); // opened again and left at once: still watched
        Assert.Equal(1, store.Get("a"));
    }

    [Fact]
    public void A_barely_started_file_is_forgotten()
    {
        using var folder = new TestFolder();
        var store = new ProgressStore(folder.Path);
        store.Set("a", 0.5);
        store.Set("a", 0.005);
        Assert.Equal(0, store.Get("a"));
    }

    [Fact]
    public void Continue_watching_lists_the_one_stopped_last_first()
    {
        using var folder = new TestFolder();
        var store = new ProgressStore(folder.Path);
        store.Set("a", 0.2);
        store.Set("b", 0.3);
        store.Set("a", 0.4);
        Assert.Equal(["a", "b"], store.InProgress());
    }

    [Fact]
    public void Only_the_last_500_are_kept()
    {
        using var folder = new TestFolder();
        var store = new ProgressStore(folder.Path);
        for (var i = 0; i < 501; i++) store.Set($"f{i}", 0.5);
        Assert.Equal(0, store.Get("f0"));
        Assert.Equal(0.5, store.Get("f500"));
    }

    [Fact]
    public void A_damaged_file_starts_empty()
    {
        using var folder = new TestFolder();
        File.WriteAllText(folder.File("progress.json"), "{ not json");
        Assert.Empty(new ProgressStore(folder.Path).InProgress());
    }
}

public class PlaylistStoreTests
{
    [Fact]
    public void A_taken_name_gets_a_number()
    {
        using var folder = new TestFolder();
        var store = new PlaylistStore(folder.Path);
        store.Create("Cool Songs", null, []);
        Assert.Equal("cool songs (2)", store.Create("cool songs", null, []).Name); // as typed, numbered
        Assert.Equal("Cool Songs (3)", store.UniqueName("Cool Songs"));
        Assert.Equal("New Playlist", store.UniqueName("   "));
    }

    [Fact]
    public void Files_are_added_once_and_kept_after_a_restart()
    {
        using var folder = new TestFolder();
        var store = new PlaylistStore(folder.Path);
        var list = store.Create("Mix", null, ["a.mp3", "A.MP3", "b.mp3"]);
        store.AddFiles(list, ["b.mp3", "c.mp3"]);
        store.RemoveFile(list, "A.mp3");
        Assert.Equal(["b.mp3", "c.mp3"], new PlaylistStore(folder.Path).Find("mix")!.Items);
    }

    [Fact]
    public void Rename_keeps_the_name_unique_and_delete_removes()
    {
        using var folder = new TestFolder();
        var store = new PlaylistStore(folder.Path);
        var one = store.Create("One", null, []);
        var two = store.Create("Two", null, []);
        store.Rename(two, "One");
        Assert.Equal("One (2)", two.Name);
        store.Delete(one);
        Assert.Equal(["One (2)"], new PlaylistStore(folder.Path).Items.Select(p => p.Name));
    }

    [Fact]
    public void Export_writes_an_extended_m3u()
    {
        using var folder = new TestFolder();
        var list = new Playlist { Name = "Mix", Items = [@"C:\m\a.mp3", @"C:\m\b.mp3"] };
        var path = folder.File("mix.m3u");
        PlaylistStore.Export(list, path);
        var lines = File.ReadAllLines(path);
        Assert.Equal("#EXTM3U", lines[0]);
        Assert.Contains(@"C:\m\a.mp3", lines);
        Assert.Contains(@"C:\m\b.mp3", lines);
    }

    [Fact]
    public void A_damaged_file_starts_empty_and_writes_a_warning()
    {
        using var folder = new TestFolder();
        File.WriteAllText(folder.File("playlists.json"), "{}");
        Assert.Empty(new PlaylistStore(folder.Path).Items);
        Assert.Contains("The playlists could not be read", LogToTemp.Text());
    }
}

public class RecentStoreTests
{
    [Fact]
    public void The_last_opened_comes_first_once()
    {
        using var folder = new TestFolder();
        var store = new RecentStore(folder.Path);
        store.Add("a");
        store.Add("b");
        store.Add("A");
        Assert.Equal(["A", "b"], new RecentStore(folder.Path).Items);
    }

    [Fact]
    public void Only_the_last_100_are_kept()
    {
        using var folder = new TestFolder();
        var store = new RecentStore(folder.Path);
        for (var i = 0; i < 105; i++) store.Add($"f{i}");
        Assert.Equal(100, store.Items.Count);
        Assert.Equal("f104", store.Items[0]);
        Assert.False(store.Contains("f4"));
    }

    [Fact]
    public void Remove_and_clear()
    {
        using var folder = new TestFolder();
        var store = new RecentStore(folder.Path);
        store.Add("a");
        store.Add("b");
        store.Remove("A");
        Assert.Equal(["b"], store.Items);
        store.Clear();
        Assert.Empty(new RecentStore(folder.Path).Items);
    }
}

public class ExternalTrackStoreTests
{
    [Fact]
    public void Added_subtitles_are_kept_per_video()
    {
        using var folder = new TestFolder();
        var subtitle = folder.File("a.en.srt");
        var gone = folder.File("deleted.srt");
        File.WriteAllText(subtitle, "");
        new ExternalTrackStore("subtitles.json", folder.Path).Set([(@"C:\v\a.mp4", [subtitle, gone])]);
        var again = new ExternalTrackStore("subtitles.json", folder.Path);
        Assert.Equal([subtitle], again.For(@"c:\v\A.mp4")); // a file deleted since is left out
        Assert.Empty(again.For(@"C:\v\b.mp4"));
        again.Set([(@"C:\v\a.mp4", [])]);
        Assert.Empty(new ExternalTrackStore("subtitles.json", folder.Path).For(@"C:\v\a.mp4"));
    }
}

public class LibraryTests
{
    [Fact]
    public void A_folder_lists_its_folders_then_its_files_by_name_and_only_media_of_the_kind()
    {
        using var folder = new TestFolder();
        Directory.CreateDirectory(folder.File("b shows"));
        Directory.CreateDirectory(folder.File("A films"));
        foreach (var name in new[] { "z.mkv", "a.mp4", "song.mp3", "notes.txt" }) File.WriteAllText(folder.File(name), "");
        var videos = MediaLibrary.List(folder.Path, MediaKind.Video);
        Assert.Equal(["A films", "b shows", "a.mp4", "z.mkv"], videos.Select(e => e.Name));
        Assert.Equal([true, true, false, false], videos.Select(e => e.IsFolder));
        Assert.Equal(["A films", "b shows", "song.mp3"], MediaLibrary.List(folder.Path, MediaKind.Music).Select(e => e.Name));
    }

    [Fact]
    public void A_missing_folder_lists_nothing() =>
        Assert.Empty(MediaLibrary.List(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")), MediaKind.Video));

    [Fact]
    public void Summarize_counts_folders_videos_and_songs()
    {
        using var folder = new TestFolder();
        Directory.CreateDirectory(folder.File("sub"));
        foreach (var name in new[] { "a.mp4", "b.MKV", "c.flac", "d.txt" }) File.WriteAllText(folder.File(name), "");
        Assert.Equal(new FolderSummary(1, 2, 1), MediaLibrary.Summarize(folder.Path));
    }

    [Theory]
    [InlineData("a.MP4", true)]
    [InlineData("a.flac", true)]
    [InlineData("a.srt", false)]
    [InlineData("a", false)]
    public void IsPlayable(string path, bool playable) => Assert.Equal(playable, MediaLibrary.IsPlayable(path));
}
