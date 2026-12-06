using System.Text.RegularExpressions;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using VlcAlHulm.Controls;
using Windows.Storage.Pickers;
using Windows.System;

namespace VlcAlHulm.Settings;

/// <summary>
/// The Settings window of the Figma file ("Settings - global" … "Settings - extensions"):
/// 1048x865, radius 14. A 50px bar (search, title, close) over a 216px sidebar of
/// categories and the category's settings. Every row comes from settings.json, so
/// the page is drawn by one renderer; the store applies and saves each change.
/// </summary>
public sealed partial class SettingsView : UserControl
{
    private readonly SettingsStore _store;
    private readonly HashSet<string> _advancedOpen = [];
    private StackPanel _nav = new();
    private StackPanel _page = new();
    private ScrollViewer _scroll = new();
    private TextBlock _title = new();
    private TextBox _search = new();
    private SettingsCategory? _category;
    private bool _navShowsSearch;
    private bool _writing;

    public SettingsView(SettingsStore store)
    {
        _store = store;
        _category = store.Model.Groups.SelectMany(g => g.Categories).FirstOrDefault();
        IsTabStop = false;
        store.Changed += (_, _) => { if (!_writing && Content is not null) RenderPage(keepOffset: true); };
    }

    /// <summary>Asked to close (the X or Esc).</summary>
    public event EventHandler? CloseRequested;

    /// <summary>A button row was pressed ("Reset", "Clear", "Edit Keyboard Shortcuts" …); the argument is its id.</summary>
    public event EventHandler<string>? ActionInvoked;

    /// <summary>The main window handle, for the file and folder pickers.</summary>
    public nint WindowHandle { get; set; }

    /// <summary>libvlc's equalizer presets, for the "Equalizer preset" dropdown.</summary>
    public Func<IReadOnlyList<string>>? EqualizerPresets { get; set; }

    /// <summary>Builds the view for the current theme and shows a category (or the last one).</summary>
    public void Open(string? categoryId = null)
    {
        if (categoryId is not null)
        {
            _category = _store.Model.Groups.SelectMany(g => g.Categories).FirstOrDefault(c => c.Id == categoryId) ?? _category;
        }
        _navShowsSearch = false;
        Build();
    }

    public void FocusSearch() => _search.Focus(FocusState.Programmatic);

    private Brush B(string token) => Ui.B(this, token);

    private TextBlock Text(string text, string fg = "FG.A2", double size = 14) => Ui.Text(this, text, fg, size);

    // ───────────────────────────── Frame ─────────────────────────────

