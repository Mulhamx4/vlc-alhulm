using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using VlcAlHulm.Controls;
using VlcAlHulm.Engine;
using VlcAlHulm.Library;
using VlcAlHulm.Settings;
using DispatcherQueueTimer = Microsoft.UI.Dispatching.DispatcherQueueTimer;

namespace VlcAlHulm.Player;

/// <summary>
/// Settings › Playback › "Continue where you left off", for a file that was stopped part-way:
/// Always jumps back there as it opens; Ask shows "You've watched till 00:45:08 already. · Continue
/// Watching" (Figma "continue" 2107:5627), a 52px pill at the bottom of the video, while the file plays
/// from the start; Never does neither. The pill leaves after a few seconds, on a click, or when another
/// file opens or the player is left. Plan 5, C3: its own class, given only what it uses.
/// </summary>
/// <param name="root">Gives the theme's brushes and the UI thread.</param>
/// <param name="videoHost">The pill goes over it, in the same grid cell.</param>
/// <param name="inPlayer">Whether the player page is showing (the pill is not shown elsewhere).</param>
internal sealed class ResumePill(FrameworkElement root, FrameworkElement videoHost, SettingsStore settings, ProgressStore progress,
    PlayerEngine engine, Func<bool> inPlayer)
{
    private const string Setting = "playback/continue-where-you-left-off";
    private static readonly TimeSpan ShownFor = TimeSpan.FromSeconds(10);

    private Border? _pill;
    private TextBlock? _text;
    private DispatcherQueueTimer? _timer;
    private double _fraction; // saved progress of the file just opened, until its length is known
    private long _at;         // where Continue Watching jumps to (ms)

    /// <summary>Called as <paramref name="source"/> opens: remembers its saved progress, if any.</summary>
    public void Offer(string source)
    {
        Hide();
        _fraction = settings.String(Setting) == "Never" ? 0 : progress.ResumeAt(source);
    }

    /// <summary>The saved fraction becomes a time once the length is known.</summary>
    public void ShowWhenReady(long length)
    {
        if (_fraction <= 0 || length <= 0) return;
        _at = (long)(_fraction * length);
        _fraction = 0;
        if (settings.String(Setting) != "Ask")
        {
            engine.SeekTo(_at); // "Always"
            return;
        }
        if (!inPlayer()) return;

        // Built fresh each time, so it takes the current theme and accent.
        if (_pill?.Parent is Panel old) old.Children.Remove(_pill);
        var pill = _pill = Build();
        var time = MainWindow.Format(_at);
        // The time is semibold inside the sentence, in whichever language the sentence is shown.
        var sentence = Loc.T($"You’ve watched till {time} already.");
        var at = sentence.IndexOf(time, StringComparison.Ordinal);
        _text!.Inlines.Clear();
        if (at < 0)
        {
            _text.Inlines.Add(new Run { Text = sentence });
        }
        else
        {
            _text.Inlines.Add(new Run { Text = sentence[..at] });
            _text.Inlines.Add(new Run { Text = time, FontWeight = FontWeights.SemiBold });
            _text.Inlines.Add(new Run { Text = sentence[(at + time.Length)..] });
        }
        pill.Visibility = Visibility.Visible;

        _timer ??= CreateTimer();
        _timer.Stop();
        _timer.Start();
    }

    public void Hide()
    {
        _fraction = 0;
        _timer?.Stop();
        if (_pill is not null) _pill.Visibility = Visibility.Collapsed;
    }

    private DispatcherQueueTimer CreateTimer()
    {
        var timer = root.DispatcherQueue.CreateTimer();
        timer.Interval = ShownFor;
        timer.IsRepeating = false;
        timer.OnTick(Hide);
        return timer;
    }

    /// <summary>519x52, radius 16, #191919 at 95%; 20px left, 10px elsewhere, 60px between text and button.</summary>
    private Border Build()
    {
        _text = Ui.Text(root, "", "Text.Heading", 16);
        _text.TextTrimming = TextTrimming.None;

        var label = Ui.Text(root, "Continue Watching", "FG.B1", 14, semibold: true);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        var resume = new Button
        {
            Style = Ui.S("PlainButton"), Height = 32, Padding = new Thickness(8, 0, 8, 0),
            CornerRadius = new CornerRadius(6), Background = Ui.B(root, "Accent.Main"),
            VerticalContentAlignment = VerticalAlignment.Center, Content = label,
        };
        AutomationProperties.SetName(resume, "Continue Watching");
        resume.Click += (_, _) =>
        {
            engine.SeekTo(_at);
            Hide();
        };

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 60, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(_text);
        row.Children.Add(resume);

        var pill = new Border
        {
            Height = 52, CornerRadius = new CornerRadius(16), Padding = new Thickness(20, 10, 10, 10),
            Background = Ui.B(root, "BG.A3Transparent"), Child = row, Visibility = Visibility.Collapsed,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 24),
        };
        AutomationProperties.SetName(pill, "Continue Watching prompt");

        // Over the video, in the same cell as the video surface.
        if (videoHost.Parent is Grid host)
        {
            Grid.SetRow(pill, Grid.GetRow(videoHost));
            Grid.SetColumn(pill, Grid.GetColumn(videoHost));
            host.Children.Add(pill);
        }
        return pill;
    }
}
