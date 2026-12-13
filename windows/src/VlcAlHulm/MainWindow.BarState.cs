using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using VlcAlHulm.Controls;
using VlcAlHulm.Engine;
using VlcAlHulm.Motion;
using VlcAlHulm.Player;
using VlcAlHulm.Settings;

namespace VlcAlHulm;

// Plan 1, note 10: the bar follows what the playing file offers. Dynamic (the default) hides an item that
// can do nothing now (no subtitles, one audio track, no chapters, one file, no picture, a live stream);
// Fixed keeps every item where it is and greys those out. Customize Player shows them all and holds the choice.
public sealed partial class MainWindow
{
    private const string BarModeKey = "player/bar-mode";
    private const string ButtonSizeKey = "player/button-size";
    private const string TimeKey = "player/time-display";
    private const string Dynamic = "Dynamic", Fixed = "Fixed";
    private static readonly string[] ConditionalItems = ["subtitles", "audio", "chapters", "previous", "next", "shuffle", "snapshot", "pip", "speed"];

    /// <summary>Plan 1 note 14's options for the bars, set in Customize Player: the first choice is the default.</summary>
    private static readonly (string Key, string Name, string[] Choices)[] BarOptions =
    [
        (BarModeKey, "Bar items", [Dynamic, Fixed]),
        (ButtonSizeKey, "Button size", ["Normal", "Compact"]),
        (TimeKey, "Time", ["Elapsed", "Remaining", "Both"]),
    ];

    /// <summary>Options changed in the open Customize Player dialog, stored only on Save.</summary>
    private readonly Dictionary<string, string> _editOptions = [];
    private readonly HashSet<string> _hiddenItems = [];

    private string StoredOption(string key)
    {
        var choices = BarOptions.First(o => o.Key == key).Choices;
        var stored = _settings.String(key);
        return choices.Contains(stored) ? stored : choices[0];
    }

    /// <summary>The option in force: the dialog's choice while it is open, else the stored one.</summary>
    private string BarOption(string key) => _editOptions.TryGetValue(key, out var value) ? value : StoredOption(key);

    private string BarMode => BarOption(BarModeKey);
    private bool CompactButtons => BarOption(ButtonSizeKey) == "Compact";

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

    /// <summary>The options in Customize Player: a labelled choice each, applied to the bars at once.</summary>
    private StackPanel BarOptionsRow(Action<string, string> pick)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 24, Margin = new Thickness(10, 4, 10, 0) };
        foreach (var (key, name, choices) in BarOptions)
        {
            var label = Ui.Text(Root, name, "FG.A2");
            label.VerticalAlignment = VerticalAlignment.Center;
            var choice = Kit.Segmented(Root, name, choices, BarOption(key), value => pick(key, value));
            choice.Width = 92 * choices.Length;
            if (key == BarModeKey) ToolTipService.SetToolTip(choice, Loc.T("Dynamic hides the items the playing file can't use; Fixed greys them out."));
            row.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { label, choice } });
        }
        return row;
    }

    private long _shownTime, _shownLength;

    /// <summary>The two time boxes: elapsed and length, remaining and length, or elapsed and remaining.</summary>
    private void ShowTimes(long time, long length)
    {
        _shownTime = time;
        _shownLength = length;
        var remaining = "-" + Format(Math.Max(0, length - time));
        var mode = BarOption(TimeKey);
        CurrentTime.Text = mode == "Remaining" ? remaining : Format(time);
        Duration.Text = mode == "Both" ? remaining : Format(length);
    }
}
