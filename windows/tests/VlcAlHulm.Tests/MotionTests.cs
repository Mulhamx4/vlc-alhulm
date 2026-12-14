using VlcAlHulm.Player;

namespace VlcAlHulm.Tests;

public class MotionTests
{
    [Fact]
    public void A_press_that_hardly_moves_stays_a_click()
    {
        var drag = new DragThrow();
        drag.Begin(new Vec(100, 100));
        Assert.False(drag.Move(new Vec(102, 102), 0.05, threshold: 5));
        Assert.False(drag.Moved);
        Assert.True(drag.Move(new Vec(104, 102), 0.06, threshold: 5));
        Assert.True(drag.Moved);
    }

    [Fact]
    public void The_throw_speed_comes_from_the_last_100_ms()
    {
        var drag = new DragThrow();
        drag.Begin(new Vec(0, 0));
        drag.Move(new Vec(10, 0), 0.10, 5);  // slow start, dropped once older than 100 ms
        drag.Move(new Vec(30, 0), 0.20, 5);
        drag.Move(new Vec(80, 40), 0.25, 5);
        var v = drag.Velocity(0.26);
        // Samples older than 100 ms are dropped: only 0.20 s (30, 0) and 0.25 s (80, 40) are left.
        Assert.Equal(1000, v.X, 6); // (80 - 30) / 0.05
        Assert.Equal(800, v.Y, 6);  // (40 - 0) / 0.05
    }

    [Fact]
    public void Held_still_before_letting_go_is_no_throw()
    {
        var drag = new DragThrow();
        drag.Begin(new Vec(0, 0));
        drag.Move(new Vec(50, 0), 0.05, 5);
        Assert.Equal(default, drag.Velocity(0.2));
    }

    [Fact]
    public void A_throw_lands_in_the_corner_it_heads_for()
    {
        var corners = new Dictionary<string, Vec>
        {
            ["top-left"] = new(16, 16), ["top-right"] = new(784, 16), ["bottom-left"] = new(16, 559), ["bottom-right"] = new(784, 559),
        };
        // Let go near the top-left, thrown hard to the right and down.
        var landing = Fling.Landing(new Vec(100, 100), new Vec(4000, 3000));
        Assert.Equal("bottom-right", Fling.NearestCorner(landing, c => corners[c]));
        // Let go there without a throw: the nearest corner.
        Assert.Equal("top-left", Fling.NearestCorner(Fling.Landing(new Vec(100, 100), default), c => corners[c]));
    }

    [Theory]
    [InlineData(50, 50)]
    [InlineData(0, 0)]
    [InlineData(100, 100)]
    public void Inside_the_edges_the_band_does_nothing(double value, double expected) =>
        Assert.Equal(expected, RubberBand.Band(value, 0, 100, 800));

    [Fact]
    public void Past_an_edge_the_band_gives_less_than_the_pull_and_never_its_full_size()
    {
        var once = RubberBand.Band(-100, 0, 100, 800);
        Assert.InRange(once, -55, -1);           // follows, but less than 0.55 of the way
        Assert.True(RubberBand.Band(-1000, 0, 100, 800) > -800);
        Assert.True(RubberBand.Band(-1000, 0, 100, 800) < once); // further pull, further out
        Assert.Equal(-RubberBand.Band(-100, 0, 100, 800) + 100, RubberBand.Band(200, 0, 100, 800), 6); // same both sides
    }

    [Fact]
    public void The_spring_settles_on_the_target_soon_and_without_a_big_bounce()
    {
        var spring = new Spring { Position = new Vec(0, 0), Target = new Vec(300, 0), Velocity = new Vec(0, 0) };
        var furthest = 0.0;
        var frames = 0;
        while (!spring.Step(1 / 60.0) && frames < 600)
        {
            frames++;
            furthest = Math.Max(furthest, spring.Position.X);
        }
        Assert.Equal(new Vec(300, 0), spring.Position);
        Assert.InRange(frames, 10, 90);          // under a second and a half at 60 fps
        Assert.InRange(furthest, 300, 300 * 1.05); // overshoots by under 5 %
    }

    [Fact]
    public void The_spring_starts_at_the_throw_speed()
    {
        var spring = new Spring { Position = new Vec(0, 0), Target = new Vec(0, 0), Velocity = new Vec(1000, 0) };
        spring.Step(1 / 60.0);
        Assert.True(spring.Position.X > 5, $"moved {spring.Position.X}");
    }
}
