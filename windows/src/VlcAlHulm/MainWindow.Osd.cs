using Microsoft.UI.Xaml;
using VlcAlHulm.Controls;
using VlcAlHulm.Player;

namespace VlcAlHulm;

// Plan 1 note 12 (plan 4, U12): the pill over the video that says what a key or the wheel just did.
public sealed partial class MainWindow
{
    /// <summary>Settings › Subtitles › On-Screen Messages.</summary>
    private const string FeedbackOn = "subtitles/show-feedback-for-shortcuts";
    private const string FeedbackFor = "subtitles/show-feedback-for";
    private const string FeedbackPosition = "subtitles/feedback-position";

    private void ShowFeedback(Feedback? feedback)
    {
        if (feedback is not { } shown || !_settings.Bool(FeedbackOn) || VideoHost.Visibility != Visibility.Visible) return;
        var corner = _settings.String(FeedbackPosition);
        OsdPill.HorizontalAlignment = corner.EndsWith("left", StringComparison.Ordinal) ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        OsdPill.VerticalAlignment = corner.StartsWith("Bottom", StringComparison.Ordinal) ? VerticalAlignment.Bottom : VerticalAlignment.Top;
        // The slider runs from 0.5 s to 5 s.
        var hold = TimeSpan.FromSeconds(0.5 + 4.5 * Math.Clamp(_settings.Number(FeedbackFor, 1 / 9.0), 0, 1));
        OsdPill.Show(shown, hold, Loc.Arabic);
    }
}
