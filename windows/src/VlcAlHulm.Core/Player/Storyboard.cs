using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace VlcAlHulm.Player;

/// <summary>Where a storyboard's pictures are: cell i is at column i % Columns, row i / Columns of the sprite.</summary>
public sealed record StoryboardIndex(int Count, long IntervalMs, int Columns, int CellWidth, int CellHeight, string Sprite)
{
    /// <summary>The cell shown for a time: the one whose stretch holds it.</summary>
    public int CellAt(long timeMs) => (int)Math.Clamp(timeMs / Math.Max(1, IntervalMs), 0, Count - 1);
}

/// <summary>
/// Plan 1 note 3, the arithmetic of a storyboard (plan 5, C7: in Core, with tests): one picture every
/// max(2 s, length / 100), at most 160x90, ten to a row in one sprite, keyed by the file's path, size and
/// modified time. The app grabs the frames and writes the JPEG (Player/Storyboards.cs).
/// </summary>
public static class StoryboardLayout
{
    public const int CellMaxWidth = 160, CellMaxHeight = 90, Columns = 10;

    /// <summary>Null for anything that is not a local file that exists.</summary>
    public static string? Key(string source)
    {
        if (Uri.TryCreate(source, UriKind.Absolute, out var uri) && !uri.IsFile) return null;
        var file = new FileInfo(source);
        if (!file.Exists) return null;
        var text = $"{file.FullName.ToUpperInvariant()}|{file.Length}|{file.LastWriteTimeUtc.Ticks}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..24].ToLowerInvariant();
    }

    public static long Interval(long lengthMs) => Math.Max(2000, lengthMs / 100);

    /// <summary>The times of the pictures: 0, then every <see cref="Interval"/>, up to the end.</summary>
    public static List<long> Times(long lengthMs)
    {
        var interval = Interval(lengthMs);
        var count = (int)Math.Max(1, Math.Ceiling(lengthMs / (double)interval));
        return [.. Enumerable.Range(0, count).Select(i => i * interval)];
    }

    /// <summary>
    /// The frames (BGRA, <paramref name="width"/> x <paramref name="height"/>) packed into one sprite, up to
    /// ten to a row. A frame that did not come borrows the one before it (the first borrows the first that
    /// came), so the cells stay in step with the times. Null when no frame came.
    /// </summary>
    public static (byte[] Pixels, int Columns, int Rows)? Pack(IReadOnlyList<byte[]?> frames, int width, int height)
    {
        var last = frames.FirstOrDefault(f => f is not null);
        if (last is null) return null;
        var columns = Math.Min(Columns, frames.Count);
        var rows = (frames.Count + columns - 1) / columns;
        var stride = columns * width * 4;
        var sprite = new byte[stride * rows * height];
        for (var i = 0; i < frames.Count; i++)
        {
            var frame = frames[i] ?? last;
            last = frame;
            var (x, y) = (i % columns * width, i / columns * height);
            for (var line = 0; line < height; line++)
                Buffer.BlockCopy(frame, line * width * 4, sprite, (y + line) * stride + x * 4, width * 4);
        }
        return (sprite, columns, rows);
    }

    /// <summary>The saved index for <paramref name="key"/> in <paramref name="folder"/>; null when missing, damaged or its sprite is gone.</summary>
    public static StoryboardIndex? Load(string folder, string key)
    {
        var index = Path.Combine(folder, key + ".json");
        try
        {
            if (!File.Exists(index)) return null;
            var read = JsonSerializer.Deserialize<StoryboardIndex>(File.ReadAllText(index));
            return read is { Count: > 0 } && File.Exists(read.Sprite) ? read : null;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return null; // made again
        }
    }
}
