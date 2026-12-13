using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using VlcAlHulm.Motion;

namespace VlcAlHulm.Controls;

/// <summary>
/// Plan 1, Y5: at the end of a file, a card in the video's corner with the next one (its picture and name)
/// and a 5-second count; at zero it plays, "Cancel" stays on the finished file, "Play now" goes at once.
/// Over the video, so light on dark in either theme, like the snapshot card.
/// </summary>
internal sealed partial class UpNextCard : Grid
{
    private static readonly Brush Ink = new SolidColorBrush(Colors.White);
    private const int Seconds = 5;

    private readonly TextBlock _title = new() { FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Ink };
    private readonly TextBlock _count = new() { FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Ink, HorizontalAlignment = HorizontalAlignment.Right };
    private readonly Image _image = new() { Stretch = Stretch.UniformToFill };
    private readonly Border _picture = new() { Height = 158, CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0xFF, 0x1B, 0x1B, 0x1B)) };
    private readonly TextBlock _name = new()
    {
        FontSize = 13, FontWeight = FontWeights.Medium, Foreground = Ink, TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 2, TextWrapping = TextWrapping.Wrap,
    };
    private readonly Button _cancel, _now;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };
    private Storyboard? _fade;
    private int _left;

    /// <summary>The count reached zero, or "Play now" was pressed.</summary>
    public event EventHandler? PlayNow;

    /// <summary>"Cancel" was pressed: the card goes and nothing plays.</summary>
    public event EventHandler? Cancelled;

    public UpNextCard()
    {
        Width = 300;
        Padding = new Thickness(10);
        RowSpacing = 8;
        CornerRadius = new CornerRadius(10);
        Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0xE6, 0x0E, 0x0E, 0x0E));
        Visibility = Visibility.Collapsed;
        Opacity = 0;
        for (var i = 0; i < 4; i++) RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var head = new Grid();
        head.Children.Add(_title);
        head.Children.Add(_count);
        Children.Add(head);

        _picture.Child = _image;
        SetRow(_picture, 1);
        Children.Add(_picture);
        SetRow(_name, 2);
        Children.Add(_name);

        _cancel = Action(false, () => { Hide(); Cancelled?.Invoke(this, EventArgs.Empty); });
        _now = Action(true, () => { Hide(); PlayNow?.Invoke(this, EventArgs.Empty); });
        var actions = new Grid { ColumnSpacing = 8 };
        actions.ColumnDefinitions.Add(new ColumnDefinition());
        actions.ColumnDefinitions.Add(new ColumnDefinition());
        SetColumn(_now, 1);
        actions.Children.Add(_cancel);
        actions.Children.Add(_now);
        SetRow(actions, 3);
        Children.Add(actions);

        AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);
        _tick.Tick += (_, _) =>
        {
            _left--;
            if (_left > 0) { ShowCount(); return; }
            Hide();
            PlayNow?.Invoke(this, EventArgs.Empty);
        };
    }

    private Button Action(bool primary, Action click)
    {
        var button = new Button
        {
            Style = (Style)Application.Current.Resources["PlainButton"],
            Height = 30, Padding = new Thickness(6, 0, 6, 0), CornerRadius = new CornerRadius(6),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center,
            Background = primary ? Theme.Brush(this, "Accent.Main.Brush") : new SolidColorBrush(Windows.UI.Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)),
        };
        button.Click += (_, _) => click();
        return button;
    }

    private static void Caption(Button button, string text)
    {
        var caption = Loc.T(text);
        button.Content = new TextBlock
        {
            Text = caption, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Ink,
            FontFamily = AppFonts.Current, TextTrimming = TextTrimming.CharacterEllipsis,
        };
        AutomationProperties.SetName(button, caption);
    }

    private void ShowCount()
    {
        _count.Text = _left.ToString(System.Globalization.CultureInfo.InvariantCulture);
        AutomationProperties.SetName(_count, $"{Loc.T("Up next")}: {_left}");
    }

    /// <summary>Shows the card for <paramref name="name"/> and starts the count.</summary>
    public void Show(string name, bool rightToLeft)
    {
        FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        _title.Text = Loc.T("Up next");
        _name.Text = name;
        foreach (var t in new[] { _title, _count, _name }) t.FontFamily = AppFonts.Current;
        _name.FlowDirection = FlowDirection.LeftToRight; // a file name reads as it was written
        Caption(_cancel, "Cancel");
        Caption(_now, "Play now");
        _image.Source = null;
        AutomationProperties.SetName(this, $"{Loc.T("Up next")}: {name}");
        _left = Seconds;
        ShowCount();

        _fade?.Stop();
        var from = Visibility == Visibility.Visible ? Opacity : 0;
        Visibility = Visibility.Visible;
        var board = _fade = new Storyboard();
        MotionTokens.Add(board, this, "Opacity", from, 1, MotionTokens.Normal, entering: true);
        board.Begin();
        if (FrameworkElementAutomationPeer.FromElement(this) is { } peer) peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        _tick.Stop();
        _tick.Start();
    }

    /// <summary>The next file's picture, once Windows has made it.</summary>
    public void SetPicture(ImageSource? picture) => _image.Source = picture;

    public bool IsShown => Visibility == Visibility.Visible && _tick.IsEnabled;

    public void Hide()
    {
        _tick.Stop();
        if (Visibility != Visibility.Visible) return;
        _fade?.Stop();
        var board = _fade = new Storyboard();
        MotionTokens.Add(board, this, "Opacity", Opacity, 0, MotionTokens.Normal, entering: false);
        board.Completed += (_, _) =>
        {
            if (_fade != board) return;
            Visibility = Visibility.Collapsed;
            _image.Source = null;
        };
        board.Begin();
    }
}