    private void Build()
    {
        var root = new Grid { CornerRadius = new CornerRadius(14), Background = B("BG.B1Transparent") };
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(50) });
        root.RowDefinitions.Add(new RowDefinition());

        // Bar: #090909. Search 200x34 #151515 r6 at 8,8; title at x 240; close at the right.
        var bar = new Grid { Background = B("BG.B2") };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(216) });
        bar.ColumnDefinitions.Add(new ColumnDefinition());
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _search = Ui.Field(this, "", "Search");
        _search.Padding = new Thickness(42, 7, 8, 0);
        _search.MinHeight = 34;
        _search.BorderThickness = new Thickness(0);
        _search.Background = B("BG.A5");
        foreach (var key in new[] { "TextControlBackgroundPointerOver", "TextControlBackgroundFocused" }) _search.Resources[key] = B("BG.A5");
        _search.TextChanged += (_, _) => RenderPage();
        AutomationProperties.SetName(_search, "Search settings");
        bar.Children.Add(new Grid
        {
            Margin = new Thickness(8),
            Children =
            {
                _search,
                new VIcon
                {
                    Glyph = "search", Margin = new Thickness(8, 0, 0, 0), IsHitTestVisible = false,
                    HorizontalAlignment = HorizontalAlignment.Left, Foreground = B("FG.A3"),
                },
            },
        });

        _title = Text("", "FG.A1", 16);
        _title.Margin = new Thickness(24, 0, 0, 0);
        Grid.SetColumn(_title, 1);
        bar.Children.Add(_title);

        var close = new Button
        {
            Style = Ui.S("IconButton"), Padding = new Thickness(4), Margin = new Thickness(0, 0, 14, 0),
            Content = new VIcon { Glyph = "close" },
        };
        ToolTipService.SetToolTip(close, "Close (Esc)");
        AutomationProperties.SetName(close, "Close settings");
        close.Click += (_, _) => CloseRequested?.Invoke(this, EventArgs.Empty);
        Grid.SetColumn(close, 2);
        bar.Children.Add(close);
        root.Children.Add(bar);

        // Body: sidebar (8px frame, #191919 card r6, 6px padding) and the page (24/20 padding).
        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(216) });
        body.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetRow(body, 1);

        _nav = new StackPanel { Spacing = 8 };
        body.Children.Add(new Border
        {
            Padding = new Thickness(8),
            Child = new Border
            {
                CornerRadius = new CornerRadius(6),
                Background = B("BG.A4"),
                Child = new ScrollViewer { Padding = new Thickness(6), Content = _nav },
            },
        });

        _page = new StackPanel { Spacing = 20 };
        _scroll = new ScrollViewer { Padding = new Thickness(24, 20, 24, 20), Content = _page };
        Grid.SetColumn(_scroll, 1);
        body.Children.Add(_scroll);
        root.Children.Add(body);

        Content = root;
        BuildNav();
        RenderPage();
    }

    // ───────────────────────────── Sidebar ─────────────────────────────

    private void BuildNav()
    {
        _nav.Children.Clear();
        var searching = _search.Text.Trim().Length > 0;
        foreach (var group in _store.Model.Groups)
        {
            _nav.Children.Add(new Border { Padding = new Thickness(10, 8, 10, 8), Child = Text(group.Title, "FG.A3") });
            foreach (var category in group.Categories)
            {
                var selected = !searching && category == _category;
                var icon = new VIcon { Glyph = selected ? category.Icon + ".active" : category.Icon };
                var label = new TextBlock { Text = category.Label, Style = Ui.S("Label") };
                if (selected)
                {
                    icon.Foreground = B("Accent.Main");
                    label.Foreground = B("Text.Strong");
                }
                var button = new Button
                {
                    Style = Ui.S("IconButton"),
                    Height = 40,
                    Padding = new Thickness(4),
                    CornerRadius = new CornerRadius(2),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    Background = selected ? B("BG.A1") : new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                    Content = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 8,
                        Children = { new Border { Width = 32, Height = 32, Padding = new Thickness(4), Child = icon }, label },
                    },
                };
                AutomationProperties.SetName(button, category.Label);
                if (selected) AutomationProperties.SetItemStatus(button, "Selected");
                button.Click += (_, _) =>
                {
                    _category = category;
                    if (_search.Text.Length > 0) _search.Text = ""; // re-renders
                    else RenderPage();
                    BuildNav();
                };
                _nav.Children.Add(button);
            }
        }
    }

    // ───────────────────────────── Page ─────────────────────────────

    private void RenderPage(bool keepOffset = false)
    {
        var offset = _scroll.VerticalOffset;
        _page.Children.Clear();
        var query = _search.Text.Trim();

        if (query.Length > 0)
        {
            _title.Text = "Search";
            var any = false;
            foreach (var category in _store.Model.Groups.SelectMany(g => g.Categories))
            {
                var rows = category.Sections.SelectMany(s => s.Rows)
                    .Where(r => r.Label.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                             || Loc.T(r.Label).Contains(query, StringComparison.CurrentCultureIgnoreCase)).ToList();
                if (rows.Count == 0) continue;
                any = true;
                _page.Children.Add(Section(category.Label, rows));
            }
            if (!any) _page.Children.Add(Text($"No settings match “{query}”.", "FG.A3"));
        }
        else if (_category is { } category)
        {
            _title.Text = category.Title;
            if (category.Id == "extensions") _page.Children.Add(Addons());
            foreach (var section in category.Sections.Where(s => !s.Advanced)) _page.Children.Add(Section(section.Title, section.Rows));

            var advanced = category.Sections.Where(s => s.Advanced).ToList();
            if (advanced.Count > 0)
            {
                var open = _advancedOpen.Contains(category.Id);
                _page.Children.Add(AdvancedButton(category.Id, open));
                if (open) foreach (var section in advanced) _page.Children.Add(Section(section.Title, section.Rows));
            }
        }

        var searching = query.Length > 0;
        if (searching != _navShowsSearch)
        {
            _navShowsSearch = searching;
            BuildNav();
        }

        _scroll.UpdateLayout();
        _scroll.ChangeView(null, keepOffset ? offset : 0, null, disableAnimation: true);
    }

    /// <summary>"Advanced Options ›": a 38px #191919 bar, radius 2, centred caption and chevron.</summary>
    private Button AdvancedButton(string categoryId, bool open)
    {
        var caption = new TextBlock { Text = "Advanced Options", Style = Ui.S("Label") };
        var button = new Button
        {
            Style = Ui.S("IconButton"),
            Height = 38,
            CornerRadius = new CornerRadius(2),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Background = B("BG.A4"),
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 10,
                Children = { caption, new VIcon { Glyph = open ? "chevron.down" : "chevron.right" } },
            },
        };
        AutomationProperties.SetName(button, "Advanced Options");
        AutomationProperties.SetItemStatus(button, open ? "Expanded" : "Collapsed");
        button.Click += (_, _) =>
        {
            if (!_advancedOpen.Remove(categoryId)) _advancedOpen.Add(categoryId);
            RenderPage(keepOffset: true);
        };
        return button;
    }

    /// <summary>Section: a 16px #C6C6C6 heading (10px above and below), then its rows.</summary>
    private StackPanel Section(string title, IEnumerable<SettingRow> rows)
    {
        var panel = new StackPanel();
        if (title.Length > 0)
        {
            var heading = Text(title, "Text.Heading", 16);
            heading.FontWeight = FontWeights.Medium;
            panel.Children.Add(new Border { Padding = new Thickness(0, 10, 0, 10), Child = heading });
        }
        foreach (var row in rows) panel.Children.Add(Row(row));
        return panel;
    }

    /// <summary>Row: label (plus the 18px "i" mark) on the left, a 320px control on the right, 5px above and below.</summary>
    private FrameworkElement Row(SettingRow row)
    {
        if (row.Type == "equalizer")
        {
            var eq = new EqualizerPanel(_store.Numbers(row.Id) ?? new double[EqualizerPanel.Labels.Length], open: true)
            {
                Margin = new Thickness(0, 10, 0, 10),
            };
            eq.Committed += (_, values) => Write(row.Id, values);
            if (row.Wired) return eq;
            var shaded = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), Children = { Disabled(eq) } };
            ToolTipService.SetToolTip(shaded, IncompleteTip);
            return shaded;
        }

        var grid = new Grid { Padding = new Thickness(0, 5, 0, 5), MinHeight = 42, ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(320) });

        var label = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        var text = Text(row.Label);
        ToolTipService.SetToolTip(text, row.Wired ? row.Label : $"{row.Label}\n{IncompleteTip}");
        label.Children.Add(text);
        var info = row.Info ? new VIcon { Glyph = "info", Size = 16, Foreground = B("FG.A4") } : null;
        if (info is not null) label.Children.Add(info);
        grid.Children.Add(label);

        FrameworkElement control = Control(row);
        control.VerticalAlignment = row.Type == "slider" ? VerticalAlignment.Top : VerticalAlignment.Center;
        if (!row.Wired)
        {
            // Kept on the page so the design stays whole, but plainly not working yet (plan 5, C1):
            // faded, its control disabled, an "Incomplete" badge, and a tooltip over the whole row.
            text.Opacity = DimOpacity;
            if (info is not null) info.Opacity = DimOpacity;
            label.Children.Add(IncompleteBadge());
            grid.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            ToolTipService.SetToolTip(grid, IncompleteTip);
            control = Disabled(control);
        }
        Grid.SetColumn(control, 1);
        grid.Children.Add(control);
        return grid;
    }

    private const string IncompleteTip = "This setting doesn't work yet.";
    private const double DimOpacity = 0.4;

    /// <summary>
    /// A control that cannot be used: disabled (with every control inside it, so Tab skips them),
    /// faded, and letting the pointer through to the row so the row's tooltip shows over it.
    /// </summary>
    private static ContentControl Disabled(FrameworkElement control) => new()
    {
        Content = control,
        IsEnabled = false,
        IsTabStop = false,
        IsHitTestVisible = false,
        Opacity = DimOpacity,
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        VerticalContentAlignment = VerticalAlignment.Stretch,
        VerticalAlignment = control.VerticalAlignment,
    };

    /// <summary>"Incomplete": a small #191919 r4 tag beside the label of a setting the app does not apply yet.</summary>
    private Border IncompleteBadge()
    {
        var badge = new Border
        {
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 1, 6, 2),
            VerticalAlignment = VerticalAlignment.Center,
            Background = B("BG.A4"),
            Child = Text("Incomplete", "FG.A3", 12),
        };
        AutomationProperties.SetName(badge, "Incomplete");
        return badge;
    }

    private FrameworkElement Control(SettingRow row) => row.Type switch
    {
        "toggle" => Toggle(row),
        "dropdown" => Dropdown(row),
        "segmented" => Segmented(row.Id, row.Options ?? [], row.Label),
        "swatches" => Swatches(row),
        "slider" => Slider(row),
        "browse" => Browse(row),
        "button" => ActionButton(row),
        "color" => ColorField(row),
        "startvolume" => StartVolume(row),
        _ => TextField(row),
    };

    private void Write(string id, object value)
    {
        _writing = true;
        try { _store.Set(id, value); }
        finally { _writing = false; }
    }

    // ───────────────────────────── Controls ─────────────────────────────

    private SettingToggle Toggle(SettingRow row)
    {
        var toggle = new SettingToggle(_store.Bool(row.Id), row.Label);
        toggle.Toggled += (_, on) => Write(row.Id, on);
        return toggle;
    }

    /// <summary>"Dropdown": 320x36 #090909 r6, 2px inside a #191919 r4 "option" with the value and a chevron.</summary>
    private Border Dropdown(SettingRow row)
    {
        var current = _store.String(row.Id);
        var options = row.Options ?? [current];
        if (row.Id == "audio/equalizer-preset" && EqualizerPresets?.Invoke() is { Count: > 0 } presets)
        {
            options = ["None", .. presets];
        }

        var value = Text(current);
        value.Margin = new Thickness(0, 0, 34, 0);
        var chevron = new VIcon { Glyph = "chevron.down", HorizontalAlignment = HorizontalAlignment.Right };
        var button = new Button
        {
            Style = Ui.S("PlainButton"),
            Height = 32,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Background = B("BG.A4"),
            Padding = new Thickness(14, 0, 14, 0),
            Content = new Grid { Children = { value, chevron } },
        };
        AutomationProperties.SetName(button, row.Label);
        AutomationProperties.SetItemStatus(button, current);

        var presenter = new Style(typeof(MenuFlyoutPresenter));
        presenter.Setters.Add(new Setter(MinWidthProperty, 316.0));
        presenter.Setters.Add(new Setter(MaxHeightProperty, 420.0));
        presenter.Setters.Add(new Setter(Microsoft.UI.Xaml.Controls.Control.CornerRadiusProperty, new CornerRadius(6)));
        presenter.Setters.Add(new Setter(Microsoft.UI.Xaml.Controls.Control.BackgroundProperty, B("BG.A2")));
        presenter.Setters.Add(new Setter(Microsoft.UI.Xaml.Controls.Control.BorderBrushProperty, B("Divider.Dim")));
        var menu = new MenuFlyout
        {
            Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedLeft,
            MenuFlyoutPresenterStyle = presenter,
        };
        foreach (var option in options)
        {
            var item = new RadioMenuFlyoutItem { Text = option, IsChecked = option == current, GroupName = row.Id, FontFamily = Ui.Font };
            item.Click += (_, _) =>
            {
                value.Text = option;
                AutomationProperties.SetItemStatus(button, option);
                Write(row.Id, option);
            };
            menu.Items.Add(item);
        }
        button.Flyout = menu;

        return new Border
        {
            Height = 36, CornerRadius = new CornerRadius(6), Padding = new Thickness(2),
            Background = B("BG.B2"), Child = button,
        };
    }

    /// <summary>"Values": 320x36 #090909 r6; equal r4 cells, the chosen one #371F06 with accent text.</summary>
    private Border Segmented(string id, IReadOnlyList<string> options, string name)
    {
        var grid = new Grid { ColumnSpacing = 2 };
        var frame = new Border
        {
            Height = 36, CornerRadius = new CornerRadius(6), Padding = new Thickness(2),
            Background = B("BG.B2"), Child = grid,
        };

        void Fill()
        {
            grid.Children.Clear();
            grid.ColumnDefinitions.Clear();
            var current = _store.String(id);
            for (var i = 0; i < options.Count; i++)
            {
                var option = options[i];
                var selected = option == current;
                grid.ColumnDefinitions.Add(new ColumnDefinition());
                var caption = Text(option, selected ? "Accent.Main" : "FG.A3");
                caption.HorizontalAlignment = HorizontalAlignment.Center;
                var cell = new Button
                {
                    Style = Ui.S("PlainButton"),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    Background = B(selected ? "BG.AccentBright" : "BG.A4"),
                    Content = caption,
                };
                AutomationProperties.SetName(cell, $"{name}: {option}");
                if (selected) AutomationProperties.SetItemStatus(cell, "Selected");
                cell.Click += (_, _) =>
                {
                    Write(id, option);
                    Fill();
                };
                Grid.SetColumn(cell, i);
                grid.Children.Add(cell);
            }
        }

        Fill();
        return frame;
    }

    /// <summary>Accent colour chips: 31.6x32 cells (r4, 6px padding) around a 20px chip; the chosen cell is #371F06.</summary>
    private Border Swatches(SettingRow row)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        var frame = new Border
        {
            Height = 36, CornerRadius = new CornerRadius(6), Padding = new Thickness(2),
            Background = B("BG.B2"), Child = panel,
        };

        void Fill()
        {
            panel.Children.Clear();
            var current = _store.String(row.Id);
            foreach (var hex in row.Options ?? [])
            {
                var selected = string.Equals(hex, current, StringComparison.OrdinalIgnoreCase);
                var cell = new Button
                {
                    Style = Ui.S("PlainButton"),
                    Width = 31.6,
                    Height = 32,
                    Padding = new Thickness(6),
                    Background = selected ? B("BG.AccentBright") : new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                    Content = new Border { CornerRadius = new CornerRadius(1), Background = new SolidColorBrush(ParseColor(hex)) },
                };
                AutomationProperties.SetName(cell, $"{row.Label} {hex}");
                if (selected) AutomationProperties.SetItemStatus(cell, "Selected");
                cell.Click += (_, _) =>
                {
                    Write(row.Id, hex);
                    Fill();
                };
                panel.Children.Add(cell);
            }
        }

        Fill();
        return frame;
    }

    private SettingSlider Slider(SettingRow row)
    {
        // Plan 1 note 9: ↺ and a double-click put the row back where settings.json starts it.
        double? start = row.Value.ValueKind == System.Text.Json.JsonValueKind.Number ? row.Value.GetDouble() : null;
        var slider = new SettingSlider(_store.Number(row.Id, 0.5), row.Ticks ?? [], row.Label, @default: start);
        slider.Committed += (_, v) => Write(row.Id, Math.Round(v, 3));
        return slider;
    }

    private TextBox TextField(SettingRow row)
    {
        var box = Ui.Field(this, _store.String(row.Id));
        AutomationProperties.SetName(box, row.Label);
        // Plan 1 note 6: an empty field means the app's choice; the hint says which.
        box.PlaceholderText = row.Id switch
        {
            "video/save-to" => VlcAlHulm.Player.SnapshotFiles.DefaultFolder,
            "video/file-name-prefix" => Loc.T("The video's file name"),
            _ => "",
        };
        void Commit() { if (box.Text != _store.String(row.Id)) Write(row.Id, box.Text); }
        box.LostFocus += (_, _) => Commit();
        box.KeyDown += (_, e) => { if (e.Key == VirtualKey.Enter) Commit(); };
        return box;
    }

    /// <summary>Field (210px) and a 100px "Browse" button.</summary>
    private Grid Browse(SettingRow row)
    {
        var box = TextField(row);
        var browse = new Button { Style = Ui.S("SettingsButton"), Content = "Browse", Width = 100 };
        AutomationProperties.SetName(browse, $"Browse: {row.Label}");
        browse.Click += async (_, _) =>
        {
            var path = await PickAsync(row.Label);
            if (path is null) return;
            box.Text = path;
            Write(row.Id, path);
        };
        var grid = new Grid { ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(box);
        Grid.SetColumn(browse, 1);
        grid.Children.Add(browse);
        return grid;
    }

    private async Task<string?> PickAsync(string label)
    {
        if (label.Contains("file", StringComparison.OrdinalIgnoreCase))
        {
            var picker = new FileOpenPicker();
            picker.FileTypeFilter.Add("*");
            WinRT.Interop.InitializeWithWindow.Initialize(picker, WindowHandle);
            return (await picker.PickSingleFileAsync())?.Path;
        }
        var folders = new FolderPicker();
        folders.FileTypeFilter.Add("*");
        WinRT.Interop.InitializeWithWindow.Initialize(folders, WindowHandle);
        return (await folders.PickSingleFolderAsync())?.Path;
    }

    private Button ActionButton(SettingRow row)
    {
        var button = new Button
        {
            Style = Ui.S("SettingsButton"),
            Content = row.Caption ?? row.Label,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        AutomationProperties.SetName(button, $"{row.Caption}: {row.Label}");
        button.Click += (_, _) => ActionInvoked?.Invoke(this, row.Id);
        return button;
    }

    /// <summary>Field with a 20px colour chip in front of the hex value.</summary>
    private Grid ColorField(SettingRow row)
    {
        var chip = new Border
        {
            Width = 20, Height = 20, CornerRadius = new CornerRadius(3), Margin = new Thickness(12, 0, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false,
            BorderThickness = new Thickness(1), BorderBrush = B("Divider.Bright"),
            Background = new SolidColorBrush(ParseColor(_store.String(row.Id))),
        };
        var box = Ui.Field(this, _store.String(row.Id));
        box.Padding = new Thickness(42, 7, 12, 0);
        AutomationProperties.SetName(box, row.Label);
        void Commit()
        {
            var text = box.Text.Trim();
            if (!Regex.IsMatch(text, "^#[0-9A-Fa-f]{6}$"))
            {
                box.Text = _store.String(row.Id);
                return;
            }
            chip.Background = new SolidColorBrush(ParseColor(text));
            if (text != _store.String(row.Id)) Write(row.Id, text.ToUpperInvariant());
        }
        box.LostFocus += (_, _) => Commit();
        box.KeyDown += (_, e) => { if (e.Key == VirtualKey.Enter) Commit(); };
        return new Grid { Children = { box, chip } };
    }

    /// <summary>"Remember last volume | Always starts at:" and the start volume field.</summary>
    private Grid StartVolume(SettingRow row)
    {
        var segments = Segmented(row.Id, row.Options ?? [], row.Label);
        var level = _store.Raw(row.Id + "/level") is { ValueKind: System.Text.Json.JsonValueKind.String } l ? l.GetString() : null;
        var field = Ui.Field(this, level ?? row.Field ?? "100%");
        AutomationProperties.SetName(field, "Start volume");
        field.LostFocus += (_, _) => Write(row.Id + "/level", field.Text.Trim());
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
        grid.Children.Add(segments);
        Grid.SetColumn(field, 1);
        grid.Children.Add(field);
        return grid;
    }

    // ───────────────────────────── Add-ons ─────────────────────────────

    private static string AddonsFolder => Path.Combine(SettingsStore.Folder, "extensions");

    /// <summary>"Add-ons & Scripts": a 190px #090909 list, then search and the three buttons.</summary>
    private StackPanel Addons()
    {
        var heading = Text("Add-ons", "Text.Heading", 16);
        heading.FontWeight = FontWeights.Medium;

        var list = new ListView { SelectionMode = ListViewSelectionMode.Single, Padding = new Thickness(4) };
        AutomationProperties.SetName(list, "Installed add-ons");
        var empty = Text("No add-ons yet. Add a VLC Lua script (.lua), or find more online.", "FG.A3");
        empty.HorizontalAlignment = HorizontalAlignment.Center;
        empty.IsHitTestVisible = false;

        var search = Ui.Field(this, "", "Search");
        AutomationProperties.SetName(search, "Search add-ons");

        void Refresh()
        {
            var files = Directory.Exists(AddonsFolder)
                ? Directory.EnumerateFiles(AddonsFolder).Select(Path.GetFileName).OfType<string>()
                    .Where(n => n.Contains(search.Text.Trim(), StringComparison.CurrentCultureIgnoreCase))
                    .Order(StringComparer.CurrentCultureIgnoreCase).ToList()
                : [];
            list.ItemsSource = files;
            empty.Visibility = files.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        search.TextChanged += (_, _) => Refresh();

        var find = new Button { Style = Ui.S("SettingsButton"), Content = "Find more extensions" };
        find.Click += async (_, _) => await Launcher.LaunchUriAsync(new Uri("https://addons.videolan.org/"));
        var add = new Button { Style = Ui.S("SettingsButton"), Content = "Add", Width = 100 };
        add.Click += async (_, _) =>
        {
            var picker = new FileOpenPicker();
            picker.FileTypeFilter.Add(".lua");
            picker.FileTypeFilter.Add(".luac");
            picker.FileTypeFilter.Add(".vlt");
            WinRT.Interop.InitializeWithWindow.Initialize(picker, WindowHandle);
            if (await picker.PickSingleFileAsync() is not { } file) return;
            Directory.CreateDirectory(AddonsFolder);
            File.Copy(file.Path, Path.Combine(AddonsFolder, file.Name), overwrite: true);
            Refresh();
        };
        var remove = new Button { Style = Ui.S("SettingsButton"), Content = "Remove", Width = 100 };
        remove.Click += (_, _) =>
        {
            if (list.SelectedItem is not string name) return;
            var path = Path.Combine(AddonsFolder, name);
            if (File.Exists(path)) File.Delete(path); // our own copy, made by "Add"
            Refresh();
        };

        var tools = new Grid { ColumnSpacing = 10, Margin = new Thickness(0, 10, 0, 0) };
        tools.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(206) });
        tools.ColumnDefinitions.Add(new ColumnDefinition());
        tools.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        tools.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        tools.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        tools.Children.Add(search);
        Grid.SetColumn(find, 2);
        Grid.SetColumn(add, 3);
        Grid.SetColumn(remove, 4);
        tools.Children.Add(find);
        tools.Children.Add(add);
        tools.Children.Add(remove);

        Refresh();
        return new StackPanel
        {
            Children =
            {
                new Border { Padding = new Thickness(0, 10, 0, 10), Child = heading },
                new Grid
                {
                    Height = 190, CornerRadius = new CornerRadius(6), Background = B("BG.B2"),
                    Children = { list, empty },
                },
                tools,
            },
        };
    }

    private static Windows.UI.Color ParseColor(string? hex)
    {
        if (hex is null || !Regex.IsMatch(hex, "^#[0-9A-Fa-f]{6}$")) return Microsoft.UI.Colors.Transparent;
        var v = Convert.ToUInt32(hex[1..], 16);
        return Windows.UI.Color.FromArgb(255, (byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }
}
