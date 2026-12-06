using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Media.Imaging;
using VlcAlHulm.Motion;
using VlcAlHulm.Player;

namespace VlcAlHulm.Controls;

/// <summary>
/// Plan 1 note 6: after a snapshot, a small card in the video's corner for 4 seconds: the picture, its name,
/// and Open, Show in folder and Copy. It stays while the pointer is on it. Over the video, so it is light on
/// dark in either theme, like the feedback pill.
/// </summary>
internal sealed partial class SnapshotCard : Grid
{
    private static readonly Brush Ink = new SolidColorBrush(Colors.White);
    private static readonly TimeSpan Hold = TimeSpan.FromSeconds(4);

    private readonly Image _image = new() { Height = 124, Stretch = Stretch.UniformToFill };
    private readonly TextBlock _name = new()
    {
        FontSize = 12, Foreground = Ink, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap,
    };
    private readonly Button _open, _folder, _copy;
    private readonly DispatcherTimer _hold = new() { Interval = Hold };
    private Storyboard? _fade;
    private string _path = "";

    public SnapshotCard()
    {
        Width = 260;
        Padding = new Thickness(8);
        RowSpacing = 8;
        CornerRadius = new CornerRadius(10);
        Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0xE6, 0x0E, 0x0E, 0x0E));
        Visibility = Visibility.Collapsed;
        Opacity = 0;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var picture = new Border { CornerRadius = new CornerRadius(6), Child = _image };
        Children.Add(picture);
        SetRow(_name, 1);
        Children.Add(_name);

        _open = Action("Open", () => Launch(_path));
        _folder = Action("Show in folder", () => System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{_path}\""));
        _copy = Action("Copy", async () => Caption(_copy!, await SnapshotFiles.CopyAsync(_path) ? "Copied" : "Clipboard busy"));
        var actions = new Grid { ColumnSpacing = 6 };
        // The middle caption is the long one ("Show in folder", "إظهار في المجلد").
        foreach (var share in new[] { 1, 1.7, 1 }) actions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star) });
        Button[] buttons = [_open, _folder, _copy];
        for (var i = 0; i < buttons.Length; i++)
        {
            SetColumn(buttons[i], i);
            actions.Children.Add(buttons[i]);
        }
        SetRow(actions, 2);
        Children.Add(actions);

        AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);
        _hold.Tick += (_, _) => { _hold.Stop(); Hide(); };
        PointerEntered += (_, _) => _hold.Stop();
        PointerExited += (_, _) => { if (Visibility == Visibility.Visible) _hold.Start(); };
    }

    private static Button Action(string text, Action click)
    {
        var button = new Button
        {
            Style = (Style)Application.Current.Resources["PlainButton"],
            Height = 28, Padding = new Thickness(4, 0, 4, 0), CornerRadius = new CornerRadius(6),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center,
            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)),
        };
        Caption(button, text);
        button.Click += (_, _) => click();
        return button;
    }

    private static void Caption(Button button, string text)
    {
        var caption = Loc.T(text);
        button.Content = new TextBlock
        {
            Text = caption, FontSize = 12, FontWeight = FontWeights.Medium, Foreground = Ink,
            FontFamily = AppFonts.Current, TextTrimming = TextTrimming.CharacterEllipsis,
        };
        AutomationProperties.SetName(button, caption);
    }

    /// <summary>Opens the picture in the app Windows uses for it; without one, shows it in its folder.</summary>
    private static void Launch(string path)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception) { System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{path}\""); }
    }

    public async Task ShowAsync(string path, bool rightToLeft)
    {
        _path = path;
        var bitmap = new BitmapImage { DecodePixelWidth = 488 };
        // Read through a copy of the bytes, so the file is not held open while the card shows it.
        using (var stream = new MemoryStream(await File.ReadAllBytesAsync(path)).AsRandomAccessStream())
        {
            await bitmap.SetSourceAsync(stream);
        }
        _image.Source = bitmap;
        _name.Text = Path.GetFileName(path);
        _name.FontFamily = AppFonts.Current;
        FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        Caption(_open, "Open");
        Caption(_folder, "Show in folder");
        Caption(_copy, "Copy");
        AutomationProperties.SetName(this, $"{Loc.T("Snapshot saved")}: {_name.Text}");

        _fade?.Stop();
        var from = Visibility == Visibility.Visible ? Opacity : 0;
        Visibility = Visibility.Visible;
        var board = _fade = new Storyboard();
        MotionTokens.Add(board, this, "Opacity", from, 1, MotionTokens.Normal, entering: true);
        board.Begin();
        if (FrameworkElementAutomationPeer.FromElement(this) is { } peer) peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        _hold.Stop();
        _hold.Start();
    }

    public void Hide()
    {
        _hold.Stop();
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
