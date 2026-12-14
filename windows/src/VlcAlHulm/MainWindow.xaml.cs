using LibVLCSharp.Platforms.Windows;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using VlcAlHulm.Controls;
using VlcAlHulm.Engine;
using VlcAlHulm.Files;
using VlcAlHulm.Library;
using VlcAlHulm.Player;
using VlcAlHulm.Settings;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.Graphics;
using Windows.Storage;
using Windows.System;
using Windows.UI;
using DispatcherQueueTimer = Microsoft.UI.Dispatching.DispatcherQueueTimer;

namespace VlcAlHulm;

public sealed partial class MainWindow : Window
{
    private enum Section { Home, Videos, Music, Network, Playlists, Recent }
    private enum Mode { Library, Player }

    private sealed record NavItem(Section? Section, string Glyph, string Label);

    private static readonly NavItem[] Nav =
    [
        new(Section.Home, "home", "Home"),
        new(Section.Videos, "videos", "Videos"),
        new(Section.Music, "songs", "Music"),
        new(Section.Network, "streaming", "Network"),
        new(Section.Playlists, "playlist", "Playlists"),
        new(Section.Recent, "recent", "Recent"),
        new(null, "add", "Add item"),
    ];

    private readonly PlayerEngine _engine;
    private readonly RecentStore _recent = new();
    private readonly SettingsStore _settings;
    private readonly ResumePill _resume; // plan 5, C3: the Continue Watching pill
    private readonly DispatcherQueueTimer _hideControlsTimer;
    private readonly DispatcherQueueTimer _singleClickTimer;
    private readonly Stack<string> _back = new();
    private readonly Stack<string> _forward = new();
    private readonly List<(NavItem Item, Button Full, Button Rail)> _navButtons = [];

    private Mode _mode = Mode.Library;
    private Section _section = Section.Videos;
    private MediaKind _kind = MediaKind.Video;
    private string _folder = Library.Library.Root(MediaKind.Video);
    private IReadOnlyList<MediaEntry> _entries = [];
    private List<string> _queue = [];
    private bool _fullscreen;
    /// <summary>The player's sidebar (plan 1, note 4): off at first, then the last choice.</summary>
    private const string RailSetting = "interface/show-the-sidebar-in-the-player";
    private bool RailShown => _settings.Bool(RailSetting);
    private IReadOnlyList<(string Name, string Path)> _crumbs = [];

