using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace VlcAlHulm;

/// <summary>
/// Flip and rotate (plan 1, note 8; plan 6, W2): a transform on the video surface itself, so they apply at
/// once, without reopening the file, and with hardware decoding kept. (libvlc's transform filter needed a
/// reopen and software decoding, and did not change the picture here.)
/// </summary>
public sealed partial class MainWindow
{
    private string _flip = "None"; // None | Horizontal | Vertical
    private int _rotation;         // 0, 90, 180, 270

    private void SetFlip(string flip)
    {
        _flip = flip;
        _rotation = 0;
        ApplyVideoTransform();
    }

    private void SetRotation(int degrees)
    {
        _rotation = ((degrees % 360) + 360) % 360;
        if (_rotation != 0) _flip = "None";
        ApplyVideoTransform();
    }

    private void VideoHost_SizeChanged(object sender, SizeChangedEventArgs e) => ApplyVideoTransform();

    /// <summary>
    /// The surface fills the host; for a quarter turn it takes the host's height as its width (and the
    /// other way round), so libvlc fits the picture to the turned shape, and turning it fills the host again.
    /// </summary>
    private void ApplyVideoTransform()
    {
        var (w, h) = (VideoHost.ActualWidth, VideoHost.ActualHeight);
        if (w <= 0 || h <= 0) return;
        var quarter = _rotation is 90 or 270;
        var (vw, vh) = quarter ? (h, w) : (w, h);
        Video.Width = vw;
        Video.Height = vh;
        Canvas.SetLeft(Video, (w - vw) / 2);
        Canvas.SetTop(Video, (h - vh) / 2);
        Video.RenderTransform = _flip == "None" && _rotation == 0 ? null : new CompositeTransform
        {
            ScaleX = _flip == "Horizontal" ? -1 : 1,
            ScaleY = _flip == "Vertical" ? -1 : 1,
            Rotation = _rotation,
        };
    }
}
