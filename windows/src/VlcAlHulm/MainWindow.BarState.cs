using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using VlcAlHulm.Engine;
using VlcAlHulm.Motion;
using VlcAlHulm.Player;

namespace VlcAlHulm;

// Plan 1, note 10: the bar follows what the playing file offers. Dynamic (the default) hides an item that
// can do nothing now (no subtitles, one audio track, no chapters, one file, no picture, a live stream);
// Fixed keeps every item where it is and greys those out. Customize Player shows them all and holds the choice.
public sealed partial class MainWindow
{
    private const string BarModeKey = "player/bar-mode";
    private const string Dynamic = "Dynamic", Fixed = "Fixed";
    private static readonly string[] ConditionalItems = ["subtitles", "audio", "chapters", "previous", "next", "shuffle", "snapshot", "pip", "speed"];

    private string? _editBarMode;
    private readonly HashSet<string> _hiddenItems = [];

    private string BarMode => _editBarMode ?? (_settings.String(BarModeKey) == Fixed ? Fixed : Dynamic);

    /// <summary>Whether <paramref name="id"/> can do anything for what is playing now.</summary>
    private bool Available(string id)
    {
        var source = _engine.CurrentSource;
        var local = source is not null && File.Exists(source);
        return id switch
        {
            "subtitles" => _engine.SubtitleTracks.Any(t => t.Id >= 0),
            "audio" => _engine.AudioTracks.Count(t => t.Id >= 0) > 1,
            "chapters" => _engine.Chapters.Count > 0,
            "previous" or "next" or "shuffle" => _queue.Count > 1,
            // A song's cover is a video track to libvlc: a local file goes by its type instead.
            "snapshot" or "pip" => local ? Library.Library.IsVideo(source!) : _engine.VideoTracks.Any(t => t.Id >= 0),
            "speed" => local || _engine.IsSeekable,
            _ => true,
        };
    }

    /// <summary>Hides or greys the items that can do nothing now; an item that comes back fades in.</summary>
    private void ShowAvailability()
    {
        var editing = _editBars is not null;
        var bars = _editBars ?? _bars;
        var player = _mode == Mode.Player;
        // While a file opens, and once one ends, libvlc has no tracks: the items keep the last file's state
        // until the next one's tracks arrive, rather than all going and coming back.
        var loaded = _engine.State is PlaybackState.Playing or PlaybackState.Paused;
        foreach (var id in ConditionalItems)
        {
            if (!player || !bars.Contains(id)) continue;
            var element = BarElement(id);
            if (!editing && !loaded && id is not ("previous" or "next" or "shuffle")) continue;
            var usable = editing || Available(id);
            var hide = !usable && BarMode == Dynamic;
            if (element is Control control) control.IsEnabled = usable;
            if (hide == _hiddenItems.Contains(id)) continue;
            if (hide)
            {
                _hiddenItems.Add(id);
                element.Visibility = Visibility.Collapsed;
                continue;
            }
            _hiddenItems.Remove(id);
            element.Visibility = Visibility.Visible;
            var board = new Storyboard();
            MotionTokens.Add(board, element, "Opacity", 0, 1, MotionTokens.Normal, entering: true);
            board.Begin();
        }
    }

    /// <summary>The Dynamic / Fixed choice in Customize Player, kept until Save.</summary>
    private Border BarModeChoice(Action changed) =>
        Kit.Segmented(Root, "Bar items", [Dynamic, Fixed], BarMode, mode =>
        {
            _editBarMode = mode;
            changed();
        });
}