    /// <summary>
    /// Icon-only buttons have a tooltip but no text: give screen readers (and UI Automation)
    /// the tooltip as the button's name.
    /// </summary>
    private static void NameIconButtons(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is ButtonBase button
                && string.IsNullOrEmpty(AutomationProperties.GetName(button))
                && ToolTipService.GetToolTip(button) is string tip)
            {
                AutomationProperties.SetName(button, tip);
            }
            NameIconButtons(child);
        }
    }

    /// <summary>Opens at 16:9 (the Figma frame is 1920x1080), about 75% of the screen, centred.</summary>
    private void SizeToScreen()
    {
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var width = (int)Math.Min(area.Width * 0.75, area.Height * 0.85 * 16 / 9);
        var height = width * 9 / 16;
        AppWindow.MoveAndResize(new RectInt32(
            area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height));
    }

    /// <param name="settings">Read by App first, so the log follows them before the stores load.</param>
    public MainWindow(string? fileToPlay, SettingsStore settings)
    {
        _settings = settings;
        AppFonts.Set(_settings.String(AppFonts.Setting), null); // before any text is built
        InitializeComponent();
        WireStoryboard();
        Title = "VLC الحلم";

        // Our own title bar content, but the real Windows caption buttons.
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Standard;
        SizeToScreen();
        Root.ActualThemeChanged += (_, _) => OnThemeChanged();
        Root.Loaded += (_, _) => { StyleCaptionButtons(); UpdateTitleBarRegions(); NameIconButtons(Root); };
        if (Perf.Enabled) WatchFrames();
        if (IconSheet.Requested)
        {
            var sheet = new IconSheet();
            Grid.SetRowSpan(sheet, 3);
            Root.Children.Add(sheet);
        }
        TitleBar.SizeChanged += (_, _) => UpdateTitleBarRegions();
        AppWindow.Changed += (_, e) => { if (e.DidSizeChange || e.DidPresenterChange) UpdateTitleBarRegions(); };

        _engine = new PlayerEngine(DispatcherQueue);
        _engine.StateChanged += Engine_StateChanged;
        _resume = new ResumePill(Root, VideoHost, _settings, _progress, _engine, () => _mode == Mode.Player);
        _sleepTimer.OnTick(() => SleepTimer_Tick(_sleepTimer, EventArgs.Empty));
        Closed += (_, _) => { RememberProgress(); _engine.Dispose(); };

        _hideControlsTimer = DispatcherQueue.CreateTimer();
        _hideControlsTimer.Interval = TimeSpan.FromSeconds(3);
        _hideControlsTimer.IsRepeating = false;
        WireAutoHide();
        WireUpNext();
        _singleClickTimer = DispatcherQueue.CreateTimer();
        _singleClickTimer.Interval = TimeSpan.FromMilliseconds(280);
        _singleClickTimer.IsRepeating = false;
        _singleClickTimer.OnTick(() => _engine.PlayPause());
        VideoHost.PointerWheelChanged += Video_PointerWheelChanged;
        VideoHost.RightTapped += Video_RightTapped;
        SetUpMiniPlayer();

        Loc.Load();
        // In Arabic, text the code puts on screen is translated after each layout pass.
        Root.LayoutUpdated += (_, _) => { if (Loc.Arabic) TranslateSoon(); };
        _settings.Changed += (_, id) => ApplySetting(id);
        ApplySetting("*");
#if DEBUG
        // Checks only (tools/verify/verify_c5.ps1): an error in an event handler, then one in an async void
        // after its await, to show they are logged and shown and the app goes on.
        if (Environment.GetEnvironmentVariable("VLCALHULM_TEST_ERROR") == "1")
        {
            var first = DispatcherQueue.CreateTimer();
            first.Interval = TimeSpan.FromSeconds(4);
            first.IsRepeating = false;
            first.OnTick(() => throw new InvalidOperationException(
                $"Test error in an event handler, about {Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Private folder", "test clip.mp4")}"));
            first.Start();
            var second = DispatcherQueue.CreateTimer();
            second.Interval = TimeSpan.FromSeconds(5);
            second.IsRepeating = false;
            second.Tick += async (_, _) =>
            {
                await Task.Delay(50);
                throw new InvalidOperationException("Test error in an async void, after its await");
            };
            second.Start();
            _testTimers = [first, second]; // held: a timer nothing refers to can be collected before it fires
        }
#endif

        MediaGrid.ElementPrepared += (_, e) => { StyleMediaItem((Button)e.Element); DecorateMediaItem((Button)e.Element); };
        ContinueItems.ItemTemplate = (DataTemplate)MediaGrid.Resources["GridItem"];
        ContinueItems.ElementPrepared += (_, e) => { StyleMediaItem((Button)e.Element); DecorateMediaItem((Button)e.Element); };
        InitRailLibrary();
        BuildNav();
        ApplyView();
        LoadBars();
        CheckCommands();
        AddShortcuts();
        UpdateVolumeIcon();
        ShowSection(Section.Videos);

        if (fileToPlay is not null) Play(fileToPlay, QueueOf(fileToPlay));
        // First run; a file opened with the app plays first, and the steps wait for the next start.
        else if (!_settings.Bool("onboarding/done")) ShowOnboarding();
    }

    // ───────────────────────────── Title bar ─────────────────────────────

    private void StyleCaptionButtons()
    {
        Color C(string key) => ((SolidColorBrush)Theme.Brush(Root, key)).Color;
        var bar = AppWindow.TitleBar;
        bar.ButtonBackgroundColor = Colors.Transparent;
        bar.ButtonInactiveBackgroundColor = Colors.Transparent;
        bar.ButtonForegroundColor = C("FG.A2.Brush");
        bar.ButtonInactiveForegroundColor = C("FG.A3.Brush");
        bar.ButtonHoverBackgroundColor = C("BG.A1.Brush");
        bar.ButtonHoverForegroundColor = C("Text.Strong.Brush");
        bar.ButtonPressedBackgroundColor = C("BG.A3.Brush");
        bar.ButtonPressedForegroundColor = C("Accent.Main.Brush");
    }

    /// <summary>Buttons inside the drag area must be marked as pass-through to be clickable.</summary>
    private void UpdateTitleBarRegions()
    {
        if (Root.XamlRoot is null) return;
        var scale = Root.XamlRoot.RasterizationScale;
        var inset = AppWindow.TitleBar.RightInset / scale + 6;
        if (Math.Abs(inset - _captionInset) > 0.5)
        {
            _captionInset = inset;
            _barsKey = null;
            ApplyBars();
        }

        RectInt32 Rect(FrameworkElement e)
        {
            var b = e.TransformToVisual(null).TransformBounds(new Rect(0, 0, e.ActualWidth, e.ActualHeight));
            return new RectInt32((int)Math.Round(b.X * scale), (int)Math.Round(b.Y * scale),
                                 (int)Math.Round(b.Width * scale), (int)Math.Round(b.Height * scale));
        }

        // While the bars are being customized the whole strip takes drops; otherwise only its buttons.
        var regions = _editBars is not null ? [Rect(TitleStrip)]
            : _titleButtons.Where(b => b.XamlRoot is not null && b.ActualWidth > 0).Select(Rect).ToList();
        InputNonClientPointerSource.GetForWindowId(AppWindow.Id)
            .SetRegionRects(NonClientRegionKind.Passthrough, regions.ToArray());
    }

    // ───────────────────────────── Sidebar ─────────────────────────────

    private void BuildNav()
    {
        foreach (var item in Nav)
        {
            var full = new Button
            {
                Style = (Style)Application.Current.Resources["NavButton"],
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children =
                    {
                        new Border { Padding = new Thickness(3, 4, 3, 4), Child = new VIcon { Glyph = item.Glyph } },
                        new TextBlock { Text = item.Label, Style = (Style)Application.Current.Resources["Label"] },
                    },
                },
            };
            var rail = new Button
            {
                Style = (Style)Application.Current.Resources["IconButton"],
                Content = new VIcon { Glyph = item.Glyph },
            };
            ToolTipService.SetToolTip(rail, item.Label);
            AutomationProperties.SetName(full, item.Label);
            AutomationProperties.SetName(rail, item.Label);
            full.Click += (_, _) => NavClicked(item);
            rail.Click += (_, _) => NavClicked(item);
            NavFull.Children.Add(full);
            NavRail.Children.Add(rail);
            _navButtons.Add((item, full, rail));
        }
    }

    private async void NavClicked(NavItem item)
    {
        if (item.Section is not { } section)
        {
            await PickAndPlayAsync();
            return;
        }
        if (_mode == Mode.Player)
        {
            ToggleRailLibrary(section); // in the player: the library beside it
            return;
        }
        ShowSection(section);
        SetMode(Mode.Library);
    }

    private void UpdateNavSelection()
    {
        var accent = Theme.Brush(Root, "Accent.Main.Brush");
        foreach (var (item, full, rail) in _navButtons)
        {
            var selected = item.Section == _section;
            var glyph = selected ? item.Glyph + ".active" : item.Glyph;
            foreach (var icon in new[] { (VIcon)((Border)((StackPanel)full.Content).Children[0]).Child, (VIcon)rail.Content })
            {
                icon.Glyph = glyph;
                if (selected) icon.Foreground = accent; else icon.ClearValue(Control.ForegroundProperty);
            }
            var label = (TextBlock)((StackPanel)full.Content).Children[1];
            if (selected) label.Foreground = Theme.Brush(Root, "Text.Strong.Brush"); else label.ClearValue(TextBlock.ForegroundProperty);
        }
    }

    /// <summary>tools/perf.ps1: the first frame drawn, and with VLCALHULM_PERF_FRAMES every frame interval.</summary>
    private void WatchFrames()
    {
        var last = 0L;
        void OnRendering(object? sender, object e)
        {
            var now = System.Diagnostics.Stopwatch.GetTimestamp();
            if (last == 0) Perf.Mark("first-frame");
            else Perf.Mark("frame", System.Diagnostics.Stopwatch.GetElapsedTime(last, now).TotalMilliseconds);
            last = now;
            if (!Perf.Frames) Microsoft.UI.Xaml.Media.CompositionTarget.Rendering -= OnRendering;
        }
        Root.Loaded += (_, _) => Microsoft.UI.Xaml.Media.CompositionTarget.Rendering += OnRendering;
    }

    // ───────────────────────────── Library ─────────────────────────────

    private void ShowSection(Section section)
    {
        _section = section;
        _back.Clear();
        _forward.Clear();
        SearchBox.Text = string.Empty;
        UpdateNavSelection();

        switch (section)
        {
            case Section.Videos:
            case Section.Music:
                _kind = section == Section.Music ? MediaKind.Music : MediaKind.Video;
                LocationText.Text = section.ToString();
                NavigateTo(Library.Library.Root(_kind), record: false);
                break;
            case Section.Home:
            case Section.Recent:
                _entries = _recent.Items
                    .Take(section == Section.Home ? 24 : 100)
                    .Select(p => new MediaEntry(p, Path.GetFileName(p) is { Length: > 0 } n ? n : p, false))
                    .ToList();
                SetCrumbs([(section.ToString(), "")]);
                ApplyFilter(section == Section.Home
                    ? "Welcome to VLC الحلم.\nOpen a file, drop one on the window, or pick a library on the left."
                    : "Nothing played yet.");
                break;
            case Section.Playlists:
                ShowPlaylistLocation(PlaylistsRoot);
                break;
            default:
                _entries = [];
                SetCrumbs([(section.ToString(), "")]);
                ApplyFilter("Play a stream from a URL (http, https, rtsp, rtmp, udp…).");
                break;
        }
    }

    private void NavigateTo(string folder, bool record = true)
    {
        if (record)
        {
            _back.Push(_folder);
            _forward.Clear();
        }
        if (folder.StartsWith("vlc-", StringComparison.Ordinal))
        {
            ShowPlaylistLocation(folder);
            return;
        }
        _folder = folder;
        Perf.Mark("list-start");
        _entries = Library.Library.List(folder, _kind);
        Perf.Mark("list", _entries.Count);
        var rootName = _kind == MediaKind.Music ? "Music" : "Videos";
        SetCrumbs(Library.Library.Crumbs(folder, _kind, rootName));
        ApplyFilter(Directory.Exists(folder) ? "This folder has no media yet." : "This library folder doesn't exist.");
    }

    private void SetCrumbs(IReadOnlyList<(string Name, string Path)> crumbs)
    {
        _crumbs = crumbs;
        Breadcrumb.Children.Clear();
        for (var i = 0; i < crumbs.Count; i++)
        {
            var (name, path) = crumbs[i];
            if (i > 0) Breadcrumb.Children.Add(CrumbSeparator());
            Breadcrumb.Children.Add(CrumbButton(name, path, last: i == crumbs.Count - 1));
        }
        BackButton.IsEnabled = _back.Count > 0;
        ForwardButton.IsEnabled = _forward.Count > 0;
        SortButton.IsEnabled = _section is Section.Videos or Section.Music;
        LibraryMoreButton.IsEnabled = _section is Section.Videos or Section.Music ? Directory.Exists(_folder) : OpenPlaylist is not null;
    }

    /// <summary>The small play triangle between crumbs, like the design's separators.</summary>
    private VIcon CrumbSeparator() => new()
    {
        Glyph = "crumb", // mirrors in right-to-left: points the way the crumbs read
        Size = 10,
        Foreground = Theme.Brush(Root, "FG.A3.Brush"),
        VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>A crumb: goes to its folder (in the library, or by <paramref name="go"/>); the last one
    /// (where you are) is bold and not a link.</summary>
    private Button CrumbButton(string name, string path, bool last, double maxWidth = double.PositiveInfinity, Action<string>? go = null)
    {
        var crumb = new Button
        {
            Style = (Style)Application.Current.Resources["IconButton"],
            Padding = new Thickness(2, 0, 2, 0),
            Content = new TextBlock
            {
                Text = name,
                FontSize = 16,
                MaxWidth = maxWidth,
                TextTrimming = TextTrimming.CharacterEllipsis,
                FontFamily = AppFonts.Current,
                FontWeight = last ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
            },
            IsHitTestVisible = !last && path.Length > 0,
        };
        if (last) crumb.Foreground = Theme.Brush(Root, "Text.Strong.Brush");
        crumb.Click += (_, _) => { if (go is null) NavigateTo(path); else go(path); };
        return crumb;
    }

    /// <summary>The rows as shown (filtered and sorted): the play queue follows this order.</summary>
    private IEnumerable<MediaEntry> Shown => MediaGrid.ItemsSource as IEnumerable<MediaEntry> ?? _entries;

    private void ApplyFilter(string? emptyMessage = null)
    {
        var query = SearchBox.Text.Trim();
        IEnumerable<MediaEntry> items = _entries;
        if (query.Length > 0) items = items.Where(e => e.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase));
        if (_section is Section.Videos or Section.Music)
        {
            items = Sorted(items);
            if (_section == Section.Music && SortOrder is var sort && (sort.StartsWith("Artist") || sort.StartsWith("Album") || sort.StartsWith("Track") || sort.StartsWith("Disc"))) _ = LoadTagsAsync();
        }
        var list = items.ToList();
        MediaGrid.ItemsSource = list;
        ItemCount.Text = list.Count == 1 ? "1 item" : $"{list.Count} items";
        RefreshContinueShelf();
        EmptyState.Visibility = list.Count == 0 && _shelf.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (list.Count == 0) EmptyText.Text = _emptyText = query.Length > 0 ? "No results." : emptyMessage ?? _emptyText;
        RefreshRailLibrary();
    }

    /// <summary>The empty-list message in English (what the library page shows, before any translation).</summary>
    private string _emptyText = "";

    /// <summary>Playing = accent, already watched = dim, others = #969696 (as in the design).</summary>
    private void StyleMediaItem(Button button)
    {
        if (button.Tag is not MediaEntry entry) return;
        var key = string.Equals(entry.Path, _engine.CurrentSource, StringComparison.OrdinalIgnoreCase) ? "Accent.Main.Brush"
            : !entry.IsFolder && _recent.Contains(entry.Path) ? "FG.A3.Brush"
            : "FG.A1.Brush";
        button.Foreground = Theme.Brush(Root, key);
    }

    private void MediaItem_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not MediaEntry entry) return;
        if (entry.Path == Glyphs.CreatePlaylist)
        {
            _ = NewPlaylistAsync();
            return;
        }
        if (entry.IsFolder || entry.Path.StartsWith(Glyphs.PlaylistPrefix, StringComparison.Ordinal))
        {
            NavigateTo(entry.Path);
            return;
        }
        // From "Continue watching" the shelf is the queue; anywhere else, the rows as shown.
        var queue = (_shelf.Any(x => ReferenceEquals(x, entry)) ? _shelf : Shown)
            .Where(x => !x.IsFolder && !x.Path.StartsWith("vlc-", StringComparison.Ordinal))
            .Select(x => x.Path).ToList();
        Play(entry.Path, queue);
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        if (_back.Count == 0) return;
        _forward.Push(_folder);
        NavigateTo(_back.Pop(), record: false);
    }

    private void Forward_Click(object sender, RoutedEventArgs e)
    {
        if (_forward.Count == 0) return;
        _back.Push(_folder);
        NavigateTo(_forward.Pop(), record: false);
    }

    private void Search_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();

    // ───────────────────────────── Modes ─────────────────────────────

    private void SetMode(Mode mode)
    {
        _mode = mode;
        var player = mode == Mode.Player;
        if (!player) { HidePanel(); _resume.Hide(); RefreshWatchState(); }
        var hasMedia = _engine.CurrentSource is not null;

        SidebarFull.Visibility = !player && !_fullscreen ? Visibility.Visible : Visibility.Collapsed;
        SidebarRail.Visibility = player && RailShown && !_fullscreen ? Visibility.Visible : Visibility.Collapsed;
        LibraryPage.Visibility = player ? Visibility.Collapsed : Visibility.Visible;
        PlayerPage.Visibility = player ? Visibility.Visible : Visibility.Collapsed;
        BottomBars.Visibility = player ? Visibility.Visible : Visibility.Collapsed;
        if (!player) SetCursorHidden(false);
        var mini = !player && hasMedia && !_miniClosed;
        MiniCard.Visibility = MiniOverlay.Visibility = mini ? Visibility.Visible : Visibility.Collapsed;
        VideoHost.Visibility = hasMedia && (player || mini) ? Visibility.Visible : Visibility.Collapsed;
        // Audio: the cover shows through; the surface stays (libvlc needs it shown to start) and keeps its clicks.
        VideoHost.Opacity = _musicShown ? 0 : 1;

        if (player)
        {
            // Full player: fills the page inside the 10px #1B1B1B frame.
            VideoHost.HorizontalAlignment = HorizontalAlignment.Stretch;
            VideoHost.VerticalAlignment = VerticalAlignment.Stretch;
            VideoHost.Width = double.NaN;
            VideoHost.Height = double.NaN;
            VideoHost.CornerRadius = new CornerRadius(_fullscreen ? 0 : 6);
            VideoHost.Margin = _fullscreen ? new Thickness(0) : new Thickness(10, 0, 10, 0);
        }
        else
        {
            // Mini player: the card's whole face, in its corner (note 19).
            VideoHost.Width = MiniWidth;
            VideoHost.Height = MiniHeight;
            VideoHost.CornerRadius = new CornerRadius(10);
            PlaceMiniAtCorner();
            ShowMiniControls(false);
            ApplyFilter(); // refresh the playing / watched colours
        }
        if (player && _uiHidden)
        {
            // "Hide UI": only the video stays.
            BottomBars.Visibility = Visibility.Collapsed;
            SidebarRail.Visibility = Visibility.Collapsed;
        }
        // The library beside the player lives next to the rail.
        if (!player || SidebarRail.Visibility != Visibility.Visible) CloseRailLibrary();
        else RestyleRailItems();
        ApplyBars();
        UpdateTitleBarRegions();
        if (_miniWindow) ApplyMiniWindowLayout();
    }

    private void SidebarToggle_Click(object sender, RoutedEventArgs e)
    {
        _settings.Set(RailSetting, !RailShown); // ApplySetting shows or hides it
    }

    private void ShowLibrary_Click(object sender, RoutedEventArgs e) => SetMode(Mode.Library);
    private void MiniCard_Open(object sender, RoutedEventArgs e)
    {
        if (_miniWindow) LeaveMiniWindow(Mode.Player);
        else SetMode(Mode.Player);
    }

    private void Video_Tapped(object sender, TappedRoutedEventArgs e)
    {
        if (_panelKind != PanelKind.None || RailLibraryOpen)
        {
            HidePanel(); // a click on the video only closes the open panels
            CloseRailLibrary();
            return;
        }
        if (_mode == Mode.Library) SetMode(Mode.Player);
        else if (_settings.String("controls/single-click-on-the-video") == "Play / Pause") _singleClickTimer.Start();
    }

    private void Video_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        _singleClickTimer.Stop(); // it was a double click, not a single one
        if (_mode == Mode.Player && e.PointerDeviceType == PointerDeviceType.Touch && TouchSide(e) is var side and not 0)
        {
            // Y1: as on a phone, a double tap on the left or right third skips back or forward 10 s.
            var amount = TimeSpan.FromSeconds(10 * side);
            _engine.SkipBy(amount);
            ShowFeedback(SkipShown(amount));
            return;
        }
        if (_mode == Mode.Player && _settings.String("controls/double-click-on-the-video") != "Nothing") SetFullscreen(!_fullscreen);
    }

    /// <summary>-1 for the left third of the video, 1 for the right third, 0 between. Measured on the
    /// left-to-right OSD layer over the video, so right stays forward when the window reads right to left.</summary>
    private int TouchSide(DoubleTappedRoutedEventArgs e)
    {
        var width = OsdLayer.ActualWidth;
        if (width <= 0) return 0;
        var x = e.GetPosition(OsdLayer).X / width;
        return x < 1 / 3.0 ? -1 : x > 2 / 3.0 ? 1 : 0;
    }

    // ───────────────────────────── Playback ─────────────────────────────

    private void Video_Initialized(object sender, InitializedEventArgs e)
    {
        _engine.StartupOptions = SubtitleStartupOptions();
        // Per-file options first: Initialize opens the file waiting for the view (one given at launch).
        _engine.HardwareDecoding = _settings.String("performance/hardware-accelerated-decoding");
        _engine.Visualizer = _settings.String("audio/visualizer");
        _engine.Initialize(e.SwapChainOptions);
        Video.MediaPlayer = _engine.MediaPlayer;
        _engine.Volume = Volume.Value;
        ApplyPlayerSettings();
    }

    private void Play(string source, List<string>? queue = null)
    {
        if (!string.Equals(source, _engine.CurrentSource, StringComparison.OrdinalIgnoreCase)) _externalSubtitles.Clear();
        CancelUpNext();
        _queue = queue ?? [source];
        _queueSelection = -1;
        _recent.Add(source);
        RememberProgress();
        _resume.Offer(source);
        var subtitles = _subtitleStore.For(source);
        foreach (var file in subtitles) if (!_externalSubtitles.Contains(file, StringComparer.OrdinalIgnoreCase)) _externalSubtitles.Add(file);
        _engine.Open(source, subtitles, _audioStore.For(source));

        var isUrl = Uri.TryCreate(source, UriKind.Absolute, out var uri) && !uri.IsFile;
        var name = isUrl ? source : Path.GetFileName(source);
        TitleText.Text = name;
        MiniTitle.Text = name;
        _miniClosed = false;
        var where = isUrl ? uri!.Host : Path.GetFileName(Path.GetDirectoryName(source)) ?? string.Empty;
        LocationText.Text = where.Length > 0 ? where : _section.ToString();
        IdleLogo.Visibility = Visibility.Collapsed;
        ShowMusic(source);
        UseProfile(ProfileFor(source));
        ShowBarInfo(source);
        SetMode(Mode.Player);
        if (_panelKind == PanelKind.Queue) _panel?.Refresh();
    }

    private static List<string> QueueOf(string file)
    {
        var dir = Path.GetDirectoryName(file);
        if (dir is null || !Directory.Exists(dir) || !Library.Library.IsPlayable(file)) return [file];
        return Directory.EnumerateFiles(dir)
            .Where(Library.Library.IsPlayable)
            .OrderBy(p => Path.GetFileName(p), StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private void PlayNeighbour(int step)
    {
        var index = _queue.FindIndex(p => string.Equals(p, _engine.CurrentSource, StringComparison.OrdinalIgnoreCase));
        var next = index + step;
        if (index >= 0 && next >= 0 && next < _queue.Count) Play(_queue[next], _queue);
    }

    /// <summary>Plan 5, C4: one place the bars and the mini player follow the player from.</summary>
    private void Engine_StateChanged(object? sender, PlayerChange change)
    {
        var state = change.State;
        if (change.Has(PlayerParts.Status)) ShowStatus(state.Status);
        if (change.Has(PlayerParts.Time)) ShowTime(state.Time, state.Length);
        if (change.Has(PlayerParts.Tracks)) ShowTracks();
        if (change.Has(PlayerParts.Audio)) UpdateVolumeIcon();
        // A speed key pressed while Player Settings › Playback is open moves its speed too.
        if (change.Has(PlayerParts.Rate) && _panelKind == PanelKind.Settings && _panel?.Selected == "playback") _panel.Refresh();
    }

    private void ShowStatus(PlaybackState state)
    {
        PlayIcon.Glyph = MiniPlayIcon.Glyph = state == PlaybackState.Playing ? "pause" : "play";
        ShowBars(); // paused, the controls come back and stay; playing, the idle count starts
        ShowAvailability(); // a stream is known to be live once it plays
        if (state == PlaybackState.Ended) OnPlaybackEnded();
        if (state == PlaybackState.Error)
        {
            _ = ShowMessageAsync("Can't play this", $"VLC couldn't open:\n{_engine.CurrentSource}");
        }
    }

    private void ShowTime(long time, long length)
    {
        var t = (Time: time, Length: length);
        ShowTimes(t.Time, t.Length);
        var ratio = t.Length > 0 ? (double)t.Time / t.Length : 0;
        Seek.Value = ratio;
        MiniSeek.Value = ratio;
        MiniLineFill.Width = MiniWidth * Math.Clamp(double.IsFinite(ratio) ? ratio : 0, 0, 1);
        _resume.ShowWhenReady(t.Length);
        EnsureStoryboard(t.Length);
        EnsureChapterMarks(t.Time, t.Length);
    }

    internal static string Format(long ms) => TimeSpan.FromMilliseconds(Math.Max(0, ms)).ToString(@"hh\:mm\:ss");

    private void PlayPause_Click(object sender, RoutedEventArgs e) => _engine.PlayPause();
    private void Previous_Click(object sender, RoutedEventArgs e) => PlayNeighbour(-1);
    private void Next_Click(object sender, RoutedEventArgs e) => PlayNeighbour(+1);
    private void Seek_Seeked(object? sender, double ratio) => _engine.Seek(ratio);

    private void Volume_Changed(object? sender, double value)
    {
        _engine.Volume = value;
        _engine.Mute = false;
        UpdateVolumeIcon(); // also when the engine's volume did not change: the bar may have moved before playback
    }

    /// <summary>
    /// Plan 1, note 1: a cross when muted or silent, then one, two or three waves (under 34 %, under 67 %,
    /// above). Unmuting returns to the level before, which mute never changed.
    /// </summary>
    private void UpdateVolumeIcon()
    {
        VolumeIcon.Glyph = VolumeGlyph;
        // A screen reader hears the state the icon draws.
        AutomationProperties.SetItemStatus(MuteButton, _engine.Mute ? Loc.T("Muted") : "");
    }

    private string VolumeGlyph => _engine.Mute || Volume.Value <= 0 ? "volume.mute"
        : Volume.Value < 0.34 ? "volume.low" : Volume.Value < 0.67 ? "volume.medium" : "volume.high";

    private void Mute_Click(object sender, RoutedEventArgs e) => ToggleMute();

    private void ToggleMute()
    {
        _engine.Mute = !_engine.Mute; // the icon follows from StateChanged
    }

    private void ChangeVolume(double delta)
    {
        Volume.Value += delta;
        Volume_Changed(null, Volume.Value);
    }

    // ───────────────────────────── Full screen ─────────────────────────────

    private void Fullscreen_Click(object sender, RoutedEventArgs e) => SetFullscreen(!_fullscreen);

    private void SetFullscreen(bool on)
    {
        if (on && _engine.CurrentSource is null) return;
        _fullscreen = on;
        AppWindow.SetPresenter(on ? AppWindowPresenterKind.FullScreen : AppWindowPresenterKind.Overlapped);
        TitleRow.Height = new GridLength(on ? 0 : 40);
        TitleBar.Visibility = on ? Visibility.Collapsed : Visibility.Visible;

        // In full screen the controls float over the video ("Player - hide UI") and hide when idle (Y2).
        PlaceBars();
        SetMode(Mode.Player);
        PlacePanel();
        ShowBars();
    }

    // ───────────────────────────── Open ─────────────────────────────

    private async void OpenFile_Click(object sender, RoutedEventArgs e) => await PickAndPlayAsync();

    private async Task PickAndPlayAsync()
    {
        var files = await Picking.OpenFilesAsync("Open File", FileFilter.Media, PickStart.Videos);
        // One file plays with its folder as the queue; several make the queue themselves.
        if (files.Count == 1) Play(files[0], QueueOf(files[0]));
        else if (files.Count > 1) Play(files[0], files.ToList());
    }

    private async void About_Click(object sender, RoutedEventArgs e)
    {
        var engine = _engine.EngineVersion is { } v ? $"libvlc {v}" : "libvlc (loads with the first video)";
        await ShowMessageAsync("VLC الحلم",
            $"A native Windows player on the VLC engine.\n\nEngine: {engine}\n\n" +
            "Interface design: \"VLC Redesign\" by Juxtopposed (Figma Community, CC BY 4.0).\n" +
            "Fonts: Inter, IBM Plex Sans Arabic, Noto Sans Arabic and Readex Pro (SIL Open Font License 1.1).\n" +
            "Not affiliated with or endorsed by VideoLAN. VLC is a trademark of VideoLAN.");
    }

    /// <summary>A message (errors, Info, Properties, About) in the app's dialog frame, with "Close" (plan 1, F0.2).</summary>
    private async Task ShowMessageAsync(string title, string message)
    {
        var dialog = new DialogFrame(Root, title, MessageText(message), null, 480, cancel: "Close", scroll: true);
        dialog.MaxHeight = Math.Max(240, Root.ActualHeight - 96);
        await ShowDialogAsync(dialog);
    }

    /// <summary>A question with its action ("Delete", "Reset" …) on the accent button; true when it was chosen.</summary>
    private Task<bool> ConfirmAsync(string title, string message, string action) =>
        ShowDialogAsync(new DialogFrame(Root, title, MessageText(message), action, 480));

    /// <summary>The body of a message: wrapped and selectable, so a path or an error can be copied.</summary>
    private TextBlock MessageText(string message)
    {
        var text = Ui.Text(Root, message, "FG.A2");
        text.TextWrapping = TextWrapping.Wrap;
        text.TextTrimming = TextTrimming.None;
        text.IsTextSelectionEnabled = true;
        text.VerticalAlignment = VerticalAlignment.Top;
        return text;
    }

    private void Root_DragOver(object sender, DragEventArgs e)
    {
        if (e.DataView.Contains(StandardDataFormats.StorageItems)) e.AcceptedOperation = DataPackageOperation.Copy;
    }

    private async void Root_Drop(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
        var items = await e.DataView.GetStorageItemsAsync();
        if (items.OfType<StorageFile>().FirstOrDefault() is { } file)
        {
            Play(file.Path, QueueOf(file.Path));
        }
        else if (items.OfType<StorageFolder>().FirstOrDefault() is { } folder)
        {
            ShowSection(Section.Videos);
            NavigateTo(folder.Path);
            SetMode(Mode.Library);
        }
    }

    // ───────────────────────────── Keyboard ─────────────────────────────

    private readonly List<KeyboardAccelerator> _shortcuts = [];
#if DEBUG
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer[]? _testTimers;
#endif
    private Action? _spaceAction; // what plain Space does (play / pause); see SpaceToPlayer

    /// <summary>
    /// Plain Space reaches the player wherever the focus is: after a click on a player button that button
    /// has the focus, and Space would press it again instead of pausing. Text boxes, dialogs, Settings and
    /// the onboarding keep it. So it is taken here, before the focused control, and not as an accelerator.
    /// </summary>
    private void SpaceToPlayer(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Space || _spaceAction is not { } action) return;
        foreach (var modifier in new[] { VirtualKey.Control, VirtualKey.Shift, VirtualKey.Menu, VirtualKey.LeftWindows })
        {
            if (InputKeyboardSource.GetKeyStateForCurrentThread(modifier).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down)) return;
        }
        if (DialogOverlay.Visibility == Visibility.Visible || OnboardingOverlay.Visibility == Visibility.Visible
            || SettingsOverlay.Visibility == Visibility.Visible) return;
        if (FocusManager.GetFocusedElement(Root.XamlRoot) is TextBox) return;
        action();
        e.Handled = true;
    }

    /// <summary>Binds the commands' keys; again when the shortcut style changes (the old keys go first).</summary>
    private void AddShortcuts()
    {
        foreach (var old in _shortcuts) Root.KeyboardAccelerators.Remove(old);
        _shortcuts.Clear();
        _commands = null;
        if (_spaceAction is null) Root.PreviewKeyDown += SpaceToPlayer;
        _spaceAction = () => { };

        void Add(VirtualKey key, Action action, VirtualKeyModifiers modifiers = VirtualKeyModifiers.None)
        {
            var accelerator = new KeyboardAccelerator { Key = key, Modifiers = modifiers };
            accelerator.Invoked += (_, args) =>
            {
                // Let text boxes keep their keys (space, arrows).
                // A dialog keeps every key; Esc cancels it.
                if (DialogOverlay.Visibility == Visibility.Visible)
                {
                    if (key != VirtualKey.Escape || _recordingKey) return;
                    CancelDialog();
                    args.Handled = true;
                    return;
                }
                if (FocusManager.GetFocusedElement(Root.XamlRoot) is TextBox) return;
                if (OnboardingOverlay.Visibility == Visibility.Visible) return;
                // The settings panel keeps its keys (space on a toggle, arrows on a slider); Esc closes it.
                if (SettingsOverlay.Visibility == Visibility.Visible)
                {
                    if (key != VirtualKey.Escape) return;
                    HideSettings();
                    args.Handled = true;
                    return;
                }
                action();
                args.Handled = true;
            };
            Root.KeyboardAccelerators.Add(accelerator);
            _shortcuts.Add(accelerator);
        }

        Root.KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
        // Every key of every command (MainWindow.Commands.cs), so the keys and the lists that show them agree.
        foreach (var command in Commands)
        {
            for (var i = 0; i < command.Keys.Length; i++)
            {
                var (chord, index) = (command.Keys[i], i);
                if (chord.BySystem) continue;
                Action act = command.RunKey is { } runKey ? () => runKey(index) : command.Run;
                var shows = command.Shows;
                // Plan 1 note 12: the command's feedback over the video, from the state before it ran.
                Action run = shows is null ? act : () =>
                {
                    var before = _engine.State;
                    act();
                    ShowFeedback(shows(before, index));
                };
                if (chord is { Key: VirtualKey.Space, Modifiers: VirtualKeyModifiers.None }) _spaceAction = run;
                else Add(chord.Key, run, chord.Modifiers);
            }
        }
    }
}
