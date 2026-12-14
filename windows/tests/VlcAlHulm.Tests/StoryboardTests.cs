using System.Text.Json;
using VlcAlHulm.Player;

namespace VlcAlHulm.Tests;

public class StoryboardTests
{
    [Theory]
    [InlineData(60_000, 2000)]        // a minute: the 2 s floor
    [InlineData(1_000_000, 10_000)]   // past 200 s: length / 100
    [InlineData(7_200_000, 72_000)]   // two hours
    public void One_picture_every_2_s_or_every_hundredth(long length, long interval) =>
        Assert.Equal(interval, StoryboardLayout.Interval(length));

    [Fact]
    public void The_times_start_at_zero_and_cover_the_length()
    {
        Assert.Equal([0, 2000, 4000, 6000, 8000], StoryboardLayout.Times(9_000));
        Assert.Equal(100, StoryboardLayout.Times(1_000_000).Count);
        Assert.Equal([0], StoryboardLayout.Times(500)); // at least one
    }

    [Fact]
    public void A_time_shows_the_cell_whose_stretch_holds_it()
    {
        var index = new StoryboardIndex(5, 2000, 10, 160, 90, "x.jpg");
        Assert.Equal(0, index.CellAt(0));
        Assert.Equal(0, index.CellAt(1999));
        Assert.Equal(1, index.CellAt(2000));
        Assert.Equal(4, index.CellAt(60_000)); // past the end: the last
        Assert.Equal(0, index.CellAt(-5));
    }

    /// <summary>A 2x1 BGRA frame filled with one byte value.</summary>
    private static byte[] Frame(byte value) => Enumerable.Repeat(value, 2 * 1 * 4).ToArray();

    [Fact]
    public void Frames_are_packed_ten_to_a_row()
    {
        var frames = Enumerable.Range(1, 12).Select(i => (byte[]?)Frame((byte)i)).ToList();
        var (pixels, columns, rows) = StoryboardLayout.Pack(frames, 2, 1)!.Value;
        Assert.Equal((10, 2), (columns, rows));
        var stride = columns * 2 * 4;
        Assert.Equal(1, pixels[0]);                 // cell 0 at row 0, column 0
        Assert.Equal(10, pixels[9 * 8]);            // cell 9 at row 0, column 9
        Assert.Equal(11, pixels[stride]);           // cell 10 starts row 1
        Assert.Equal(12, pixels[stride + 8]);
        Assert.Equal(0, pixels[stride + 2 * 8]);    // nothing after the last cell
    }

    [Fact]
    public void A_short_clip_has_one_row_as_wide_as_its_frames()
    {
        var (_, columns, rows) = StoryboardLayout.Pack([Frame(1), Frame(2), Frame(3)], 2, 1)!.Value;
        Assert.Equal((3, 1), (columns, rows));
    }

    [Fact]
    public void A_missing_frame_borrows_the_one_before_and_the_first_borrows_the_first_that_came()
    {
        var (pixels, _, _) = StoryboardLayout.Pack([null, Frame(7), null, Frame(9)], 2, 1)!.Value;
        Assert.Equal([7, 7, 7, 9], Enumerable.Range(0, 4).Select(i => (int)pixels[i * 8]));
    }

    [Fact]
    public void No_frame_at_all_gives_no_storyboard() => Assert.Null(StoryboardLayout.Pack([null, null], 2, 1));

    [Fact]
    public void The_key_follows_the_file_and_changes_when_it_does()
    {
        using var folder = new TestFolder();
        var file = Path.Combine(folder.Path, "clip.mp4");
        File.WriteAllText(file, "one");
        var first = StoryboardLayout.Key(file);
        Assert.NotNull(first);
        Assert.Equal(24, first!.Length);
        Assert.Equal(first, StoryboardLayout.Key(file));
        File.WriteAllText(file, "longer");
        Assert.NotEqual(first, StoryboardLayout.Key(file));
    }

    [Fact]
    public void Streams_and_missing_files_have_no_key()
    {
        Assert.Null(StoryboardLayout.Key("https://example.com/video.mp4"));
        Assert.Null(StoryboardLayout.Key(Path.Combine(Path.GetTempPath(), "no-such-clip.mp4")));
    }

    [Fact]
    public void A_saved_index_reads_back_and_a_bad_one_is_made_again()
    {
        using var folder = new TestFolder();
        var sprite = Path.Combine(folder.Path, "k.jpg");
        File.WriteAllText(sprite, "jpeg");
        var index = new StoryboardIndex(3, 2000, 3, 160, 90, sprite);
        File.WriteAllText(Path.Combine(folder.Path, "k.json"), JsonSerializer.Serialize(index));
        Assert.Equal(index, StoryboardLayout.Load(folder.Path, "k"));

        Assert.Null(StoryboardLayout.Load(folder.Path, "missing"));
        File.WriteAllText(Path.Combine(folder.Path, "bad.json"), "{ not json");
        Assert.Null(StoryboardLayout.Load(folder.Path, "bad"));
        File.Delete(sprite);
        Assert.Null(StoryboardLayout.Load(folder.Path, "k")); // the picture is gone
    }
}
