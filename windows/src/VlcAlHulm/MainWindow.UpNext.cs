using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using VlcAlHulm.Controls;
using VlcAlHulm.Player;
using VlcAlHulm.Settings;
using Windows.Storage;
using Windows.Storage.FileProperties;

namespace VlcAlHulm;

// Plan 1, Y5: at the end of a file the next one is offered in a card with a 5-second count, and an
// Autoplay switch in the bar, as on YouTube. Autoplay is Settings › Playback › "Stop after each item"
// the other way round, so the one choice is kept in one place.
public sealed partial class MainWindow
{
    private const string StopAfterEach = "playback/stop-after-each-item";
    private string? _upNext;

    private bool Autoplay => !_settings.Bool(StopAfterEach);

    private void WireUpNext()
    {
        UpNextPreview.PlayNow += (_, _) =>
        {
            var next = _upNext;
            _upNext = null;
            if (next is not null) Play(next, _queue);
        };
        UpNextPreview.Cancelled += (_, _) => _upNext = null;
    }

    /// <summary>The end of a file with <paramref name="next"/> to come: offered in the card while Autoplay is on.</summary>
    /// <returns>False when Autoplay is off, so the caller ends playback as at the end of the list.</returns>
    private bool MoveOn(string next)
    {
        if (!Autoplay) return false;
        _upNext = next;
        PlaceUpNext();
        UpNextPreview.Show(DisplayName(next), Loc.Arabic);
        _ = LoadUpNextPictureAsync(next);
        return true;
    }

    /// <summary>Above the controls while they float over the video and are shown, so they never cover its buttons.</summary>
    private void PlaceUpNext()
    {
        var bars = BarsFloat && BottomBars.Visibility == Visibility.Visible ? BottomBars.ActualHeight : 0;
        UpNextPreview.Margin = new Thickness(16, 16, 16, 16 + bars);
    }

    /// <summary>Anything played by hand replaces the offer.</summary>
    private void CancelUpNext()
    {
        _upNext = null;
        UpNextPreview.Hide();
    }

    private async Task LoadUpNextPictureAsync(string path)
    {
        if (!File.Exists(path)) return;
        var picture = await WindowsThumbnailAsync(path) ?? await GrabbedFrameAsync(path);
        if (picture is not null && _upNext == path) UpNextPreview.SetPicture(picture);
    }

    /// <summary>The picture Windows keeps for the file, when it has one (not just an icon).</summary>
    private static async Task<ImageSource?> WindowsThumbnailAsync(string path)
    {
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(path);
            using var thumbnail = await file.GetThumbnailAsync(ThumbnailMode.VideosView, 300, ThumbnailOptions.ResizeThumbnail);
            if (thumbnail is not { Type: ThumbnailType.Image }) return null;
            var bitmap = new BitmapImage { DecodePixelWidth = 560 };
            await bitmap.SetSourceAsync(thumbnail);
            return bitmap;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Otherwise a frame read by the engine: ten seconds in, or the first one for a shorter file.</summary>
    private async Task<ImageSource?> GrabbedFrameAsync(string path)
    {
        foreach (var at in new long[] { 10_000, 0 })
        {
            var grab = await _engine.GrabFramesAsync(path, [at], 560, 316, CancellationToken.None);
            if (grab is not { Frames: [{ } pixels] }) continue;
            for (var i = 3; i < pixels.Length; i += 4) pixels[i] = 0xFF; // libvlc leaves alpha unset
            var bitmap = new WriteableBitmap(grab.Width, grab.Height);
            using (var stream = System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.AsStream(bitmap.PixelBuffer)) stream.Write(pixels);
            bitmap.Invalidate();
            return bitmap;
        }
        return null;
    }

    // ───────────────────────────── The bar switch ─────────────────────────────

    private Border? _autoplayTrack;
    private Ellipse? _autoplayKnob;

    /// <summary>A small switch, like YouTube's: on, the knob sits at the end in the accent colour.</summary>
    private Button AutoplaySwitch()
    {
        _autoplayTrack = new Border { Width = 30, Height = 18, CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1.5) };
        _autoplayKnob = new Ellipse { Width = 12, Height = 12, Margin = new Thickness(3, 0, 3, 0), VerticalAlignment = VerticalAlignment.Center };
        var face = new Grid { FlowDirection = FlowDirection.LeftToRight, Children = { _autoplayTrack, _autoplayKnob } };
        var button = new Button { Style = Ui.S("IconButton"), Content = face };
        ToolTipService.SetToolTip(button, Loc.T("Autoplay"));
        AutomationProperties.SetName(button, Loc.T("Autoplay"));
        button.Click += (_, _) =>
        {
            _settings.Set(StopAfterEach, Autoplay); // on becomes "stop after each item"
            ApplySetting(StopAfterEach);
            ShowFeedback(new Feedback("next", $"{Loc.T("Autoplay")}: {Loc.T(Autoplay ? "On" : "Off")}"));
        };
        ShowAutoplayState();
        return button;
    }

    private void ShowAutoplayState()
    {
        if (_autoplayTrack is null || _autoplayKnob is null) return;
        var on = Autoplay;
        _autoplayTrack.Background = on ? Ui.B(Root, "Accent.Main") : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        _autoplayTrack.BorderBrush = on ? Ui.B(Root, "Accent.Main") : Ui.B(Root, "FG.A2");
        _autoplayKnob.Fill = on ? new SolidColorBrush(Microsoft.UI.Colors.White) : Ui.B(Root, "FG.A2");
        _autoplayKnob.HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        if (_barTools.TryGetValue("autoplay", out var tool)) AutomationProperties.SetItemStatus(tool, on ? "On" : "Off");
        if (!on) CancelUpNext();
    }
}
