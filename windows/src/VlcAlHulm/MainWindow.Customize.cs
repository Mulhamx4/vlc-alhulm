using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using VlcAlHulm.Controls;
using VlcAlHulm.Engine;
using VlcAlHulm.Player;
using VlcAlHulm.Settings;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.FileProperties;

namespace VlcAlHulm;

/// <summary>
/// The player's bars and "Customize Player" (Figma 2107:5604, 2160:6137…8732): the title bar after the logo,
/// a row above the controls and the controls row show the items of a <see cref="BarLayout"/>. In the dialog
/// every item is outlined; items are dragged between the bars and the palette, or clicked for a menu that does
/// the same moves. Save stores the layout in the setting "player/bars".
/// </summary>
public sealed partial class MainWindow
{
    private sealed record BarItem(string Id, string Label, string? Glyph);

    /// <summary>The palette, in the design's order, then the items the default bars already show.</summary>
    private static readonly BarItem[] BarItems =
    [
        new(BarLayout.Spacer, "Spacer", null),
        new(BarLayout.Divider, "Divider", "divider"),
        new("speed", "Playback Speed", "speed"),
        new("forward10", "Forward 10s", "forward-10-sec"),
        new("backward10", "Backward 10s", "backward-10-sec"),
        new("forward15", "Forward 15s", "forward-15-sec"),
        new("backward15", "Backward 15s", "backward-15-sec"),
        new("stop", "Stop", "stop"),
        new("repeat", "Repeat", "repeat.right"),
        new("shuffle", "Shuffle", "shuffle.right"),
        new("snapshot", "Snapshot", "snapshot"),
        new("autoplay", "Autoplay", "autoplay"),
        new("pip", "Picture in Picture", "pip"),
        new("zoom", "Zoom", "zoom"),
        new("quit", "Quit VLC", "quit"),
        new("vlcsettings", "VLC Settings", "settings"),
        new("home", "Go Home", "home"),
        new("thumbnail", "Thumbnail", "thumbnail"),
        new("filename", "File Name", "info"),
        new("artist", "Artist Name", "info"),
        new("location", "Folder Name", "info"),
        new("properties", "Properties", "info"),
        new("replay", "Replay", "replay"),
        new("chapters", "Chapters", "chapters"),
        new("playlists", "Playlists", "playlist"),
        new("menu", "Menu", "more"),
        new("sidebar", "Sidebar", "sidebar.left"),
        new("previous", "Previous", "previous"),
        new("play", "Play / Pause", "play"),
        new("next", "Next", "next"),
        new("seek", "Seek Bar", "seekbar"),
        new("volume", "Volume", "volume.high"),
        new("audio", "Audio Tracks", "audio"),
        new("subtitles", "Subtitles", "subtitles"),
        new("settings", "Playback Settings", "playback-settings"),
        new("queue", "Queue", "lists"),
        new("fullscreen", "Full Screen", "fullscreen"),
    ];

    private static readonly IReadOnlySet<string> BarIds = BarItems.Select(i => i.Id).ToHashSet();

    /// <summary>The library's title bar is not customized: the menu, the title in the middle, full screen.</summary>
    private static readonly string[] LibraryTitle = ["menu", BarLayout.Spacer, "filename", BarLayout.Spacer, "fullscreen"];

    private static readonly HashSet<string> Transport =
        ["previous", "play", "next", "backward10", "forward10", "backward15", "forward15", "stop", "replay"];

    private BarLayout _bars = BarLayout.Default;
    private BarLayout? _editBars;
    private string? _barsKey;
    private readonly Dictionary<string, FrameworkElement> _barTools = [];
    private readonly List<(Grid Slot, int Strip)> _barSlots = [];
    private readonly List<FrameworkElement> _titleButtons = [];
    private Grid? _palette;
    private DialogFrame? _customizeDialog;
    private bool _regionsDirty;
    private double _captionInset = 144;
    private readonly Dictionary<FrameworkElement, Panel> _holders = [];

