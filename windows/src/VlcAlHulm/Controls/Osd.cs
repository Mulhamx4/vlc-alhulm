using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using VlcAlHulm.Motion;
using VlcAlHulm.Player;

namespace VlcAlHulm.Controls;

/// <summary>
/// The on-screen feedback (plan 1 note 12, plan 4 U12): one small pill in a corner of the video, 28px
/// high, a 16px icon, then a short value or name (12px) and, for the volume, a thin 48px bar. It appears
/// in 120 ms, stays, and goes in 200 ms; another key while it is up updates it and keeps it up.
/// Over the video, so it is light on dark in either theme.
/// </summary>
internal sealed partial class Osd : Grid
{
    private static readonly Brush Ink = new SolidColorBrush(Colors.White);

    private readonly StackPanel _row = new() { Orientation = Orientation.Horizontal, Spacing = 6 };
    private readonly VIcon _icon = new() { Size = 16, Foreground = Ink, VerticalAlignment = VerticalAlignment.Center };
    private readonly Grid _bar = new() { Width = 48, Height = 3, CornerRadius = new CornerRadius(1.5), VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _fill = new() { Background = Ink, CornerRadius = new CornerRadius(1.5), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _text = new()
    {
        FontSize = 12, FontWeight = FontWeights.Medium, Foreground = Ink,
        VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
    };
    private readonly DispatcherTimer _hold = new();
    private Storyboard? _fade;

    public Osd()
    {
        Height = 28;
        MaxWidth = 240;
        Padding = new Thickness(8, 6, 8, 6);
        CornerRadius = new CornerRadius(14);
        Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0xCC, 0x0E, 0x0E, 0x0E));
        IsHitTestVisible = false;
        Visibility = Visibility.Collapsed;
        Opacity = 0;
        _bar.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0x4D, 0xFF, 0xFF, 0xFF));
        _bar.Children.Add(_fill);
        _row.Children.Add(_icon);
        _row.Children.Add(_bar);
        _row.Children.Add(_text);
        Children.Add(_row);
        AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);
        _hold.Tick += (_, _) => { _hold.Stop(); Hide(); };
    }

    private static bool HasArabic(string text) => text.Any(c => c is >= '؀' and <= 'ۿ' or >= 'ݐ' and <= 'ݿ' or >= 'ﭐ' and <= '﻿');

    /// <param name="hold">How long it stays once in.</param>
    /// <param name="rightToLeft">Arabic: the text reads right to left, the icon first on the right.</param>
    public void Show(Feedback feedback, TimeSpan hold, bool rightToLeft)
    {
        _icon.Glyph = feedback.Glyph;
        _text.FontFamily = AppFonts.Current;
        _text.Text = feedback.Text ?? "";
        _text.Visibility = feedback.Text is null ? Visibility.Collapsed : Visibility.Visible;
        _bar.Visibility = feedback.Bar is null ? Visibility.Collapsed : Visibility.Visible;
        _fill.Width = 48 * Math.Clamp(feedback.Bar ?? 0, 0, 1);
        _row.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        // "-10", "1.25×", "80%" read left to right in Arabic too; a name with Arabic letters follows the row.
        _text.FlowDirection = rightToLeft && HasArabic(_text.Text) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        AutomationProperties.SetName(this, feedback.Text ?? feedback.Glyph);

        _fade?.Stop();
        var from = Visibility == Visibility.Visible ? Opacity : 0;
        Visibility = Visibility.Visible;
        var board = _fade = new Storyboard();
        MotionTokens.Add(board, this, "Opacity", from, 1, MotionTokens.Fast, entering: true);
        board.Begin();
        if (FrameworkElementAutomationPeer.FromElement(this) is { } peer) peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);

        _hold.Stop();
        _hold.Interval = hold;
        _hold.Start();
    }

    private void Hide()
    {
        var board = _fade = new Storyboard();
        MotionTokens.Add(board, this, "Opacity", Opacity, 0, MotionTokens.Normal, entering: false);
        board.Completed += (_, _) =>
        {
            if (ReferenceEquals(_fade, board)) Visibility = Visibility.Collapsed;
        };
        board.Begin();
    }
}
