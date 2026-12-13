using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using VlcAlHulm.Controls;
using VlcAlHulm.Settings;
using DispatcherQueueTimer = Microsoft.UI.Dispatching.DispatcherQueueTimer;

namespace VlcAlHulm;

/// <summary>
/// Settings › Playback › "Continue where you left off", for a file that was stopped part-way:
/// Always jumps back there as it opens; Ask shows "You've watched till 00:45:08 already. · Continue
/// Watching" (Figma "continue" 2107:5627), a 52px pill at the bottom of the video, while the file plays
/// from the start; Never does neither. The pill leaves after a few seconds, on a click, or when another
/// file opens or the player is left.
/// </summary>
public sealed partial class MainWindow
{
    private static readonly TimeSpan ResumeShownFor = TimeSpan.FromSeconds(10);

    private Border? _resumePill;
    private TextBlock? _resumeText;
    private DispatcherQueueTimer? _resumeTimer;
    private double _resumeFraction; // saved progress of the file just opened, until its length is known
    private long _resumeAt;         // where Continue Watching jumps to (ms)

    /// <summary>Called as <paramref name="source"/> opens: remembers its saved progress, if any.</summary>
    private void OfferResume(string source)
    {
        HideResume();
        _resumeFraction = _settings.String("playback/continue-where-you-left-off") == "Never" ? 0 : _progress.ResumeAt(source);
    }

    /// <summary>The saved fraction becomes a time once the length is known.</summary>
    private void ShowResumeWhenReady(long length)
    {
        if (_resumeFraction <= 0 || length <= 0) return;
        _resumeAt = (long)(_resumeFraction * length);
        _resumeFraction = 0;
        if (_settings.String("playback/continue-where-you-left-off") != "Ask")
        {
            _engine.SeekTo(_resumeAt); // "Always"
            return;
        }
        if (_mode != Mode.Player) return;

        // Built fresh each time, so it takes the current theme and accent.
        if (_resumePill?.Parent is Panel old) old.Children.Remove(_resumePill);
        var pill = _resumePill = BuildResumePill();
        var time = Format(_resumeAt);
        // The time is semibold inside the sentence, in whichever language the sentence is shown.
        var sentence = Loc.T($"You’ve watched till {time} already.");
        var at = sentence.IndexOf(time, StringComparison.Ordinal);
        _resumeText!.Inlines.Clear();
        if (at < 0)
        {
            _resumeText.Inlines.Add(new Run { Text = sentence });
        }
        else
        {
            _resumeText.Inlines.Add(new Run { Text = sentence[..at] });
            _resumeText.Inlines.Add(new Run { Text = time, FontWeight = FontWeights.SemiBold });
            _resumeText.Inlines.Add(new Run { Text = sentence[(at + time.Length)..] });
        }
        pill.Visibility = Visibility.Visible;

        _resumeTimer ??= CreateResumeTimer();
        _resumeTimer.Stop();
        _resumeTimer.Start();
    }

    private void HideResume()
    {
        _resumeFraction = 0;
        _resumeTimer?.Stop();
        if (_resumePill is not null) _resumePill.Visibility = Visibility.Collapsed;
    }

    private DispatcherQueueTimer CreateResumeTimer()
    {
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = ResumeShownFor;
        timer.IsRepeating = false;
        timer.Tick += (_, _) => HideResume();
        return timer;
    }

    /// <summary>519x52, radius 16, #191919 at 95%; 20px left, 10px elsewhere, 60px between text and button.</summary>
    private Border BuildResumePill()
    {
        _resumeText = Ui.Text(Root, "", "Text.Heading", 16);
        _resumeText.TextTrimming = TextTrimming.None;

        var label = Ui.Text(Root, "Continue Watching", "FG.B1", 14, semibold: true);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        var resume = new Button
        {
            Style = Ui.S("PlainButton"), Height = 32, Padding = new Thickness(8, 0, 8, 0),
            CornerRadius = new CornerRadius(6), Background = Ui.B(Root, "Accent.Main"),
            VerticalContentAlignment = VerticalAlignment.Center, Content = label,
        };
        AutomationProperties.SetName(resume, "Continue Watching");
        resume.Click += (_, _) =>
        {
            _engine.SeekTo(_resumeAt);
            HideResume();
        };

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 60, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(_resumeText);
        row.Children.Add(resume);

        var pill = new Border
        {
            Height = 52, CornerRadius = new CornerRadius(16), Padding = new Thickness(20, 10, 10, 10),
            Background = Ui.B(Root, "BG.A3Transparent"), Child = row, Visibility = Visibility.Collapsed,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 24),
        };
        AutomationProperties.SetName(pill, "Continue Watching prompt");

        // Over the video, in the same cell as the video surface.
        if (VideoHost.Parent is Grid host)
        {
            Grid.SetRow(pill, Grid.GetRow(VideoHost));
            Grid.SetColumn(pill, Grid.GetColumn(VideoHost));
            host.Children.Add(pill);
        }
        return pill;
    }
}
