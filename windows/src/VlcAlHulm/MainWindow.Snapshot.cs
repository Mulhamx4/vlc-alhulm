using Microsoft.UI.Xaml;
using VlcAlHulm.Controls;
using VlcAlHulm.Player;
using Windows.Graphics.Imaging;

namespace VlcAlHulm;

// Plan 1 note 6: the snapshot, as Settings › Video › Snapshots says.
public sealed partial class MainWindow
{
    private bool _snapshotting;

    /// <summary>
    /// The current frame: libvlc writes a PNG to a temporary file, which is then saved in the chosen folder,
    /// name and format, turned like the picture on screen, copied if asked, and shown on the card.
    /// </summary>
    private async Task SnapshotAsync()
    {
        if (_engine.CurrentSource is not { } source || _snapshotting) return;
        _snapshotting = true;
        var raw = Path.Combine(Path.GetTempPath(), $"VlcAlHulm-snapshot-{Guid.NewGuid():N}.png");
        try
        {
            var (width, height) = SnapshotSize();
            if (!await Task.Run(() => _engine.TakeSnapshot(raw, width, height)) || !File.Exists(raw))
            {
                await ShowMessageAsync("Snapshot", "There is no video picture to save.");
                return;
            }
            var folder = _settings.String("video/save-to") is { Length: > 0 } chosen ? chosen : SnapshotFiles.DefaultFolder;
            var prefix = _settings.String("video/file-name-prefix") is { Length: > 0 } typed ? typed
                : Uri.TryCreate(source, UriKind.Absolute, out var uri) && !uri.IsFile ? uri.Host
                : Path.GetFileNameWithoutExtension(source);
            string path;
            try
            {
                Directory.CreateDirectory(folder);
                path = SnapshotFiles.NextPath(folder, SnapshotFiles.SafeName(prefix),
                    SnapshotFiles.Extension(_settings.String("video/format")), _settings.Bool("video/number-files-sequentially"));
                await SnapshotFiles.SaveAsync(raw, path, SnapshotFlip(), SnapshotRotation());
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                Log.Warn("snapshot", "A snapshot could not be saved.", e);
                await ShowMessageAsync("Snapshot", $"{Loc.T("The snapshot could not be saved in this folder.")}\n{folder}\n{e.Message}");
                return;
            }
            if (_settings.Bool("video/show-a-preview-after-capture"))
            {
                // In full screen the bars float over the bottom of the video.
                SnapshotPreview.Margin = new Thickness(16, 16, 16, _fullscreen ? 96 : 16);
                await SnapshotPreview.ShowAsync(path, Loc.Arabic);
            }
            if (_settings.Bool("video/also-copy-to-clipboard") && !await SnapshotFiles.CopyAsync(path))
            {
                ShowFeedback(new Feedback("snapshot", Loc.T("Not copied: the clipboard is busy")));
            }
        }
        finally
        {
            _snapshotting = false;
            if (File.Exists(raw)) File.Delete(raw);
        }
    }

    /// <summary>
    /// "Same as video": libvlc's own size. "Window size": the picture as large as it is drawn in the window,
    /// in pixels, so its shape is kept.
    /// </summary>
    private (uint Width, uint Height) SnapshotSize()
    {
        if (_settings.String("video/size") != "Window size") return (0, 0);
        var (videoWidth, videoHeight) = _engine.VideoSize;
        var scale = Root.XamlRoot?.RasterizationScale ?? 1;
        // The surface before its turn (ApplyVideoTransform swaps its sides for a quarter turn).
        var (surfaceWidth, surfaceHeight) = (Video.ActualWidth * scale, Video.ActualHeight * scale);
        if (videoWidth == 0 || videoHeight == 0 || surfaceWidth <= 0 || surfaceHeight <= 0) return (0, 0);
        var fit = Math.Min(surfaceWidth / videoWidth, surfaceHeight / videoHeight);
        return ((uint)Math.Max(1, Math.Round(videoWidth * fit)), (uint)Math.Max(1, Math.Round(videoHeight * fit)));
    }

    private BitmapFlip SnapshotFlip() => _flip switch
    {
        "Horizontal" => BitmapFlip.Horizontal,
        "Vertical" => BitmapFlip.Vertical,
        _ => BitmapFlip.None,
    };

    /// <summary>The surface's rotation is clockwise, like BitmapRotation's.</summary>
    private BitmapRotation SnapshotRotation() => _rotation switch
    {
        90 => BitmapRotation.Clockwise90Degrees,
        180 => BitmapRotation.Clockwise180Degrees,
        270 => BitmapRotation.Clockwise270Degrees,
        _ => BitmapRotation.None,
    };
}
