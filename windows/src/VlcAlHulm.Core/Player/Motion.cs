namespace VlcAlHulm.Player;

// Plan 5, C3 + C7 (plan 4, U4): the mini player's and the floating mini window's motion, without WinUI, so the
// in-app card and the window share one throw, one rubber band and one spring, and tests can step them.

/// <summary>A point or a speed, in pixels (per second).</summary>
public readonly record struct Vec(double X, double Y)
{
    public static Vec operator +(Vec a, Vec b) => new(a.X + b.X, a.Y + b.Y);
    public static Vec operator -(Vec a, Vec b) => new(a.X - b.X, a.Y - b.Y);
    public static Vec operator *(Vec a, double k) => new(a.X * k, a.Y * k);

    public double DistanceSquared(Vec other) => (X - other.X) * (X - other.X) + (Y - other.Y) * (Y - other.Y);
}

/// <summary>
/// One press, drag and let go: a press that moves less than a threshold stays a click; the last 100 ms of the
/// drag give the speed it was thrown at. Times are seconds from the press.
/// </summary>
public sealed class DragThrow
{
    private const double Window = 0.1;  // the speed is measured over the last 100 ms
    private const double Stale = 0.08;  // held still this long before letting go: no throw
    private readonly List<(double Time, Vec At)> _trail = [];
    private Vec _pressedAt;

    /// <summary>The pointer went further than the threshold: this is a drag, not a click.</summary>
    public bool Moved { get; private set; }

    public void Begin(Vec at)
    {
        _pressedAt = at;
        Moved = false;
        _trail.Clear();
        _trail.Add((0, at));
    }

    /// <summary>False while the pointer is still within <paramref name="threshold"/> of the press (counted along x and y).</summary>
    public bool Move(Vec at, double now, double threshold)
    {
        if (!Moved && Math.Abs(at.X - _pressedAt.X) + Math.Abs(at.Y - _pressedAt.Y) < threshold) return false;
        Moved = true;
        _trail.Add((now, at));
        _trail.RemoveAll(s => now - s.Time > Window);
        return true;
    }

    /// <summary>The speed at <paramref name="now"/>; nothing when the pointer was held still before letting go.</summary>
    public Vec Velocity(double now)
    {
        if (_trail.Count < 2 || now - _trail[^1].Time >= Stale) return default;
        var (t0, p0) = _trail[0];
        var (t1, p1) = _trail[^1];
        var span = Math.Max(t1 - t0, 0.008);
        return (p1 - p0) * (1 / span);
    }
}

/// <summary>Where a throw ends: the corner nearest where it would stop if it slid on, as Apple's picture in picture projects a throw.</summary>
public static class Fling
{
    public const double Projection = 0.18;
    public static readonly string[] Corners = ["top-left", "top-right", "bottom-left", "bottom-right"];

    public static Vec Landing(Vec position, Vec velocity) => position + velocity * Projection;

    public static string NearestCorner(Vec landing, Func<string, Vec> cornerAt) =>
        Corners.MinBy(c => cornerAt(c).DistanceSquared(landing))!;
}

/// <summary>Past the edges a drag follows less and less (iOS's rubber band: 0.55 of the distance, easing off).</summary>
public static class RubberBand
{
    public static double Band(double value, double min, double max, double dimension)
    {
        if (value < min) return min - Stretch(min - value, dimension);
        if (value > max) return max + Stretch(value - max, dimension);
        return value;
    }

    private static double Stretch(double past, double dimension) => (1 - 1 / (past * 0.55 / Math.Max(dimension, 1) + 1)) * dimension;
}

/// <summary>
/// A damped spring in two dimensions, stepped each frame: settles softly without a big bounce, starts at the
/// throw's speed, and can be caught at any moment (Position is always where it is drawn).
/// </summary>
public sealed class Spring
{
    private const double Stiffness = 280;     // per second squared
    private const double DampingRatio = 0.86; // under 1: a small settle, no wobble

    public Vec Position { get; set; }
    public Vec Target { get; set; }
    public Vec Velocity { get; set; }

    /// <summary>Moves on by <paramref name="dt"/> seconds; true once it has come to rest on the target.</summary>
    public bool Step(double dt)
    {
        var damping = 2 * DampingRatio * Math.Sqrt(Stiffness);
        for (var left = dt; left > 1e-9; left -= 1.0 / 240)
        {
            var h = Math.Min(left, 1.0 / 240);
            var accel = (Position - Target) * -Stiffness - Velocity * damping;
            Velocity += accel * h;
            Position += Velocity * h;
        }
        var rest = Math.Abs(Position.X - Target.X) < 0.5 && Math.Abs(Position.Y - Target.Y) < 0.5
            && Math.Abs(Velocity.X) < 8 && Math.Abs(Velocity.Y) < 8;
        if (rest) { Position = Target; Velocity = default; }
        return rest;
    }
}
