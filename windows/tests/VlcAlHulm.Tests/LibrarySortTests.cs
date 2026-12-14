using VlcAlHulm.Library;

namespace VlcAlHulm.Tests;

public class LibrarySortTests
{
    private static readonly MediaEntry FolderB = new(@"C:\m\b folder", "b folder", true);
    private static readonly MediaEntry FolderA = new(@"C:\m\A folder", "A folder", true);
    private static readonly MediaEntry Apple = new(@"C:\m\z\apple.mp3", "apple.mp3", false);
    private static readonly MediaEntry Banana = new(@"C:\m\a\Banana.mp3", "Banana.mp3", false);
    private static readonly MediaEntry Cherry = new(@"C:\m\c\cherry.mp3", "cherry.mp3", false);

    private static readonly MediaEntry[] All = [Cherry, FolderB, Banana, FolderA, Apple];

    private static readonly Dictionary<string, MusicTags> Tags = new()
    {
        [Apple.Path] = new("Zed", "Second", 2, 1),
        [Banana.Path] = new("adele", "First", 1, 2),
        // Cherry: tags not read yet.
    };

    private static readonly Dictionary<string, DateTime> Times = new()
    {
        [Apple.Path] = new(2024, 1, 1), [Banana.Path] = new(2026, 1, 1), [Cherry.Path] = new(2025, 1, 1),
        [FolderA.Path] = new(2020, 1, 1), [FolderB.Path] = new(2021, 1, 1),
    };

    private static string[] Order(string order, Func<string, bool>? watched = null) =>
        [.. LibrarySort.Sort(All, order, watched ?? (_ => false), e => Times[e.Path], e => Tags.GetValueOrDefault(e.Path)).Select(e => e.Name)];

    [Fact]
    public void Folders_first_then_files_by_name_ignoring_case() =>
        Assert.Equal(["A folder", "b folder", "apple.mp3", "Banana.mp3", "cherry.mp3"], Order("Title A-Z"));

    [Fact]
    public void Title_z_to_a_keeps_folders_first() =>
        Assert.Equal(["b folder", "A folder", "cherry.mp3", "Banana.mp3", "apple.mp3"], Order("Title Z-A"));

    [Fact]
    public void Unwatched_and_watched_first()
    {
        bool Watched(string path) => path == Banana.Path;
        Assert.Equal(["A folder", "b folder", "apple.mp3", "cherry.mp3", "Banana.mp3"], Order("Unwatched First", Watched));
        Assert.Equal(["A folder", "b folder", "Banana.mp3", "apple.mp3", "cherry.mp3"], Order("Watched First", Watched));
    }

    [Fact]
    public void Newest_and_oldest_first()
    {
        Assert.Equal(["b folder", "A folder", "Banana.mp3", "cherry.mp3", "apple.mp3"], Order("Newest First"));
        Assert.Equal(["A folder", "b folder", "apple.mp3", "cherry.mp3", "Banana.mp3"], Order("Oldest First"));
    }

    [Fact]
    public void By_artist_and_album_with_untagged_files_last_and_no_crash()
    {
        Assert.Equal(["A folder", "b folder", "Banana.mp3", "apple.mp3", "cherry.mp3"], Order("Artist A-Z"));
        Assert.Equal(["A folder", "b folder", "apple.mp3", "Banana.mp3", "cherry.mp3"], Order("Artist Z-A"));
        Assert.Equal(["A folder", "b folder", "Banana.mp3", "apple.mp3", "cherry.mp3"], Order("Album A-Z"));
    }

    [Fact]
    public void By_track_and_disc_with_untagged_files_last()
    {
        Assert.Equal(["A folder", "b folder", "Banana.mp3", "apple.mp3", "cherry.mp3"], Order("Track Number Ascending"));
        Assert.Equal(["A folder", "b folder", "apple.mp3", "Banana.mp3", "cherry.mp3"], Order("Disc Number Ascending"));
        Assert.Equal(["A folder", "b folder", "Banana.mp3", "apple.mp3", "cherry.mp3"], Order("Disc Number Descending"));
    }

    [Fact]
    public void By_path() =>
        Assert.Equal(["A folder", "b folder", "Banana.mp3", "cherry.mp3", "apple.mp3"], Order("URI Ascending"));

    [Theory]
    [InlineData("Artist A-Z", true, "Artist A-Z")]
    [InlineData("Artist A-Z", false, "Title A-Z")] // music only
    [InlineData("Newest First", false, "Newest First")]
    [InlineData("", false, "Title A-Z")]
    [InlineData("Something old", true, "Title A-Z")]
    public void A_saved_order_is_kept_only_where_offered(string saved, bool music, string picked) =>
        Assert.Equal(picked, LibrarySort.Pick(saved, music));

    [Fact]
    public void Every_order_in_the_menus_sorts()
    {
        foreach (var order in LibrarySort.MusicOrders.Union(LibrarySort.VideoOrders))
        {
            var sorted = Order(order);
            Assert.Equal(5, sorted.Length);
            Assert.Equal(["A folder", "b folder"], sorted[..2].Order());
        }
    }
}
