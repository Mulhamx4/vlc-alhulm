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
        if (_miniClosed || _engine.CurrentSource is not { } source || !File.Exists(source)) return;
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
        ShowFolderSummary(button, entry);
        ShowCardFacts(button, entry);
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

    /// <summary>A frame of the video or the album art from the Windows thumbnail cache; null when Windows
    /// has only an icon for the file.</summary>
    internal static async Task<ImageSource?> ShellPictureAsync(string path, uint size)
    {
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(path);
            var mode = Glyphs.ForEntry(false, path) == "music" ? ThumbnailMode.MusicView : ThumbnailMode.VideosView;
            using var thumbnail = await file.GetThumbnailAsync(mode, size, ThumbnailOptions.UseCurrentScale);
            if (thumbnail is not { Type: ThumbnailType.Image }) return null;
            var bitmap = new BitmapImage { DecodePixelWidth = (int)size };
            await bitmap.SetSourceAsync(thumbnail);
            return bitmap;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or ArgumentException)
        {
            return null;
        }
    }

    // ── Plan 1 note 21: a folder's row says what it holds before it is opened. ──
    private readonly Dictionary<string, (DateTime Written, FolderSummary? Summary)> _folderSummaries = new(StringComparer.OrdinalIgnoreCase);

    private void ShowFolderSummary(Button button, MediaEntry entry)
    {
        if (button.FindName("FolderDetail") is TextBlock detail) detail.Visibility = Visibility.Collapsed;
        if (button.FindName("ThumbBadge") is VIcon badge) badge.Visibility = Visibility.Collapsed;
        if (button.Content is UIElement content) content.Opacity = 1;
        if (!entry.IsFolder || entry.Path.StartsWith("vlc-", StringComparison.Ordinal)) return;
        if (button.FindName("ThumbIcon") is VIcon icon) icon.Glyph = "folder";
        _ = SummarizeAsync(button, entry);
    }

    /// <summary>Counted off the UI thread, and again only when the folder's time changes (something added or taken out).</summary>
    private async Task SummarizeAsync(Button button, MediaEntry entry)
    {
        var written = Directory.GetLastWriteTimeUtc(entry.Path);
        if (!_folderSummaries.TryGetValue(entry.Path, out var known) || known.Written != written)
        {
            var summary = await Task.Run(() => Library.Library.Summarize(entry.Path));
            known = (written, summary);
            _folderSummaries[entry.Path] = known;
        }
        if (!ReferenceEquals(button.Tag, entry) || known.Summary is not { } s) return;

        if (button.FindName("ThumbIcon") is VIcon icon) icon.Glyph = s.HasMedia || s.Empty ? "folder" : "folders";
        if (button.FindName("ThumbBadge") is VIcon badge && s.HasMedia)
        {
            badge.Glyph = s.Videos >= s.Songs ? "video" : "music";
            badge.Visibility = Visibility.Visible;
        }
        // An empty folder still opens, but reads as one with nothing in it.
        if (button.Content is UIElement content) content.Opacity = s.Empty ? 0.5 : 1;
        if (button.FindName("FolderDetail") is TextBlock detail)
        {
            detail.Text = FolderDetail(s);
            detail.Visibility = Visibility.Visible;
        }
    }

    internal static string FolderDetail(FolderSummary s)
    {
        if (s.Empty) return Loc.T("Empty");
        static string Count(int n, string one, string many) => string.Format(Loc.T(n == 1 ? one : many), n);
        var parts = new List<string>();
        if (s.Videos > 0) parts.Add(Count(s.Videos, "{0} video", "{0} videos"));
        if (s.Songs > 0) parts.Add(Count(s.Songs, "{0} song", "{0} songs"));
        if (s.Folders > 0) parts.Add(Count(s.Folders, "{0} folder", "{0} folders"));
        return string.Join(" · ", parts);
    }

    private async Task LoadThumbnailAsync(Button button, Image thumb, MediaEntry entry, uint size)
    {
        Perf.Mark("thumb-start");
        var source = await ShellPictureAsync(entry.Path, size);
        Perf.Mark("thumb", source is null ? 0 : 1);
        _thumbnails[ThumbKey(entry.Path, size)] = source;
        // The row may have been recycled for another item while this loaded.
        if (ReferenceEquals(button.Tag, entry)) thumb.Source = source;
    }
}
