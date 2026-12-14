using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using VlcAlHulm.Controls;
using VlcAlHulm.Player;
using VlcAlHulm.Settings;
using Windows.System;

namespace VlcAlHulm;

/// <summary>"Open Network Stream" (Figma 6216:13614), errors, and the table "Keyboard Shortcuts" shows (Player/ShortcutsDialog.cs).</summary>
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

    private ShortcutsDialog? _shortcutsDialog;

    /// <summary>The Keyboard Shortcuts dialog (Player/ShortcutsDialog.cs).</summary>
    private Task ShowShortcutsAsync() =>
        (_shortcutsDialog ??= new ShortcutsDialog(Root, () => ShortcutTable, SetCustomKey, ShowDialogAsync)).ShowAsync();

    /// <summary>A key box of the shortcuts dialog is waiting for its new key: Esc is for it, not the dialog.</summary>
    private bool RecordingKey => _shortcutsDialog?.RecordingKey == true;
}
