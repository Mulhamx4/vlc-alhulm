using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using VlcAlHulm.Controls;
using VlcAlHulm.Settings;
using Windows.System;

namespace VlcAlHulm.Player;

/// <summary>One tab of a player panel: its id, caption, icon, and the code that builds its page.</summary>
internal sealed record PanelTab(string Id, string Label, string Glyph, Func<FrameworkElement> Build);

/// <summary>
/// The pop-up panels over the player (Figma "Controls" variants: video / audio / subtitles,
/// the playback settings and the queue): 400 wide, radius 10, #1B1B1B, a 50px #0E0E0E tab
/// strip with a 2px accent bar under the chosen tab, and an optional footer.
/// </summary>
internal sealed partial class PlayerPanel : Grid
{
    private readonly IReadOnlyList<PanelTab> _tabs;
    private readonly Grid _strip = new();
    private readonly ScrollViewer _page = new() { HorizontalScrollMode = ScrollMode.Disabled };

    public string Selected { get; private set; }

    public event EventHandler<string>? TabChanged;

    public PlayerPanel(IReadOnlyList<PanelTab> tabs, string selected, FrameworkElement? footer = null, double contentPadding = 24)
    {
        _tabs = tabs;
        Selected = tabs.Any(t => t.Id == selected) ? selected : tabs[0].Id;
        Width = 400;
        CornerRadius = new CornerRadius(10);
        Background = Ui.B(this, "BG.A3");
        _page.Padding = new Thickness(contentPadding, 4, contentPadding, 20);
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(50) });
        RowDefinitions.Add(new RowDefinition());
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _strip.Background = Ui.B(this, "BG.B1");
        _strip.Padding = new Thickness(14, 0, 14, 0);
        Children.Add(_strip);
        SetRow(_page, 1);
        Children.Add(_page);
        if (footer is not null)
        {
            SetRow(footer, 2);
            Children.Add(footer);
        }
        Select(Selected);
    }

    public void Select(string id)
    {
        Selected = id;
        BuildStrip();
        Refresh();
        TabChanged?.Invoke(this, id);
    }

    /// <summary>Builds the current tab's page again (after tracks or settings change).</summary>
    public void Refresh()
    {
        var offset = _page.VerticalOffset;
        _page.Content = _tabs.First(t => t.Id == Selected).Build();
        _page.UpdateLayout();
        _page.ChangeView(null, offset, null, disableAnimation: true);
    }

    private void BuildStrip()
    {
        _strip.Children.Clear();
        _strip.ColumnDefinitions.Clear();
        for (var i = 0; i < _tabs.Count; i++)
        {
            var tab = _tabs[i];
            var on = tab.Id == Selected;
            _strip.ColumnDefinitions.Add(new ColumnDefinition());
            var icon = new VIcon { Glyph = on ? tab.Glyph + ".active" : tab.Glyph, Size = 20, Foreground = Ui.B(this, on ? "Accent.Main" : "FG.A3") };
            var caption = Ui.Text(this, tab.Label, on ? "FG.A1" : "FG.A3", 13);
            var button = new Button
            {
                Style = Ui.S("PlainButton"),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Content = new Grid
                {
                    Children =
                    {
                        new StackPanel
                        {
                            Orientation = Orientation.Horizontal, Spacing = 8,
                            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                            Children = { icon, caption },
                        },
                        new Rectangle
                        {
                            Height = 2, VerticalAlignment = VerticalAlignment.Bottom,
                            Fill = on ? Ui.B(this, "Accent.Main") : new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                        },
                    },
                },
            };
            AutomationProperties.SetName(button, tab.Label);
            if (on) AutomationProperties.SetItemStatus(button, "Selected");
            button.Click += (_, _) => { if (Selected != tab.Id) Select(tab.Id); };
            SetColumn(button, i);
            _strip.Children.Add(button);
        }
    }
}

