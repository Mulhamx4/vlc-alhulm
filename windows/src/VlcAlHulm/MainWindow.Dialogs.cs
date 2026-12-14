using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using VlcAlHulm.Controls;
using VlcAlHulm.Player;
using VlcAlHulm.Settings;
using Windows.System;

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

    // ───────────────────────────── Errors (plan 5, C5) ─────────────────────────────

    private bool _showingError; // one error dialog at a time: a burst of errors is in the log

    /// <summary>An error nobody caught (App.UnhandledException): already logged; said here, and the app goes on.</summary>
    internal void ShowError(Exception error) => DispatcherQueue.EnqueueGuarded(async () =>
    {
        if (_showingError) return;
        _showingError = true;
        try
        {
            var message = Loc.T("VLC الحلم ran into a problem and carried on. The details are in the log.")
                + Environment.NewLine + Environment.NewLine + error.Message;
            var dialog = new DialogFrame(Root, "Something went wrong", MessageText(message), "Open logs folder", 520, cancel: "Close");
            if (await ShowDialogAsync(dialog))
            {
                var logs = Path.GetDirectoryName(Path.GetFullPath(Log.FilePath))!;
                Directory.CreateDirectory(logs);
                await Launcher.LaunchFolderPathAsync(logs);
            }
        }
        finally { _showingError = false; }
    });

    // ───────────────────────────── Keyboard Shortcuts ─────────────────────────────

    /// <summary>What the player answers to, by section: every command that has keys or can be given one.</summary>
    private List<(string Section, (string Id, string Action, string Keys, bool CanChange)[] Rows)> ShortcutTable =>
        Commands.Where(c => c.Keys.Length > 0 || KeysCanChange(c))
            .GroupBy(c => c.Section)
            .Select(g => (g.Key, g.Select(c => (c.Id, c.Name, c.AllKeys, KeysCanChange(c))).ToArray()))
            .ToList();

    private bool _recordingKey; // a key box is waiting for its new key: Esc is for it, not the dialog

    /// <summary>The modifiers held now, for the key being recorded.</summary>
    private static VirtualKeyModifiers HeldModifiers()
    {
        var held = VirtualKeyModifiers.None;
        bool Down(VirtualKey key) => InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        if (Down(VirtualKey.Control)) held |= VirtualKeyModifiers.Control;
        if (Down(VirtualKey.Menu)) held |= VirtualKeyModifiers.Menu;
        if (Down(VirtualKey.Shift)) held |= VirtualKeyModifiers.Shift;
        return held;
    }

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

        var table = ShortcutTable;
        var list = new StackPanel();
        DialogFrame? dialog = null;
        string? recording = null; // the command whose key box waits for a key
        var status = Ui.Text(Root, "Click a key to change it.", "FG.A3");
        status.TextWrapping = TextWrapping.Wrap;
        status.Margin = new Thickness(0, 0, 0, 16);
        AutomationProperties.SetAutomationId(status, "ShortcutStatus");

        void StopRecording()
        {
            recording = null;
            // Esc goes on to the dialog's own key handler after this one: it is let go once that has run.
            DispatcherQueue.EnqueueGuarded(() =>
            {
                _recordingKey = false;
                if (dialog is not null) dialog.KeepsEscape = false;
            });
        }

        // A key box: click it, then press the new key (Backspace removes the key, Esc keeps the old one).
        FrameworkElement KeyCell(string id, string action, string keys, bool canChange)
        {
            var box = KeyBox(keys);
            if (!canChange) return box;
            var button = new Button
            {
                Style = Ui.S("PlainButton"), Padding = new Thickness(0), CornerRadius = new CornerRadius(6),
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Stretch, Content = box,
            };
            AutomationProperties.SetAutomationId(button, "key:" + id);
            AutomationProperties.SetName(button, keys.Length > 0 ? keys : Loc.T("No key"));
            AutomationProperties.SetHelpText(button, Loc.T(action));
            button.Click += (_, _) =>
            {
                if (recording is not null) { Fill(); }
                recording = id;
                _recordingKey = true;
                if (dialog is not null) dialog.KeepsEscape = true;
                ((TextBlock)box.Child).Text = Loc.T("Press a key");
                box.Background = Ui.B(Root, "Accent.Main");
                status.Text = Loc.T("Press the new key. Backspace removes the key; Esc keeps it.");
                button.Focus(FocusState.Programmatic);
            };
            button.PreviewKeyDown += (_, e) =>
            {
                if (recording != id) return;
                var key = e.Key;
                if (key is VirtualKey.Shift or VirtualKey.Control or VirtualKey.Menu or VirtualKey.LeftShift or VirtualKey.RightShift
                    or VirtualKey.LeftControl or VirtualKey.RightControl or VirtualKey.LeftMenu or VirtualKey.RightMenu
                    or VirtualKey.LeftWindows or VirtualKey.RightWindows) return; // wait for the key itself
                e.Handled = true;
                if (key == VirtualKey.Tab) { StopRecording(); Fill(); return; }
                if (key == VirtualKey.Escape)
                {
                    StopRecording();
                    status.Text = Loc.T("The key stays as it was.");
                    Fill();
                    return;
                }
                KeyChord? chord = key == VirtualKey.Back ? null : new KeyChord(key, HeldModifiers());
                StopRecording();
                var from = SetCustomKey(id, chord);
                table = ShortcutTable;
                status.Text = chord is not { } given ? string.Format(Loc.T("\"{0}\" has no key now."), Loc.T(action))
                    : from is null ? string.Format(Loc.T("\"{0}\" is now {1}."), Loc.T(action), given)
                    : string.Format(Loc.T("\"{0}\" is now {1}; \"{2}\" lost it."), Loc.T(action), given, Loc.T(from));
                Fill();
            };
            return button;
        }

        void Fill()
        {
            list.Children.Clear();
            list.Children.Add(status);
            var query = search.Text.Trim();
            list.Children.Add(ShortcutRow(Ui.Text(Root, "Action", "FG.A3"), Ui.Text(Root, "Hotkey", "FG.A3"), Ui.Text(Root, "Global Hotkey", "FG.A3"), header: true));
            var any = false;
            foreach (var (name, rows) in table)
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
                foreach (var (id, action, keys, canChange) in shown)
                {
                    group.Children.Add(ShortcutRow(Ui.Text(Root, action, "Text.Heading"), KeyCell(id, action, keys, canChange), KeyBox(""), header: false));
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
            new[] { "All Fields" }.Concat(table.Select(s => s.Section))
                .Select(s => new MenuEntry(s, Checked: s == section, Invoke: () => { section = s; pickerText.Text = s; Fill(); }))
                .ToList(), 200);
        Fill();

        dialog = new DialogFrame(Root, "Keyboard Shortcuts", list, null, 1048, toolbar, cancel: "Close", scroll: true);
        dialog.MaxWidth = Math.Max(400, Root.ActualWidth - 48);
        dialog.Height = Math.Min(800, Math.Max(360, Root.ActualHeight - 96));
        dialog.Loaded += (_, _) => search.Focus(FocusState.Programmatic);
        await ShowDialogAsync(dialog);
        _recordingKey = false;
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
