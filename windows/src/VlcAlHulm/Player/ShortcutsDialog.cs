using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using VlcAlHulm.Controls;
using VlcAlHulm.Settings;
using Windows.System;

namespace VlcAlHulm.Player;

/// <summary>
/// "Keyboard Shortcuts" (Figma 2437:14832): every command with its keys, searchable and by section; a key box
/// takes a new key (Backspace removes it, Esc keeps the old one). Plan 5, C3: its own class.
/// </summary>
/// <param name="root">Gives the theme's brushes, the window's size and the UI thread.</param>
/// <param name="readTable">The commands by section, read again after each change.</param>
/// <param name="setKey">Gives a command a key (null removes it); returns the command that lost the key, if one did.</param>
/// <param name="showDialog">The app's dialog host.</param>
internal sealed class ShortcutsDialog(FrameworkElement root,
    Func<List<(string Section, (string Id, string Action, string Keys, bool CanChange)[] Rows)>> readTable,
    Func<string, KeyChord?, string?> setKey, Func<DialogFrame, Task<bool>> showDialog)
{
    /// <summary>A key box is waiting for its new key: Esc is for it, not the dialog.</summary>
    public bool RecordingKey { get; private set; }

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

    /// <summary>Shows the dialog until it is closed.</summary>
    public async Task ShowAsync()
    {
        var section = "All Fields";

        // Title bar row: search (#151515, radius 6, search icon) and the section picker (200 wide).
        var search = Ui.Field(root, "", "Search Keyboard Shortcuts...");
        search.Background = Ui.B(root, "BG.A5");
        search.BorderThickness = new Thickness(0);
        search.MinHeight = 34;
        search.Height = 34;
        search.Padding = new Thickness(42, 7, 12, 0);
        search.Resources["TextControlBackgroundPointerOver"] = Ui.B(root, "BG.A5");
        search.Resources["TextControlBackgroundFocused"] = Ui.B(root, "BG.A5");
        AutomationProperties.SetName(search, "Search Keyboard Shortcuts");
        var searchBox = new Grid();
        searchBox.Children.Add(search);
        searchBox.Children.Add(new VIcon
        {
            Glyph = "search", Size = 24, Margin = new Thickness(10, 0, 0, 0), IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Left, Foreground = Ui.B(root, "FG.A4"),
        });

        var pickerText = Ui.Text(root, section, "FG.A1");
        var pickerContent = new Grid();
        pickerContent.Children.Add(pickerText);
        pickerContent.Children.Add(new VIcon { Glyph = "chevron.down", Size = 20, HorizontalAlignment = HorizontalAlignment.Right, Foreground = Ui.B(root, "FG.A3") });
        var picker = new Button
        {
            Style = Ui.S("PlainButton"), Height = 34, CornerRadius = new CornerRadius(6),
            Background = Ui.B(root, "BG.A5"), Padding = new Thickness(12, 0, 8, 0),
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

        var table = readTable();
        var list = new StackPanel();
        DialogFrame? dialog = null;
        string? recording = null; // the command whose key box waits for a key
        var status = Ui.Text(root, "Click a key to change it.", "FG.A3");
        status.TextWrapping = TextWrapping.Wrap;
        status.Margin = new Thickness(0, 0, 0, 16);
        AutomationProperties.SetAutomationId(status, "ShortcutStatus");

        void StopRecording()
        {
            recording = null;
            // Esc goes on to the dialog's own key handler after this one: it is let go once that has run.
            root.DispatcherQueue.EnqueueGuarded(() =>
            {
                RecordingKey = false;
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
                RecordingKey = true;
                if (dialog is not null) dialog.KeepsEscape = true;
                ((TextBlock)box.Child).Text = Loc.T("Press a key");
                box.Background = Ui.B(root, "Accent.Main");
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
                var from = setKey(id, chord);
                table = readTable();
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
            list.Children.Add(ShortcutRow(Ui.Text(root, "Action", "FG.A3"), Ui.Text(root, "Hotkey", "FG.A3"), Ui.Text(root, "Global Hotkey", "FG.A3"), header: true));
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
                var title = Ui.Text(root, name, "FG.A1", 16);
                title.Margin = new Thickness(0, 40, 0, 20);
                list.Children.Add(title);
                var group = new StackPanel { Spacing = 14 };
                foreach (var (id, action, keys, canChange) in shown)
                {
                    group.Children.Add(ShortcutRow(Ui.Text(root, action, "Text.Heading"), KeyCell(id, action, keys, canChange), KeyBox(""), header: false));
                }
                list.Children.Add(group);
            }
            if (!any)
            {
                var none = Ui.Text(root, "No shortcuts match.", "FG.A3");
                none.Margin = new Thickness(0, 40, 0, 0);
                list.Children.Add(none);
            }
        }
        search.TextChanged += (_, _) => Fill();
        picker.Click += (_, _) => MenuSheet.ShowAt(root, picker,
            new[] { "All Fields" }.Concat(table.Select(s => s.Section))
                .Select(s => new MenuEntry(s, Checked: s == section, Invoke: () => { section = s; pickerText.Text = s; Fill(); }))
                .ToList(), 200);
        Fill();

        dialog = new DialogFrame(root, "Keyboard Shortcuts", list, null, 1048, toolbar, cancel: "Close", scroll: true);
        dialog.MaxWidth = Math.Max(400, root.ActualWidth - 48);
        dialog.Height = Math.Min(800, Math.Max(360, root.ActualHeight - 96));
        dialog.Loaded += (_, _) => search.Focus(FocusState.Programmatic);
        await showDialog(dialog);
        RecordingKey = false;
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
        var text = Ui.Text(root, keys, "Text.Heading");
        text.HorizontalAlignment = HorizontalAlignment.Center;
        text.FlowDirection = FlowDirection.LeftToRight; // "<  /  >", "Ctrl + ←" keep their order in Arabic
        return new Border { Height = 33, CornerRadius = new CornerRadius(6), Background = Ui.B(root, "BG.B2"), Child = text };
    }
}
