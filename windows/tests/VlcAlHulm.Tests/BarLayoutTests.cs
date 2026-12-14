using VlcAlHulm.Player;

namespace VlcAlHulm.Tests;

public class BarLayoutTests
{
    private static readonly HashSet<string> Known =
        ["menu", "sidebar", "location", "filename", "artist", "fullscreen", "previous", "play", "next", "seek", "volume",
         "audio", "subtitles", "snapshot", "autoplay", "settings", "queue", "shuffle", "repeat", "stop", BarLayout.Spacer, BarLayout.Divider];

    [Fact]
    public void Serialize_then_parse_gives_the_same_layout()
    {
        foreach (var profile in new[] { "Video", "Music", "Stream" })
        {
            var layout = BarLayout.For(profile);
            Assert.True(BarLayout.Parse(layout.Serialize(), Known).SameAs(layout), profile);
        }
    }

    [Fact]
    public void Parse_drops_unknown_ids_and_second_copies_but_keeps_repeated_spacers()
    {
        var layout = BarLayout.Parse("menu,ghost,spacer,spacer,menu|play,divider,divider|play,seek", Known);
        Assert.Equal(["menu", "spacer", "spacer"], layout[0]);
        Assert.Equal(["play", "divider", "divider"], layout[1]);
        Assert.Equal(["seek"], layout[2]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("menu,play")]
    [InlineData("a|b")]
    [InlineData("a|b|c|d")]
    public void Unreadable_text_gives_the_default(string text) =>
        Assert.True(BarLayout.Parse(text, Known).SameAs(BarLayout.Default));

    [Fact]
    public void Move_within_a_strip_lands_before_the_target()
    {
        var layout = BarLayout.Default;
        layout.Move(2, 0, 2, 3); // "previous" before "seek"
        Assert.Equal(["play", "next", "previous", "seek"], layout[2].Take(4));
    }

    [Fact]
    public void Move_between_strips()
    {
        var layout = BarLayout.Default;
        layout.Move(2, layout[2].IndexOf("queue"), 1, 0);
        Assert.Equal(["queue"], layout[1]);
        Assert.DoesNotContain("queue", layout[2]);
    }

    [Fact]
    public void Insert_adds_an_item_once_but_spacers_and_dividers_again()
    {
        var layout = BarLayout.Default;
        layout.Insert("play", 1, 0);
        Assert.Empty(layout[1]);
        layout.Insert("shuffle", 1, 99);
        layout.Insert(BarLayout.Spacer, 1, 0);
        layout.Insert(BarLayout.Spacer, 1, 0);
        Assert.Equal(["spacer", "spacer", "shuffle"], layout[1]);
    }

    [Fact]
    public void Clone_is_independent()
    {
        var layout = BarLayout.Default;
        var copy = layout.Clone();
        copy.RemoveAt(2, 0);
        Assert.False(copy.SameAs(layout));
        Assert.True(layout.SameAs(BarLayout.Default));
    }

    [Fact]
    public void The_profiles_differ_as_the_design_says()
    {
        Assert.True(BarLayout.For("Music").Contains("shuffle"));
        Assert.False(BarLayout.For("Music").Contains("subtitles"));
        Assert.True(BarLayout.For("Stream").Contains("stop"));
        Assert.False(BarLayout.For("Stream").Contains("next"));
        Assert.True(BarLayout.For("anything else").SameAs(BarLayout.Default));
    }
}
