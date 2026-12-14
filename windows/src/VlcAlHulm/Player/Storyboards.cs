using System.Runtime.InteropServices.WindowsRuntime;
using System.Text.Json;
using VlcAlHulm.Engine;
using VlcAlHulm.Settings;
using Windows.Graphics.Imaging;

namespace VlcAlHulm.Player;

/// <summary>
/// Plan 1 note 3: a storyboard per local file, like YouTube's: one picture every max(2 s, length / 100),
/// at most 160x90, packed in one JPEG with its index in %LocalAppData%\VlcAlHulm\storyboards, keyed by the
/// file's path, size and modified time, so opening the file again reads it instead of making it again.
/// </summary>
internal static class Storyboards
{
    public static string Folder { get; } = Path.Combine(SettingsStore.Folder, "storyboards");

    // The arithmetic (times, cells, packing, key, reading the index) is Core's StoryboardLayout, with tests.
    public static string? Key(string source) => StoryboardLayout.Key(source);

    public static StoryboardIndex? Load(string key) => StoryboardLayout.Load(Folder, key);

    public static async Task<StoryboardIndex?> BuildAsync(PlayerEngine engine, string path, string key, long lengthMs, CancellationToken token)
    {
        var times = StoryboardLayout.Times(lengthMs);
        var grab = await engine.GrabFramesAsync(path, times, StoryboardLayout.CellMaxWidth, StoryboardLayout.CellMaxHeight, token);
        if (grab is null || token.IsCancellationRequested) return null;
        var (w, h) = (grab.Width, grab.Height);
        if (StoryboardLayout.Pack(grab.Frames, w, h) is not var (sprite, columns, rows)) return null;

        Directory.CreateDirectory(Folder);
        var spritePath = Path.Combine(Folder, key + ".jpg");
        using (var bitmap = SoftwareBitmap.CreateCopyFromBuffer(sprite.AsBuffer(), BitmapPixelFormat.Bgra8, columns * w, rows * h, BitmapAlphaMode.Ignore))
        using (var output = File.Create(spritePath).AsRandomAccessStream())
        {
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, output);
            encoder.SetSoftwareBitmap(bitmap);
            await encoder.FlushAsync();
        }
        var index = new StoryboardIndex(grab.Frames.Count, StoryboardLayout.Interval(lengthMs), columns, w, h, spritePath);
        await File.WriteAllTextAsync(Path.Combine(Folder, key + ".json"), JsonSerializer.Serialize(index), CancellationToken.None);
        return index;
    }
}
