using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using VlcAlHulm.Controls;
using VlcAlHulm.Library;
using Windows.Storage;
using Windows.Storage.FileProperties;

namespace VlcAlHulm;

/// <summary>
/// The 32px picture of a library row (Figma "media" 2404:9167): a frame of the video, or the
/// album art, from the Windows thumbnail cache, with how far it was watched as an accent bar.
/// Rows without a picture keep their icon.
/// </summary>
public sealed partial class MainWindow
{
    private readonly ProgressStore _progress = new();
    private readonly Dictionary<string, ImageSource?> _thumbnails = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Stores how far the current file got, before another one is opened or the app closes.</summary>
    private void RememberProgress()
    {
        if (_engine.CurrentSource is not { } source || !File.Exists(source)) return;
        var length = _engine.Length;
        if (length > 0) _progress.Set(source, (double)_engine.Time / length);
    }

    private void DecorateMediaItem(Button button)
    {
        if (button.Tag is not MediaEntry entry || button.FindName("Thumb") is not Image thumb
            || button.FindName("ThumbProgress") is not Border bar || button.FindName("ThumbBox") is not Grid box) return;

        var fraction = entry.IsFolder ? 0 : _progress.Get(entry.Path);
        var width = box.Width; // 32 in the list, 252 in the grid
        bar.Width = width * fraction;
        bar.Visibility = fraction > 0 ? Visibility.Visible : Visibility.Collapsed;

        thumb.Source = null;
        if (entry.IsFolder || entry.Path.StartsWith("vlc-", StringComparison.Ordinal) || !File.Exists(entry.Path)) return;
        var size = width > 64 ? 256u : 64u;
        if (_thumbnails.TryGetValue(ThumbKey(entry.Path, size), out var cached))
        {
            thumb.Source = cached;
            return;
        }
        _ = LoadThumbnailAsync(button, thumb, entry, size);
    }

    private static string ThumbKey(string path, uint size) => $"{path}|{size}";

    private async Task LoadThumbnailAsync(Button button, Image thumb, MediaEntry entry, uint size)
    {
        ImageSource? source = null;
        Perf.Mark("thumb-start");
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(entry.Path);
            var mode = Glyphs.ForEntry(false, entry.Path) == "music" ? ThumbnailMode.MusicView : ThumbnailMode.VideosView;
            using var thumbnail = await file.GetThumbnailAsync(mode, size, ThumbnailOptions.UseCurrentScale);
            // An icon means Windows has no picture of its own for the file: keep ours.
            if (thumbnail is { Type: ThumbnailType.Image })
            {
                var bitmap = new BitmapImage { DecodePixelWidth = (int)size };
                await bitmap.SetSourceAsync(thumbnail);
                source = bitmap;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or ArgumentException)
        {
            // No thumbnail: the row keeps its icon.
        }
        Perf.Mark("thumb", source is null ? 0 : 1);
        _thumbnails[ThumbKey(entry.Path, size)] = source;
        // The row may have been recycled for another item while this loaded.
        if (ReferenceEquals(button.Tag, entry)) thumb.Source = source;
    }
}
