using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using VlcAlHulm.Controls;
using VlcAlHulm.Engine;
using Windows.Foundation;

namespace VlcAlHulm.Player;

/// <summary>
/// Plan 1 note 3: the picture and time over the seek bar where the pointer is, and (Y3) the chapter there and
/// the chapter cuts on the bars. Plan 5, C3: its own class.
/// </summary>
/// <param name="root">The window's root: the bubble's XamlRoot and width.</param>
/// <param name="engine">The playing file, its length, size and chapters, and the pictures for the storyboard.</param>
/// <param name="bars">The main and mini seek bars.</param>
internal sealed class SeekPreview(FrameworkElement root, PlayerEngine engine, params SeekBar[] bars)
{
    private string? _storyboardSource;          // the file the storyboard below is for (or being made for)
    private StoryboardIndex? _storyboard;
    private CancellationTokenSource? _storyboardWork;

    private Popup? _preview;
    private readonly Canvas _previewCell = new() { Background = new SolidColorBrush(Colors.Black) };
    private readonly Image _previewSprite = new() { Stretch = Stretch.Fill };
    private readonly TextBlock _previewTime = new()
    {
        FontSize = 12, FontWeight = FontWeights.Medium, Foreground = new SolidColorBrush(Colors.White),
        HorizontalAlignment = HorizontalAlignment.Center,
    };
    // Plan 1, Y3: the chapter under the pointer, over the picture.
    private readonly TextBlock _previewChapter = new()
    {
        FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Colors.White),
        HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 200,
    };
    private IReadOnlyList<(string Name, long Start)> _chapters = [];
    private string? _chaptersFor;

    /// <summary>Listens to the bars' hovering.</summary>
    public void Wire()
    {
        foreach (var bar in bars)
        {
            bar.Hovered += SeekBar_Hovered;
            bar.HoverEnded += (_, _) => { if (_preview is not null) _preview.IsOpen = false; };
        }
    }

    /// <summary>
    /// Called with the time updates: once the length is known, the file's storyboard is read, or made in the
    /// background unless the computer is on battery or the video is 4K (the playing itself is heavy then).
    /// </summary>
    public void EnsureStoryboard(long lengthMs)
    {
        var source = engine.CurrentSource;
        if (source is null || lengthMs <= 0 || source == _storyboardSource) return;
        _storyboardSource = source;
        _storyboardWork?.Cancel();
        SetStoryboard(null);
        if (Storyboards.Key(source) is not { } key) return;
        if (Storyboards.Load(key) is { } saved)
        {
            SetStoryboard(saved);
            return;
        }
        if (Windows.System.Power.PowerManager.BatteryStatus == Windows.System.Power.BatteryStatus.Discharging) return;
        if (engine.VideoSize.Width > 3000) return;
        var work = _storyboardWork = new CancellationTokenSource();
        _ = MakeStoryboardAsync(source, key, lengthMs, work);
    }

    /// <summary>
    /// Called with the time updates: the chapters of the playing file cut the seek bars (Y3). Read again while
    /// none are known in the first seconds, as libvlc may list them a little after the file opens.
    /// </summary>
    public void EnsureChapterMarks(long timeMs, long lengthMs)
    {
        var source = engine.CurrentSource;
        if (source is null || lengthMs <= 0) return;
        if (source == _chaptersFor && (_chapters.Count > 0 || timeMs > 5000)) return;
        _chaptersFor = source;
        _chapters = engine.Chapters;
        var cuts = _chapters.Count > 1 ? _chapters.Select(c => c.Start / (double)lengthMs).ToList() : [];
        foreach (var bar in bars) bar.Chapters = cuts;
    }

    private async Task MakeStoryboardAsync(string source, string key, long lengthMs, CancellationTokenSource work)
    {
        try
        {
            var made = await Storyboards.BuildAsync(engine, source, key, lengthMs, work.Token);
            if (made is not null && source == _storyboardSource && !work.IsCancellationRequested) SetStoryboard(made);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            // No storyboard this time: the bubble shows the time only.
        }
    }

    private void SetStoryboard(StoryboardIndex? index)
    {
        _storyboard = index;
        if (index is null) { _previewSprite.Source = null; return; }
        var sprite = new BitmapImage(new Uri(index.Sprite));
        _previewSprite.Source = sprite;
        var rows = (index.Count + index.Columns - 1) / index.Columns;
        _previewSprite.Width = index.Columns * index.CellWidth;
        _previewSprite.Height = rows * index.CellHeight;
        _previewCell.Width = index.CellWidth;
        _previewCell.Height = index.CellHeight;
        _previewCell.Clip = new RectangleGeometry { Rect = new Rect(0, 0, index.CellWidth, index.CellHeight) };
    }

    private void SeekBar_Hovered(object? sender, double fraction)
    {
        if (sender is not SeekBar bar || engine.Length <= 0 || root.XamlRoot is null) return;
        var time = (long)(fraction * engine.Length);
        if (_preview is null)
        {
            _previewCell.Children.Add(_previewSprite);
            _preview = new Popup
            {
                IsHitTestVisible = false,
                Child = new Border
                {
                    Padding = new Thickness(4), CornerRadius = new CornerRadius(8), IsHitTestVisible = false,
                    Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0xE6, 0x0E, 0x0E, 0x0E)),
                    Child = new StackPanel { Spacing = 4, Children = { _previewChapter, new Border { CornerRadius = new CornerRadius(5), Child = _previewCell }, _previewTime } },
                },
            };
        }
        _preview.XamlRoot = root.XamlRoot;
        _previewCell.Visibility = _storyboard is null ? Visibility.Collapsed : Visibility.Visible;
        if (_storyboard is { } board)
        {
            var cell = board.CellAt(time);
            Canvas.SetLeft(_previewSprite, -(cell % board.Columns) * board.CellWidth);
            Canvas.SetTop(_previewSprite, -(cell / board.Columns) * board.CellHeight);
        }
        _previewTime.Text = MainWindow.Format(time);
        _previewTime.FontFamily = AppFonts.Current;
        var chapter = _chapters.Count > 1 ? _chapters.LastOrDefault(c => c.Start <= time).Name : null;
        _previewChapter.Text = chapter ?? "";
        _previewChapter.FontFamily = AppFonts.Current;
        _previewChapter.Visibility = string.IsNullOrEmpty(chapter) ? Visibility.Collapsed : Visibility.Visible;

        var child = (FrameworkElement)_preview.Child;
        child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = child.DesiredSize;
        var at = bar.TransformToVisual(null).TransformPoint(new Point(2 + fraction * Math.Max(0, bar.ActualWidth - 4), 0));
        _preview.HorizontalOffset = Math.Clamp(at.X - size.Width / 2, 4, Math.Max(4, root.ActualWidth - size.Width - 4));
        _preview.VerticalOffset = Math.Max(4, at.Y - size.Height - 10);
        _preview.IsOpen = true;
    }
}
