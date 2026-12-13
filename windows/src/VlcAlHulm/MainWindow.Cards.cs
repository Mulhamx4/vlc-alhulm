using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using VlcAlHulm.Controls;
using VlcAlHulm.Library;
using Windows.Storage;

namespace VlcAlHulm;

/// <summary>
/// Plan 1 Y6, the library like a YouTube page: each grid card shows its length on the picture's corner and
/// its folder and date under a two-line title (the watch bar is drawn by DecorateMediaItem from
/// <see cref="ProgressStore"/>), and "Continue watching" lists the videos stopped part-way above the
/// library's top folder, the one stopped last first.
/// </summary>
public sealed partial class MainWindow
{
    private const int ShelfSize = 12;
    private readonly Dictionary<string, (DateTime Written, long Ms)> _durations = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _durationGate = new(1, 1); // one file read at a time: cards come in dozens
    private List<MediaEntry> _shelf = [];

    /// <summary>The folder and date under a grid card's title, and its length; nothing in the list views.</summary>
    private void ShowCardFacts(Button button, MediaEntry entry)
    {
        if (button.FindName("CardDetail") is not TextBlock detail) return;
        var duration = button.FindName("ThumbDuration") as Border;
        if (duration is not null) duration.Visibility = Visibility.Collapsed;
        detail.Text = "";
        if (entry.Path.StartsWith("vlc-", StringComparison.Ordinal)) return;

        DateTime written;
        try
        {
            written = entry.IsFolder ? Directory.GetLastWriteTime(entry.Path) : File.GetLastWriteTime(entry.Path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return;
        }
        if (written.Year < 1980) return; // the 1601 Windows gives for a path that isn't there
        var date = written.ToString("d MMM yyyy", Loc.Arabic ? CultureInfo.GetCultureInfo("ar-AE") : CultureInfo.InvariantCulture);
        detail.Text = entry.IsFolder ? date : $"{Path.GetFileName(Path.GetDirectoryName(entry.Path))} · {date}";

        if (entry.IsFolder || duration is null || !Library.Library.IsPlayable(entry.Path)) return;
        if (_durations.TryGetValue(entry.Path, out var known) && known.Written == written)
        {
            ShowDuration(duration, known.Ms);
            return;
        }
        _ = LoadDurationAsync(button, duration, entry, written);
    }

    private async Task LoadDurationAsync(Button button, Border duration, MediaEntry entry, DateTime written)
    {
        await _durationGate.WaitAsync();
        long ms;
        try
        {
            ms = await WindowsDurationAsync(entry.Path);
            // Files Windows can't read (mkv without a codec pack, for one) are asked of libvlc.
            if (ms <= 0) ms = (await _engine.ParseAsync(entry.Path))?.Duration ?? 0;
        }
        finally
        {
            _durationGate.Release();
        }
        _durations[entry.Path] = (written, ms);
        if (ReferenceEquals(button.Tag, entry)) ShowDuration(duration, ms); // the card may show another file by now
    }

    private static async Task<long> WindowsDurationAsync(string path)
    {
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(path);
            var length = Library.Library.IsVideo(path)
                ? (await file.Properties.GetVideoPropertiesAsync()).Duration
                : (await file.Properties.GetMusicPropertiesAsync()).Duration;
            return (long)length.TotalMilliseconds;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or ArgumentException)
        {
            return 0;
        }
    }

    /// <summary>YouTube's way: 4:05, 1:02:09.</summary>
    private static void ShowDuration(Border duration, long ms)
    {
        if (ms <= 0 || duration.Child is not TextBlock text) return;
        var time = TimeSpan.FromMilliseconds(ms);
        text.Text = time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{time:mm\\:ss}" : $"{(int)time.TotalMinutes}:{time:ss}";
        duration.Visibility = Visibility.Visible;
    }

    /// <summary>Shown on the videos library's top folder with no search typed, when anything was stopped part-way.</summary>
    private void RefreshContinueShelf()
    {
        var root = Library.Library.Root(MediaKind.Video);
        var atTop = _section == Section.Videos && SearchBox.Text.Trim().Length == 0
            && string.Equals(Path.TrimEndingDirectorySeparator(_folder), Path.TrimEndingDirectorySeparator(root), StringComparison.OrdinalIgnoreCase);
        _shelf = atTop
            ? _progress.InProgress().Where(p => Library.Library.IsVideo(p) && File.Exists(p)).Take(ShelfSize)
                .Select(p => new MediaEntry(p, Path.GetFileName(p), false)).ToList()
            : [];
        ContinueItems.ItemsSource = _shelf;
        ContinueShelf.Visibility = _shelf.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Back in the library: what was just watched moves its bar and the shelf.</summary>
    private void RefreshWatchState()
    {
        RememberProgress();
        RefreshContinueShelf();
        if (MediaGrid.ItemsSourceView is not { } items) return;
        for (var i = 0; i < items.Count; i++)
        {
            if (MediaGrid.TryGetElement(i) is Button button) DecorateMediaItem(button);
        }
    }
}