    private void LoadBars()
    {
        var saved = _settings.String("player/bars");
        _bars = saved.Length > 0 ? BarLayout.Parse(saved, BarIds) : BarLayout.Default;
        ItemPool.Children.Clear(); // the items live in the strips from now on
        foreach (var (strip, index) in new[] { (TitleStrip, 0), (TopStrip, 1), (ControlsBar, 2) })
        {
            strip.Background ??= new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            strip.DragOver += Strip_DragOver;
            strip.Drop += async (_, e) => await DropAsync(e, index, strip);
        }
        TitleStrip.SizeChanged += (_, _) => FitTitleText();
        TitleStrip.LayoutUpdated += (_, _) =>
        {
            FitTitleText();
            if (!_regionsDirty) return;
            _regionsDirty = false;
            UpdateTitleBarRegions();
        };
        ApplyBars();
    }

    // ───────────────────────────── Bars ─────────────────────────────

    /// <summary>Puts each item in its strip. Cheap to call: nothing changes unless the layout or the mode did.</summary>
    private void ApplyBars()
    {
        var player = _mode == Mode.Player;
        var editing = _editBars is not null;
        var bars = _editBars ?? _bars;
        IReadOnlyList<string> title = !player ? LibraryTitle : _uiHidden && !editing ? [] : bars[0];
        var key = $"{player}|{_uiHidden}|{bars.Serialize()}";
        if (!editing && key == _barsKey) return;
        _barsKey = editing ? null : key;

        _barSlots.Clear();
        _titleButtons.Clear();
        RenderStrip(TitleStrip, title, player ? 0 : -1, editing && player, 8);
        RenderStrip(TopStrip, bars[1], 1, editing, 20);
        RenderStrip(ControlsBar, bars[2], 2, editing, 20);
        TopStrip.Visibility = editing || bars[1].Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var strip in new[] { TitleStrip, TopStrip, ControlsBar }) strip.AllowDrop = editing;
        ShowShuffleState();
        ShowAvailability();
        _regionsDirty = true;
    }

    /// <summary>
    /// Spacers split the items into groups. Two spacers centre the middle group in the window (the default
    /// title); otherwise each spacer, and a group holding the seek bar, takes an equal share of the free room.
    /// </summary>
    private void RenderStrip(Grid host, IReadOnlyList<string> ids, int strip, bool editing, double spacing)
    {
        host.Children.Clear();
        host.ColumnDefinitions.Clear();

        var groups = new List<List<int>> { new() };
        var spacers = new List<int>();
        for (var i = 0; i < ids.Count; i++)
        {
            if (ids[i] == BarLayout.Spacer) { spacers.Add(i); groups.Add([]); }
            else groups[^1].Add(i);
        }

        FrameworkElement? Spacer(int index) => editing ? Slot(BarElement(BarLayout.Spacer), strip, index, BarLayout.Spacer) : null;
        FrameworkElement Group(List<int> indexes)
        {
            var grid = new Grid { VerticalAlignment = VerticalAlignment.Center };
            for (var k = 0; k < indexes.Count; k++)
            {
                var id = ids[indexes[k]];
                var item = BarElement(id);
                FitTitle(item, strip <= 0);
                var element = editing ? Slot(item, strip, indexes[k], id) : Place(item, strip);
                if (k > 0) element.Margin = new Thickness(strip <= 0 ? (id == "filename" ? 16 : spacing) : Gap(ids[indexes[k - 1]], id), 0, 0, 0);
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = id == "seek" ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
                Grid.SetColumn(element, k);
                Hold(grid, element);
            }
            return grid;
        }

        void Add(FrameworkElement? element, GridLength width, HorizontalAlignment align = HorizontalAlignment.Stretch)
        {
            host.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
            if (element is null) return;
            element.HorizontalAlignment = align;
            Grid.SetColumn(element, host.ColumnDefinitions.Count - 1);
            host.Children.Add(element);
        }

        // The title clears the logo and the caption buttons; the lower bars have 20 each side.
        var insets = host == TitleStrip ? new Thickness(51, 0, _captionInset, 0) : new Thickness(20, 0, 20, 0);
        var star = new GridLength(1, GridUnitType.Star);
        var centred = spacers.Count == 2 && !ids.Contains("seek");
        // Centred: the insets go inside the outer columns, so the middle group is centred in the window.
        host.Padding = centred ? new Thickness(0) : insets;
        if (centred)
        {
            // [group 0, spacer] | group 1 | [spacer, group 2]: the middle group sits in the centre.
            var left = new Grid { ColumnSpacing = spacing, Margin = new Thickness(insets.Left, 0, 0, 0) };
            left.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            left.ColumnDefinitions.Add(new ColumnDefinition { Width = star });
            left.Children.Add(Group(groups[0]));
            if (Spacer(spacers[0]) is { } s0) { Grid.SetColumn(s0, 1); left.Children.Add(s0); }
            var right = new Grid { ColumnSpacing = spacing, Margin = new Thickness(0, 0, insets.Right, 0) };
            right.ColumnDefinitions.Add(new ColumnDefinition { Width = star });
            right.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            if (Spacer(spacers[1]) is { } s1) right.Children.Add(s1);
            var last = Group(groups[2]);
            Grid.SetColumn(last, 1);
            right.Children.Add(last);
            Add(left, star);
            Add(Group(groups[1]), GridLength.Auto);
            Add(right, star);
            if (host == TitleStrip) _titleSides = (left, right);
            return;
        }

        if (host == TitleStrip) _titleSides = null;
        var hasStar = spacers.Count > 0 || ids.Contains("seek");
        for (var g = 0; g < groups.Count; g++)
        {
            if (g > 0) Add(Spacer(spacers[g - 1]), star);
            if (groups[g].Count == 0) continue;
            var stretch = groups[g].Any(i => ids[i] == "seek");
            Add(Group(groups[g]), stretch ? star : GridLength.Auto);
        }
        if (!hasStar) Add(null, star);
    }

    // ───────────────────────────── Title bar grid (plan 1, note 2) ─────────────────────────────

    private readonly Dictionary<Button, (Thickness Padding, double Width, double Height)> _lowerBarLook = [];
    private readonly Dictionary<VIcon, double> _lowerBarIconSize = [];
    private (Grid Left, Grid Right)? _titleSides;

    /// <summary>
    /// In the title bar every button is 32x32 with a 16px icon (line 1.25, the weight of Windows' caption
    /// buttons), centred on their middle line; moved to a lower bar it gets its own look back.
    /// </summary>
    private void FitTitle(FrameworkElement element, bool title)
    {
        if (element is not Button button) return;
        if (!_lowerBarLook.ContainsKey(button)) _lowerBarLook[button] = (button.Padding, button.Width, button.Height);
        var icons = (button.Content as Panel)?.Children.OfType<VIcon>().ToList() ?? (button.Content is VIcon one ? [one] : []);
        foreach (var icon in icons)
        {
            if (!_lowerBarIconSize.ContainsKey(icon)) _lowerBarIconSize[icon] = icon.Size;
            icon.Size = title ? 16 : _lowerBarIconSize[icon];
        }
        var (padding, width, height) = _lowerBarLook[button];
        var iconOnly = button.Content is VIcon;
        button.Padding = title ? (iconOnly ? new Thickness(0) : new Thickness(8, 0, 8, 0)) : padding;
        button.Width = title && iconOnly ? 32 : width;
        button.Height = title ? 32 : height;
        button.HorizontalContentAlignment = title && iconOnly ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        button.VerticalContentAlignment = VerticalAlignment.Center;
    }

    /// <summary>The file name shortens with "…" before it reaches the groups beside it (it sits centred between them).</summary>
    private void FitTitleText()
    {
        if (_titleSides is not { } sides || TitleStrip.ActualWidth <= 0) { TitleText.MaxWidth = 600; return; }
        double Used(Grid side) => side.Children.OfType<FrameworkElement>().Sum(c => c.ActualWidth) + side.Margin.Left + side.Margin.Right + 16;
        var room = TitleStrip.ActualWidth - 2 * Math.Max(Used(sides.Left), Used(sides.Right));
        var others = (TitleText.Parent as Panel)?.Children.OfType<FrameworkElement>().Where(c => c != TitleText).Sum(c => c.ActualWidth + c.Margin.Left) ?? 0;
        var max = Math.Clamp(room - others - 16, 40, 600);
        if (Math.Abs(TitleText.MaxWidth - max) > 1) TitleText.MaxWidth = max;
    }

    /// <summary>The design's spacing: 8 inside the transport group, 20 around the seek bar, volume and queue, else 12.</summary>
    private static double Gap(string a, string b) =>
        Transport.Contains(a) && Transport.Contains(b) ? 8
        : a is "seek" or "volume" or "queue" || b is "seek" or "volume" or "queue" ? 20
        : 12;

    private FrameworkElement Place(FrameworkElement element, int strip)
    {
        Release(element);
        element.IsHitTestVisible = true;
        element.ClearValue(AutomationProperties.AccessibilityViewProperty);
        if (strip <= 0 && element is ButtonBase) _titleButtons.Add(element);
        return element;
    }

    /// <summary>
    /// Takes an item out of the panel that holds it. WinUI doesn't report the parent of an element that
    /// isn't loaded yet, so the panel each item went into is remembered here.
    /// </summary>
    private void Release(FrameworkElement element)
    {
        if (_holders.Remove(element, out var holder)) holder.Children.Remove(element);
        element.Margin = new Thickness(0);
    }

    private void Hold(Panel panel, FrameworkElement element)
    {
        panel.Children.Add(element);
        _holders[element] = panel;
    }

    private FrameworkElement BarElement(string id) => id switch
    {
        "menu" => MoreButton,
        "sidebar" => SidebarToggle,
        "location" => LocationButton,
        "filename" => TitleText,
        "fullscreen" => FullscreenButton,
        "previous" => PreviousButton,
        "play" => PlayButton,
        "next" => NextButton,
        "seek" => SeekItem,
        "volume" => VolumeItem,
        "audio" => AudioButton,
        "subtitles" => SubtitlesButton,
        "settings" => SettingsButton,
        "queue" => QueueButton,
        BarLayout.Divider => new Rectangle
        {
            Width = 1, Height = 16, VerticalAlignment = VerticalAlignment.Center, Fill = Ui.B(Root, "Divider.Bright"),
        },
        BarLayout.Spacer => new Border { MinWidth = 24, Height = 28 },
        _ => _barTools.TryGetValue(id, out var tool) ? tool : _barTools[id] = BuildTool(id),
    };

    private static BarItem Item(string id) => BarItems.First(i => i.Id == id);

    private FrameworkElement BuildTool(string id)
    {
        // Thumbnail and Artist Name added while something plays: fill them once they exist.
        if (id is "thumbnail" or "artist" && _engine.CurrentSource is { } playing && File.Exists(playing))
            DispatcherQueue.TryEnqueue(() => _ = LoadBarInfoAsync(playing));
        switch (id)
        {
            case "autoplay":
                return AutoplaySwitch(); // plan 1, Y5
            case "thumbnail":
                return new Border
                {
                    Width = 28, Height = 28, CornerRadius = new CornerRadius(4), VerticalAlignment = VerticalAlignment.Center,
                    Background = Ui.B(Root, "BG.A1"), Child = new Image { Stretch = Stretch.UniformToFill },
                };
            case "artist":
                var artist = new TextBlock { Style = Ui.S("Body"), MaxWidth = 300, VerticalAlignment = VerticalAlignment.Center };
                AutomationProperties.SetName(artist, "Artist Name");
                return artist;
        }

        var item = Item(id);
        var button = new Button { Style = Ui.S("IconButton"), Content = new VIcon { Glyph = item.Glyph } };
        ToolTipService.SetToolTip(button, item.Label);
        AutomationProperties.SetName(button, item.Label);
        button.Click += (_, _) => RunTool(id, button);
        return button;
    }

    private void RunTool(string id, Button button)
    {
        var source = _engine.CurrentSource;
        switch (id)
        {
            case "speed": MenuSheet.ShowAt(Root, button, PlaybackMenu().TakeWhile(e => !e.IsSeparator).ToList(), 265); break;
            case "repeat": MenuSheet.ShowAt(Root, button, PlaybackMenu().SkipWhile(e => !e.IsSeparator).Skip(1).ToList(), 265); break;
            case "zoom": MenuSheet.ShowAt(Root, button, OptionEntries("video/zoom"), 265); break;
            case "vlcsettings": Command("settings").Run(); break;
            case "properties" when source is not null: _ = ShowPropertiesAsync(source); break;
            case "chapters": ShowPanel(PanelKind.Queue, "chapters"); break;
            case "playlists" when source is not null: MenuSheet.ShowAt(Root, button, AddToPlaylistMenu([source]), 265); break;
            default:
                // forward10 … backward15, stop, shuffle, snapshot, pip, quit, home, replay: commands of the same id.
                Commands.FirstOrDefault(c => c.Id == id)?.Run();
                break;
        }
    }

    private void ToggleShuffle()
    {
        _shuffle = !_shuffle;
        ShowShuffleState();
        if (_panelKind == PanelKind.Queue) _panel?.Refresh();
    }

    /// <summary>The Shuffle item draws in the accent while shuffle is on.</summary>
    private void ShowShuffleState()
    {
        if (!_barTools.TryGetValue("shuffle", out var tool) || tool is not Button { Content: VIcon icon }) return;
        if (_shuffle) icon.Foreground = Ui.B(Root, "Accent.Main");
        else icon.ClearValue(Control.ForegroundProperty);
        AutomationProperties.SetItemStatus(tool, _shuffle ? "On" : "Off");
    }

    /// <summary>A small always-on-top window (Windows' compact overlay); the item again goes back.</summary>
    private void TogglePictureInPicture()
    {
        var on = AppWindow.Presenter.Kind != AppWindowPresenterKind.CompactOverlay;
        if (on && _fullscreen) SetFullscreen(false);
        AppWindow.SetPresenter(on ? AppWindowPresenterKind.CompactOverlay : AppWindowPresenterKind.Overlapped);
    }

    /// <summary>The Thumbnail and Artist Name items follow the playing file.</summary>
    private void ShowBarInfo(string source)
    {
        if (_barTools.GetValueOrDefault("thumbnail") is Border { Child: Image thumb }) thumb.Source = null;
        if (_barTools.GetValueOrDefault("artist") is TextBlock artist) artist.Text = "";
        if (File.Exists(source)) _ = LoadBarInfoAsync(source);
        ShowAvailability();
    }

    private async Task LoadBarInfoAsync(string source)
    {
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(source);
            var artist = "";
            if (!Library.Library.IsVideo(source))
            {
                var music = await file.Properties.GetMusicPropertiesAsync();
                artist = music.Artist.Length > 0 ? music.Artist : music.AlbumArtist;
            }
            using var art = await file.GetThumbnailAsync(ThumbnailMode.SingleItem, 64, ThumbnailOptions.ResizeThumbnail);
            if (!string.Equals(source, _engine.CurrentSource, StringComparison.OrdinalIgnoreCase)) return;
            if (BarElement("artist") is TextBlock text) text.Text = artist;
            if (art is { Type: ThumbnailType.Image } && BarElement("thumbnail") is Border { Child: Image thumb })
            {
                var bitmap = new BitmapImage { DecodePixelWidth = 64 };
                await bitmap.SetSourceAsync(art);
                thumb.Source = bitmap;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or ArgumentException)
        {
            // No thumbnail or tags: the items stay empty.
        }
    }

    // ───────────────────────────── Customize Player ─────────────────────────────

    private async Task CustomizePlayerAsync()
    {
        if (_editBars is not null) return;
        HidePanel();
        var wasLibrary = _mode == Mode.Library;
        _editBars = _bars.Clone();
        SetMode(Mode.Player);
        ShowBars(); // they stay while the dialog is open (KeepBars)

        var note = Ui.Text(Root, "Drag items around and out of the box below to re-order them. Drag items into the box to remove them from the player.", "FG.A2");
        note.Margin = new Thickness(10, 0, 10, 4);
        note.TextWrapping = TextWrapping.Wrap;
        note.TextTrimming = TextTrimming.None;
        _editBarMode = BarMode;
        var toolbar = new Grid { ColumnSpacing = 16 };
        toolbar.ColumnDefinitions.Add(new ColumnDefinition());
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        toolbar.Children.Add(note);
        void ModeChoice()
        {
            if (toolbar.Children.Count > 1) toolbar.Children.RemoveAt(1);
            var choice = BarModeChoice(() => { ModeChoice(); EditChanged(); });
            choice.VerticalAlignment = VerticalAlignment.Center;
            ToolTipService.SetToolTip(choice, Loc.T("Dynamic hides the items the playing file can't use; Fixed greys them out."));
            Grid.SetColumn(choice, 1);
            toolbar.Children.Add(choice);
        }
        ModeChoice();

        _palette = new Grid
        {
            RowSpacing = 36, Padding = new Thickness(2, 12, 0, 12), MinHeight = 380,
            AllowDrop = true, Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
        };
        for (var c = 0; c < 9; c++) _palette.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
        _palette.DragOver += Strip_DragOver;
        var palette = _palette;
        _palette.Drop += async (_, e) => await DropAsync(e, -1, palette);
        AutomationProperties.SetName(_palette, "Player items");
        RenderPalette();

        var dialog = _customizeDialog = new DialogFrame(Root, "Customize Player", _palette, "Save", 1048, toolbar: toolbar, scroll: true);
        dialog.MaxWidth = Math.Max(400, Root.ActualWidth - 48);
        dialog.MaxHeight = Math.Max(300, ContentArea.ActualHeight - 24);
        dialog.PrimaryEnabled = false;

        // The bars stay live under the dialog: it covers only the video.
        Grid.SetRowSpan(DialogOverlay, 1);
        var save = await ShowDialogAsync(dialog);
        Grid.SetRowSpan(DialogOverlay, 2);

        if (save && !_editBars.SameAs(_bars))
        {
            _bars = _editBars;
            _settings.Set("player/bars", _bars.Serialize());
        }
        if (save && _editBarMode != (_settings.String(BarModeKey) == Fixed ? Fixed : Dynamic)) _settings.Set(BarModeKey, _editBarMode!);
        _editBarMode = null;
        _editBars = null;
        _customizeDialog = null;
        _palette = null;
        _barsKey = null;
        SetMode(wasLibrary ? Mode.Library : Mode.Player);
        ShowBars();
    }

    private void RenderPalette()
    {
        if (_palette is null || _editBars is null) return;
        _palette.Children.Clear();
        _palette.RowDefinitions.Clear();
        var items = BarItems.Where(i => BarLayout.Repeats(i.Id) || !_editBars.Contains(i.Id)).ToList();
        for (var n = 0; n < items.Count; n++)
        {
            if (n % 9 == 0) _palette.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var tile = Tile(items[n]);
            Grid.SetRow(tile, n / 9);
            Grid.SetColumn(tile, n % 9);
            _palette.Children.Add(tile);
        }
    }

    /// <summary>A palette item: the 24px icon in a dashed 32px box over its name (14, FG/A2), 110 wide.</summary>
    private Button Tile(BarItem item)
    {
        var box = new Grid { Width = 32, Height = 32, HorizontalAlignment = HorizontalAlignment.Center };
        if (item.Glyph is { } glyph) box.Children.Add(new VIcon { Glyph = glyph, Foreground = Ui.B(Root, "FG.A2") });
        box.Children.Add(Outline());
        var label = Ui.Text(Root, item.Label, "FG.A2");
        label.TextAlignment = TextAlignment.Center;
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.TextWrapping = TextWrapping.Wrap;
        label.TextTrimming = TextTrimming.None;
        label.MaxWidth = 100;

        var tile = new Button
        {
            Style = Ui.S("PlainButton"), Width = 110, Padding = new Thickness(0), CanDrag = true,
            VerticalAlignment = VerticalAlignment.Top, HorizontalContentAlignment = HorizontalAlignment.Center,
            Content = new StackPanel { Spacing = 18, Children = { box, label } },
        };
        AutomationProperties.SetName(tile, item.Label);
        tile.DragStarting += (_, e) =>
        {
            e.Data.SetText("add:" + item.Id);
            e.Data.RequestedOperation = DataPackageOperation.Move;
        };
        tile.Click += (_, _) => MenuSheet.ShowAt(Root, tile,
            BarLayout.StripNames.Select((name, strip) => new MenuEntry($"Add to {name}", "add",
                Invoke: () => Edit(bars => bars.Insert(item.Id, strip, bars[strip].Count)))).ToList(), 265);
        return tile;
    }

    /// <summary>
    /// An item on a bar while customizing: outlined, draggable, and a click opens its moves. The item sits
    /// beside the button that takes the clicks rather than inside it, so it leaves cleanly afterwards.
    /// </summary>
    private Grid Slot(FrameworkElement element, int strip, int index, string id)
    {
        Release(element);
        element.IsHitTestVisible = false;
        AutomationProperties.SetAccessibilityView(element, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        var stretch = id is BarLayout.Spacer or "seek";
        var slot = new Grid
        {
            Padding = new Thickness(3), VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = stretch ? HorizontalAlignment.Stretch : HorizontalAlignment.Left,
        };
        Hold(slot, element);
        slot.Children.Add(Outline(-3));
        var handle = new Button
        {
            Style = Ui.S("PlainButton"), Margin = new Thickness(-3), CanDrag = true,
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
        };
        AutomationProperties.SetName(handle, $"{Item(id).Label}, {BarLayout.StripNames[strip]} {index + 1}");
        handle.DragStarting += (_, e) =>
        {
            e.Data.SetText($"bar:{strip}:{index}");
            e.Data.RequestedOperation = DataPackageOperation.Move;
        };
        handle.Click += (_, _) => MenuSheet.ShowAt(Root, handle, SlotMenu(strip, index), 265);
        slot.Children.Add(handle);
        _barSlots.Add((slot, strip));
        return slot;
    }

    private List<MenuEntry> SlotMenu(int strip, int index)
    {
        var count = _editBars![strip].Count;
        var menu = new List<MenuEntry>
        {
            new("Move Left", "arrow.left", Enabled: index > 0, Invoke: () => Edit(b => b.Move(strip, index, strip, index - 1))),
            new("Move Right", "arrow.right", Enabled: index < count - 1, Invoke: () => Edit(b => b.Move(strip, index, strip, index + 2))),
        };
        for (var to = 0; to < BarLayout.StripNames.Length; to++)
        {
            if (to == strip) continue;
            var target = to;
            menu.Add(new($"Move to {BarLayout.StripNames[to]}", "move", Invoke: () => Edit(b => b.Move(strip, index, target, b[target].Count))));
        }
        menu.Add(new("Remove", "remove", Invoke: () => Edit(b => b.RemoveAt(strip, index))));
        return menu;
    }

    /// <summary>The dashed outline of the design's customize state (1px, FG/A3, 3 on / 3 off).</summary>
    private Rectangle Outline(double margin = 0) => new()
    {
        Stroke = Ui.B(Root, "FG.A3"), StrokeThickness = 1, StrokeDashArray = [3, 3],
        RadiusX = 4, RadiusY = 4, Margin = new Thickness(margin), IsHitTestVisible = false,
    };

    private void Edit(Action<BarLayout> change)
    {
        if (_editBars is null) return;
        change(_editBars);
        ApplyBars();
        RenderPalette();
        EditChanged();
    }

    /// <summary>Save is offered once the layout or the bar mode differs from what is stored.</summary>
    private void EditChanged()
    {
        if (_customizeDialog is null || _editBars is null) return;
        var storedMode = _settings.String(BarModeKey) == Fixed ? Fixed : Dynamic;
        _customizeDialog.PrimaryEnabled = !_editBars.SameAs(_bars) || _editBarMode != storedMode;
    }

    private void Strip_DragOver(object sender, DragEventArgs e)
    {
        if (_editBars is null || !e.DataView.Contains(StandardDataFormats.Text)) return;
        e.AcceptedOperation = DataPackageOperation.Move;
        e.DragUIOverride.IsCaptionVisible = false;
        e.Handled = true;
    }

    /// <summary>A drop on a bar lands between the items either side of the pointer; on the palette it removes.</summary>
    private async Task DropAsync(DragEventArgs e, int strip, FrameworkElement target)
    {
        if (_editBars is null || !e.DataView.Contains(StandardDataFormats.Text)) return;
        e.Handled = true;
        var deferral = e.GetDeferral();
        var text = await e.DataView.GetTextAsync();
        deferral.Complete();
        var x = e.GetPosition(target).X;
        var at = strip < 0 ? 0 : _barSlots.Count(s => s.Strip == strip && Centre(s.Slot, target) < x);

        var parts = text.Split(':');
        if (parts is ["bar", var s, var i] && int.TryParse(s, out var from) && int.TryParse(i, out var index))
        {
            if (strip < 0) Edit(b => b.RemoveAt(from, index));
            else Edit(b => b.Move(from, index, strip, at));
        }
        else if (parts is ["add", var id] && BarIds.Contains(id) && strip >= 0)
        {
            Edit(b => b.Insert(id, strip, at));
        }
    }

    private static double Centre(FrameworkElement element, FrameworkElement relativeTo) =>
        element.TransformToVisual(relativeTo).TransformPoint(new Windows.Foundation.Point(element.ActualWidth / 2, 0)).X;
}
