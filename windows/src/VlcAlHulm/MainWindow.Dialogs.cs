using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using VlcAlHulm.Controls;
using VlcAlHulm.Settings;

namespace VlcAlHulm;

/// <summary>"Open Network Stream" (Figma 6216:13614) and "Keyboard Shortcuts" (2437:14832).</summary>
public sealed partial class MainWindow
{
    // ───────────────────────────── Open Network Stream ─────────────────────────────

    private void OpenNetwork_Click(object sender, RoutedEventArgs e) => _ = OpenNetworkAsync();

    /// <summary>
    /// One or more URLs, one per line. With a playlist name they are also saved as a playlist;
    /// either way the first one plays and the rest follow in the queue.
    /// </summary>
    private async Task OpenNetworkAsync()
    {
        var urls = Ui.Field(Root, "", "e.g., https://www.example.com/stream.avi");
        urls.AcceptsReturn = true;
        urls.TextWrapping = TextWrapping.NoWrap;
        urls.Height = 194;
        urls.Padding = new Thickness(12, 9, 12, 9);
        ScrollViewer.SetVerticalScrollBarVisibility(urls, ScrollBarVisibility.Auto);
        AutomationProperties.SetName(urls, "Network URL");

        var name = Ui.Field(Root, "", "e.g., Favorite TV Channels");
        AutomationProperties.SetName(name, "Playlist Name");

        var body = new StackPanel { Spacing = 20 };
        body.Children.Add(DialogFrame.Heading(Root, "Network URL", "You can enter multiple links to load."));
        body.Children.Add(urls);
        body.Children.Add(DialogFrame.Heading(Root, "Playlist Name (optional)", "The playlist will be saved and displayed with this title."));
        body.Children.Add(name);

        var dialog = new DialogFrame(Root, "Open Network Stream", body, "Play", 1048);
        dialog.MaxWidth = Math.Max(400, Root.ActualWidth - 48);
        dialog.PrimaryEnabled = false;
        void Update()
        {
            dialog.PrimaryEnabled = ParseStreams(urls.Text).Count > 0;
            dialog.PrimaryText = name.Text.Trim().Length > 0 ? "Save" : "Play";
        }
        urls.TextChanged += (_, _) => Update();
        name.TextChanged += (_, _) => Update();
        dialog.Loaded += (_, _) => urls.Focus(FocusState.Programmatic);

        if (!await ShowDialogAsync(dialog)) return;
        var streams = ParseStreams(urls.Text);
        if (streams.Count == 0) return;
        if (name.Text.Trim().Length > 0) _playlists.Create(name.Text, null, streams);
        Play(streams[0], streams);
    }

    /// <summary>The lines that are absolute, non-file URLs (http, https, rtsp, rtmp, udp, mms, …).</summary>
    private static List<string> ParseStreams(string text) => text
        .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Where(line => Uri.TryCreate(line, UriKind.Absolute, out var uri) && !uri.IsFile && uri.Scheme.Length > 1)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToList();

    // ───────────────────────────── Keyboard Shortcuts ─────────────────────────────

    /// <summary>What the player answers to, by section, as registered in AddShortcuts.</summary>
    private static readonly (string Section, (string Action, string Keys)[] Rows)[] ShortcutTable =
    [
        ("Basic",
        [
            ("Toggle fullscreen", "F"),
            ("Exit fullscreen / close dialog", "esc"),
            ("Hide / show interface", "Ctrl + \\"),
        ]),
        ("Playback",
        [
            ("Play / pause", "Space"),
            ("Stop playback", "S"),
            ("Next track", "N"),
            ("Previous track", "P"),
            ("Previous / next item", "<  /  >"),
            ("Previous / next frame", ",  /  ."),
            ("Short skip back / forward", "←  /  →"),
            ("Very short skip", "Shift + ←  /  →"),
            ("Medium skip", "Alt + ←  /  →"),
            ("Long skip", "Ctrl + ←  /  →"),
        ]),
        ("Audio",
        [
            ("Volume up", "↑"),
            ("Volume down", "↓"),
            ("Mute", "M"),
            ("Cycle audio track", "B"),
        ]),
        ("Subtitles",
        [
            ("Cycle subtitle track", "V"),
        ]),
        ("Open Media",
        [
            ("Open file(s)", "Ctrl + O"),
            ("Open folder", "Ctrl + F"),
            ("Open network stream", "Ctrl + N"),
            ("Open disc", "Ctrl + D"),
            ("Open capture device", "Ctrl + C"),
        ]),
        ("Interface",
        [
            ("Show / hide queue", "Q"),
            ("Show / hide sidebar", "L"),
            ("Take a snapshot", "Shift + S"),
            ("Settings", "Ctrl + P"),
            ("About VLC", "Shift + F1"),
            ("Quit", "Ctrl + Q"),
        ]),
    ];

