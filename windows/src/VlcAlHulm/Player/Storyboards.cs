using System.Runtime.InteropServices.WindowsRuntime;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using VlcAlHulm.Engine;
using VlcAlHulm.Settings;
using Windows.Graphics.Imaging;

namespace VlcAlHulm.Player;

/// <summary>Where a storyboard's pictures are: cell i is at column i % Columns, row i / Columns of the sprite.</summary>
internal sealed record StoryboardIndex(int Count, long IntervalMs, int Columns, int CellWidth, int CellHeight, string Sprite)
{
    /// <summary>The cell shown for a time: the one whose stretch holds it.</summary>
    public int CellAt(long timeMs) => (int)Math.Clamp(timeMs / Math.Max(1, IntervalMs), 0, Count - 1);
}

/// <summary>
/// Plan 1 note 3: a storyboard per local file, like YouTube's: one picture every max(2 s, length / 100),
/// at most 160x90, packed in one JPEG with its index in %LocalAppData%\VlcAlHulm\storyboards, keyed by the
/// file's path, size and modified time, so opening the file again reads it instead of making it again.
/// </summary>
internal static class Storyboards
{
    public const int CellMaxWidth = 160, CellMaxHeight = 90, Columns = 10;

    public static string Folder { get; } = Path.Combine(SettingsStore.Folder, "storyboards");

    /// <summary>Null for anything that is not a local file.</summary>
    public static string? Key(string source)
    {
        if (Uri.TryCreate(source, UriKind.Absolute, out var uri) && !uri.IsFile) return null;
        var file = new FileInfo(source);
        if (!file.Exists) return null;
        var text = $"{file.FullName.ToUpperInvariant()}|{file.Length}|{file.LastWriteTimeUtc.Ticks}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..24].ToLowerInvariant();
    }

    public static long Interval(long lengthMs) => Math.Max(2000, lengthMs / 100);

    public static StoryboardIndex? Load(string key)
    {
        var index = Path.Combine(Folder, key + ".json");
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

    public static async Task<StoryboardIndex?> BuildAsync(PlayerEngine engine, string path, string key, long lengthMs, CancellationToken token)
    {
        var interval = Interval(lengthMs);
        var count = (int)Math.Max(1, Math.Ceiling(lengthMs / (double)interval));
        var times = Enumerable.Range(0, count).Select(i => i * interval).ToList();
        var grab = await engine.GrabFramesAsync(path, times, CellMaxWidth, CellMaxHeight, token);
        if (grab is null || token.IsCancellationRequested || grab.Frames.All(f => f is null)) return null;

        // A frame that did not come borrows the one before it, so the cells stay in step with the times.
        var (w, h) = (grab.Width, grab.Height);
        var columns = Math.Min(Columns, grab.Frames.Count);
        var rows = (grab.Frames.Count + columns - 1) / columns;
        var stride = columns * w * 4;
        var sprite = new byte[stride * rows * h];
        byte[]? last = grab.Frames.FirstOrDefault(f => f is not null);
        for (var i = 0; i < grab.Frames.Count; i++)
        {
            var frame = grab.Frames[i] ?? last!;
            last = frame;
            var (x, y) = (i % columns * w, i / columns * h);
            for (var line = 0; line < h; line++)
                Buffer.BlockCopy(frame, line * w * 4, sprite, (y + line) * stride + x * 4, w * 4);
        }

        Directory.CreateDirectory(Folder);
        var spritePath = Path.Combine(Folder, key + ".jpg");
        using (var bitmap = SoftwareBitmap.CreateCopyFromBuffer(sprite.AsBuffer(), BitmapPixelFormat.Bgra8, columns * w, rows * h, BitmapAlphaMode.Ignore))
        using (var output = File.Create(spritePath).AsRandomAccessStream())
        {
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, output);
            encoder.SetSoftwareBitmap(bitmap);
            await encoder.FlushAsync();
        }
        var index = new StoryboardIndex(grab.Frames.Count, interval, columns, w, h, spritePath);
        await File.WriteAllTextAsync(Path.Combine(Folder, key + ".json"), JsonSerializer.Serialize(index), CancellationToken.None);
        return index;
    }
}
