using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage;
using Windows.Storage.FileProperties;

namespace VlcAlHulm;

/// <summary>
/// "Player - Music" (Figma 4767:23726): an audio file shows its cover and "Title - Artist"
/// instead of the empty video surface. A visualizer, when one is chosen, takes the place back.
/// </summary>
public sealed partial class MainWindow
{
    private bool _musicShown;

    private void ShowMusic(string source)
    {
        _musicShown = File.Exists(source) && Library.Library.IsPlayable(source) && !Library.Library.IsVideo(source)
            && _settings.String("audio/visualizer") is "" or "Disabled";
        MusicView.Visibility = _musicShown ? Visibility.Visible : Visibility.Collapsed;
        MusicCover.Source = null;
        MusicBackdrop.Source = null;
        MiniCover.Source = null;
        if (!_musicShown) return;
        MusicTitle.Text = Path.GetFileNameWithoutExtension(source);
        _ = LoadMusicAsync(source);
    }

    private async Task LoadMusicAsync(string source)
    {
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(source);
            var music = await file.Properties.GetMusicPropertiesAsync();
            var title = music.Title.Length > 0 ? music.Title : Path.GetFileNameWithoutExtension(source);
            var artist = music.Artist.Length > 0 ? music.Artist : music.AlbumArtist;
            if (!IsCurrent(source)) return;
            MusicTitle.Text = string.IsNullOrEmpty(artist) ? title : $"{title} - {artist}";

            using var art = await file.GetThumbnailAsync(ThumbnailMode.MusicView, 1024, ThumbnailOptions.ResizeThumbnail);
            // An icon means the file has no cover: the music glyph stays.
            if (art is not { Type: ThumbnailType.Image } || !IsCurrent(source)) return;
            var cover = new BitmapImage { DecodePixelWidth = 1024 };
            await cover.SetSourceAsync(art);
            // The backdrop is the same picture decoded tiny and stretched: the scaling blurs it,
            // the design's 20px layer blur + 50px background blur, without an effects library.
            art.Seek(0);
            var backdrop = new BitmapImage { DecodePixelWidth = 20 };
            await backdrop.SetSourceAsync(art);
            if (!IsCurrent(source)) return;
            MusicCover.Source = cover;
            MiniCover.Source = cover;
            MusicBackdrop.Source = backdrop;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or ArgumentException)
        {
            // No tags or cover: the file name and the music glyph stay.
        }
    }

    private bool IsCurrent(string source) => _musicShown && string.Equals(source, _engine.CurrentSource, StringComparison.OrdinalIgnoreCase);
}