    private async Task ShowShortcutsAsync()
    {
        var section = "All Fields";

        // Title bar row: search (#151515, radius 6, search icon) and the section picker (200 wide).
        var search = Ui.Field(Root, "", "Search Keyboard Shortcuts...");
        search.Background = Ui.B(Root, "BG.A5");
        search.BorderThickness = new Thickness(0);
        search.MinHeight = 34;
        search.Height = 34;
        search.Padding = new Thickness(42, 7, 12, 0);
        search.Resources["TextControlBackgroundPointerOver"] = Ui.B(Root, "BG.A5");
        search.Resources["TextControlBackgroundFocused"] = Ui.B(Root, "BG.A5");
        AutomationProperties.SetName(search, "Search Keyboard Shortcuts");
        var searchBox = new Grid();
        searchBox.Children.Add(search);
        searchBox.Children.Add(new VIcon
        {
            Glyph = "search", Size = 24, Margin = new Thickness(10, 0, 0, 0), IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Left, Foreground = Ui.B(Root, "FG.A4"),
        });

        var pickerText = Ui.Text(Root, section, "FG.A1");
        var pickerContent = new Grid();
        pickerContent.Children.Add(pickerText);
        pickerContent.Children.Add(new VIcon { Glyph = "chevron.down", Size = 20, HorizontalAlignment = HorizontalAlignment.Right, Foreground = Ui.B(Root, "FG.A3") });
        var picker = new Button
        {
            Style = Ui.S("PlainButton"), Height = 34, CornerRadius = new CornerRadius(6),
            Background = Ui.B(Root, "BG.A5"), Padding = new Thickness(12, 0, 8, 0),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = pickerContent,
        };
        AutomationProperties.SetName(picker, "Section");

        var toolbar = new Grid { ColumnSpacing = 10 };
        toolbar.ColumnDefinitions.Add(new ColumnDefinition());
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });
        toolbar.Children.Add(searchBox);
        Grid.SetColumn(picker, 1);
        toolbar.Children.Add(picker);

        var list = new StackPanel();
        void Fill()
        {
            list.Children.Clear();
            var query = search.Text.Trim();
            list.Children.Add(ShortcutRow(Ui.Text(Root, "Action", "FG.A3"), Ui.Text(Root, "Hotkey", "FG.A3"), Ui.Text(Root, "Global Hotkey", "FG.A3"), header: true));
            var any = false;
            foreach (var (name, rows) in ShortcutTable)
            {
                if (section != "All Fields" && section != name) continue;
                var shown = rows.Where(r => query.Length == 0
                    || r.Action.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                    || Loc.T(r.Action).Contains(query, StringComparison.CurrentCultureIgnoreCase)
                    || r.Keys.Contains(query, StringComparison.CurrentCultureIgnoreCase)).ToList();
                if (shown.Count == 0) continue;
                any = true;
                var title = Ui.Text(Root, name, "FG.A1", 16);
                title.Margin = new Thickness(0, 40, 0, 20);
                list.Children.Add(title);
                var group = new StackPanel { Spacing = 14 };
                foreach (var (action, keys) in shown)
                {
                    group.Children.Add(ShortcutRow(Ui.Text(Root, action, "Text.Heading"), KeyBox(keys), KeyBox(""), header: false));
                }
                list.Children.Add(group);
            }
            if (!any)
            {
                var none = Ui.Text(Root, "No shortcuts match.", "FG.A3");
                none.Margin = new Thickness(0, 40, 0, 0);
                list.Children.Add(none);
            }
        }
        search.TextChanged += (_, _) => Fill();
        picker.Click += (_, _) => MenuSheet.ShowAt(Root, picker,
            new[] { "All Fields" }.Concat(ShortcutTable.Select(s => s.Section))
                .Select(s => new MenuEntry(s, Checked: s == section, Invoke: () => { section = s; pickerText.Text = s; Fill(); }))
                .ToList(), 200);
        Fill();

        var dialog = new DialogFrame(Root, "Keyboard Shortcuts", list, null, 1048, toolbar, cancel: "Close", scroll: true);
        dialog.MaxWidth = Math.Max(400, Root.ActualWidth - 48);
        dialog.Height = Math.Min(800, Math.Max(360, Root.ActualHeight - 96));
        dialog.Loaded += (_, _) => search.Focus(FocusState.Programmatic);
        await ShowDialogAsync(dialog);
    }

    /// <summary>Action, then the two 270px key boxes (Figma: at 379 and 738 of 1008).</summary>
    private static Grid ShortcutRow(FrameworkElement action, FrameworkElement keys, FrameworkElement global, bool header)
    {
        var row = new Grid { MinHeight = header ? 25 : 33 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(379) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(270) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 20 });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(270) });
        if (header)
        {
            keys.HorizontalAlignment = HorizontalAlignment.Center;
            global.HorizontalAlignment = HorizontalAlignment.Center;
        }
        row.Children.Add(action);
        Grid.SetColumn(keys, 1);
        row.Children.Add(keys);
        Grid.SetColumn(global, 3);
        row.Children.Add(global);
        return row;
    }

    private Border KeyBox(string keys)
    {
        var text = Ui.Text(Root, keys, "Text.Heading");
        text.HorizontalAlignment = HorizontalAlignment.Center;
        text.FlowDirection = FlowDirection.LeftToRight; // "<  /  >", "Ctrl + ←" keep their order in Arabic
        return new Border { Height = 33, CornerRadius = new CornerRadius(6), Background = Ui.B(Root, "BG.B2"), Child = text };
    }
}