/// <summary>The pieces the panel pages are made of.</summary>
internal static class Kit
{
    /// <summary>"Embedded Tracks", "Output Device" …: 14px #6B6B6B, with optional icon buttons on the right.</summary>
    public static Grid ListTitle(FrameworkElement owner, string text, params Button[] tools)
    {
        var grid = new Grid { Height = 52, Margin = new Thickness(0, 6, 0, 0) };
        grid.Children.Add(Ui.Text(owner, text, "FG.A3"));
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var tool in tools) bar.Children.Add(tool);
        grid.Children.Add(bar);
        return grid;
    }

    /// <summary>A track or device: the accent tick in a 34px column when it's the chosen one, then its name.</summary>
    public static Button Choice(FrameworkElement owner, string text, bool chosen, Action pick)
    {
        var tick = new VIcon { Glyph = "tick", Size = 20, Foreground = Ui.B(owner, "Accent.Main"), Opacity = chosen ? 1 : 0 };
        var label = Ui.Text(owner, text, "FG.A1");
        var row = new Grid { ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(34) }, new ColumnDefinition() } };
        row.Children.Add(tick);
        Grid.SetColumn(label, 1);
        row.Children.Add(label);
        var button = new Button
        {
            Style = Ui.S("PlainButton"), Height = 44,
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = row,
        };
        AutomationProperties.SetName(button, text);
        if (chosen) AutomationProperties.SetItemStatus(button, "Selected");
        button.Click += (_, _) => pick();
        return button;
    }

    public static Button Tool(FrameworkElement owner, string glyph, string name, Action click, bool active = false)
    {
        var button = new Button
        {
            Style = Ui.S("PlainButton"),
            Content = new VIcon { Glyph = glyph, Size = 22, Foreground = Ui.B(owner, active ? "Accent.Main" : "FG.A3") },
        };
        AutomationProperties.SetName(button, name);
        if (active) AutomationProperties.SetItemStatus(button, "On");
        ToolTipService.SetToolTip(button, name);
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>"Show Preferences": 360x32, #0E0E0E, radius 4, centred #6B6B6B text.</summary>
    public static Button WideButton(FrameworkElement owner, string text, Action click)
    {
        var caption = Ui.Text(owner, text, "FG.A3");
        caption.HorizontalAlignment = HorizontalAlignment.Center;
        var button = new Button
        {
            Style = Ui.S("PlainButton"), Height = 32, CornerRadius = new CornerRadius(4),
            HorizontalAlignment = HorizontalAlignment.Stretch, Background = Ui.B(owner, "BG.B1"), Content = caption,
        };
        AutomationProperties.SetName(button, text);
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>"Defaults", "Synchronization" …: 16px medium headings.</summary>
    public static TextBlock Heading(FrameworkElement owner, string text)
    {
        var heading = Ui.Text(owner, text, "Text.Heading", 16);
        heading.FontWeight = FontWeights.Medium;
        heading.Margin = new Thickness(0, 20, 0, 6);
        return heading;
    }

    /// <summary>1px #222 rule between sections, across the whole panel.</summary>
    public static Rectangle Rule(FrameworkElement owner) => new()
    {
        Height = 1, Margin = new Thickness(-24, 16, -24, 0), Fill = Ui.B(owner, "BG.A1"),
    };

    /// <summary>Label on the left (#6B6B6B), control on the right.</summary>
    public static Grid Row(FrameworkElement owner, string label, FrameworkElement control, double minHeight = 52)
    {
        var grid = new Grid { MinHeight = minHeight, ColumnSpacing = 12 };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var text = Ui.Text(owner, label, "FG.A3");
        ToolTipService.SetToolTip(text, label);
        grid.Children.Add(text);
        control.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(control, 1);
        grid.Children.Add(control);
        return grid;
    }

    /// <summary>136x32 #0E0E0E value box ("1", "English", "0.000 s"); commits on Enter or when left. Null commit = read-only.</summary>
    public static TextBox Value(FrameworkElement owner, string text, string name, Action<string>? commit, double width = 136)
    {
        var box = Ui.Field(owner, text);
        box.Width = width;
        box.MinHeight = 32;
        box.Height = 32;
        box.Padding = new Thickness(12, 5, 12, 0);
        box.CornerRadius = new CornerRadius(4);
        box.BorderThickness = new Thickness(0);
        box.Background = Ui.B(owner, "BG.B1");
        box.Foreground = Ui.B(owner, "FG.A1");
        box.Resources["TextControlBackgroundPointerOver"] = Ui.B(owner, "BG.B1");
        box.Resources["TextControlBackgroundFocused"] = Ui.B(owner, "BG.B1");
        AutomationProperties.SetName(box, name);
        if (commit is null)
        {
            box.IsReadOnly = true;
            return box;
        }
        var last = text;
        void Commit()
        {
            if (box.Text == last) return;
            last = box.Text;
            commit(box.Text.Trim());
        }
        box.LostFocus += (_, _) => Commit();
        box.KeyDown += (_, e) => { if (e.Key == VirtualKey.Enter) Commit(); };
        return box;
    }

    /// <summary>Dropdown: 48 high, radius 6, 2px #0E0E0E frame, value and chevron. Null pick = shown but unavailable.</summary>
    public static Border Dropdown(FrameworkElement owner, string name, IReadOnlyList<string> options, string current,
                                  Action<string>? pick, double width = 220)
    {
        var value = Ui.Text(owner, current, "FG.A1");
        value.Margin = new Thickness(0, 0, 30, 0);
        var chevron = new VIcon { Glyph = "chevron.down", Size = 20, HorizontalAlignment = HorizontalAlignment.Right, Foreground = Ui.B(owner, "FG.A1") };
        var button = new Button
        {
            Style = Ui.S("PlainButton"),
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(16, 0, 16, 0),
            Content = new Grid { Children = { value, chevron } },
            IsEnabled = pick is not null,
        };
        AutomationProperties.SetName(button, name);
        AutomationProperties.SetItemStatus(button, current);
        if (pick is null) ToolTipService.SetToolTip(button, "Not available with this version of VLC");
        else
        {
            var menu = new MenuFlyout { Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedLeft };
            foreach (var option in options)
            {
                var item = new RadioMenuFlyoutItem { Text = option, IsChecked = option == current, GroupName = name, FontFamily = Ui.Font };
                item.Click += (_, _) =>
                {
                    value.Text = option;
                    AutomationProperties.SetItemStatus(button, option);
                    pick(option);
                };
                menu.Items.Add(item);
            }
            button.Flyout = menu;
        }
        return new Border
        {
            Width = width, Height = 48, CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(2), BorderBrush = Ui.B(owner, "BG.B1"), Background = Ui.B(owner, "BG.A3"),
            Opacity = pick is null ? 0.6 : 1, Child = button,
        };
    }

    /// <summary>"Flip": None | Horizontal | Vertical, 42 high; the chosen cell #371F06 with accent text.</summary>
    public static Border Segmented(FrameworkElement owner, string name, IReadOnlyList<string> options, string current, Action<string> pick)
    {
        var grid = new Grid { ColumnSpacing = 2 };
        for (var i = 0; i < options.Count; i++)
        {
            var option = options[i];
            var on = option == current;
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            var caption = Ui.Text(owner, option, on ? "Accent.Main" : "FG.A3");
            caption.HorizontalAlignment = HorizontalAlignment.Center;
            var cell = new Button
            {
                Style = Ui.S("PlainButton"), CornerRadius = new CornerRadius(4),
                HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
                Background = Ui.B(owner, on ? "BG.AccentBright" : "BG.A3"), Content = caption,
            };
            AutomationProperties.SetName(cell, $"{name}: {option}");
            if (on) AutomationProperties.SetItemStatus(cell, "Selected");
            cell.Click += (_, _) => pick(option);
            Grid.SetColumn(cell, i);
            grid.Children.Add(cell);
        }
        return new Border
        {
            Height = 42, CornerRadius = new CornerRadius(6), Padding = new Thickness(2),
            Background = Ui.B(owner, "BG.B1"), Child = grid,
        };
    }

    /// <summary>"Expand Settings ›" bar (44 high, #0E0E0E, radius 6) that shows or hides what follows it.</summary>
    public static StackPanel Expander(FrameworkElement owner, string name, bool open, Action<bool> changed, Func<FrameworkElement> body)
    {
        var caption = Ui.Text(owner, open ? "Collapse Settings" : "Expand Settings", "FG.A3");
        var chevron = new VIcon { Glyph = open ? "chevron.down" : "chevron.right", Size = 20, HorizontalAlignment = HorizontalAlignment.Right, Foreground = Ui.B(owner, "FG.A3") };
        var header = new Button
        {
            Style = Ui.S("PlainButton"), Height = 44, CornerRadius = new CornerRadius(6),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(16, 0, 16, 0), Background = Ui.B(owner, "BG.B1"),
            Content = new Grid { Children = { caption, chevron } },
        };
        AutomationProperties.SetName(header, name);
        AutomationProperties.SetItemStatus(header, open ? "Expanded" : "Collapsed");
        var panel = new StackPanel { Spacing = 8, Children = { header } };
        if (open) panel.Children.Add(body());
        header.Click += (_, _) => changed(!open);
        return panel;
    }

    public static TextBlock Note(FrameworkElement owner, string text)
    {
        var note = Ui.Text(owner, text, "FG.A4", 13);
        note.TextWrapping = TextWrapping.Wrap;
        note.TextTrimming = TextTrimming.None;
        note.Margin = new Thickness(0, 12, 0, 0);
        return note;
    }
}
