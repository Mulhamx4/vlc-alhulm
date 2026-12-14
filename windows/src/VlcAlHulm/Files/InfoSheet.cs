using System.Diagnostics;
using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using VlcAlHulm.Controls;
using VlcAlHulm.Engine;
using VlcAlHulm.Player;
using VlcAlHulm.Settings;
using Windows.ApplicationModel.DataTransfer;
using MediaLibrary = VlcAlHulm.Library.Library;

namespace VlcAlHulm.Files;

/// <summary>
/// Plan 1 note 18: Info for a folder and Properties for a file, as one sheet in the app's own dialog
/// (F0.2): a picture or icon with the name, the facts in labelled rows, and the path with Copy and
/// Show in Explorer. A file's streams and tags come from libvlc's parser (<see cref="PlayerEngine.ParseAsync"/>).
/// Plan 5, C3: its own class.
/// </summary>
/// <param name="root">Gives the theme's brushes and the window's height.</param>
/// <param name="engine">Reads a file's streams and tags.</param>
/// <param name="dialogs">The app's dialog host.</param>
internal sealed class InfoSheet(FrameworkElement root, PlayerEngine engine, Dialogs dialogs)
{
    private sealed record InfoSection(string? Heading, List<(string Label, string Value)> Rows);

    public async Task ShowFolderInfoAsync(string folder)
    {
        var info = new DirectoryInfo(folder);
        var (videos, songs, folders, bytes) = await Task.Run(() =>
        {
            int v = 0, m = 0, d = 0;
            long size = 0;
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
            };
            foreach (var item in info.EnumerateFileSystemInfos("*", options))
            {
                if (item is DirectoryInfo) { d++; continue; }
                if (MediaLibrary.IsVideo(item.FullName)) v++;
                else if (MediaLibrary.IsPlayable(item.FullName)) m++;
                try { size += ((FileInfo)item).Length; } catch (IOException) { }
            }
            return (v, m, d, size);
        });
        var rows = new List<(string, string)>
        {
            ("Videos", videos.ToString(CultureInfo.CurrentCulture)),
            ("Songs", songs.ToString(CultureInfo.CurrentCulture)),
            ("Folders", folders.ToString(CultureInfo.CurrentCulture)),
            ("Size", MainWindow.FormatSize(bytes)),
            ("Modified", info.LastWriteTime.ToString("g", CultureInfo.CurrentCulture)),
        };
        var name = info.Name.Length > 0 ? info.Name : folder;
        await ShowInfoAsync("Info", name, Loc.T("Folder"), "folder", null, [new InfoSection(null, rows)], folder, isFolder: true);
    }

    public async Task ShowPropertiesAsync(string path)
    {
        if (!File.Exists(path))
        {
            await dialogs.ShowMessageAsync(MainWindow.DisplayName(path), path);
            return;
        }
        var info = new FileInfo(path);
        var factsTask = engine.ParseAsync(path);
        var pictureTask = MainWindow.ShellPictureAsync(path, 256);
        var facts = await factsTask;
        var picture = await pictureTask;
        var music = Glyphs.ForEntry(false, path) == "music";

        var general = new List<(string, string)>
        {
            ("Size", MainWindow.FormatSize(info.Length)),
            ("Modified", info.LastWriteTime.ToString("g", CultureInfo.CurrentCulture)),
        };
        var kind = Loc.T(music ? "Song" : "Video");
        if (facts is { Duration: > 0 })
        {
            general.Insert(0, ("Duration", MainWindow.Format(facts.Duration)));
            kind += " · " + MainWindow.Format(facts.Duration);
        }
        var sections = new List<InfoSection> { new(null, general) };
        if (facts is not null && facts.Streams.Count > 0)
        {
            var streams = new List<(string, string)>();
            foreach (var group in facts.Streams.GroupBy(s => s.Kind))
            {
                var n = 0;
                var several = group.Count() > 1;
                foreach (var stream in group)
                {
                    n++;
                    streams.Add((Loc.T(group.Key) + (several ? $" {n}" : ""), StreamLine(stream)));
                }
            }
            sections.Add(new InfoSection("Streams", streams));
        }
        if (facts is not null)
        {
            // With no title of its own, libvlc gives the file's name as its title: that says nothing new.
            var tags = facts.Tags.Where(t => !(t.Key == "Title" && t.Value == info.Name)).Select(t => (t.Key, t.Value)).ToList();
            if (tags.Count > 0) sections.Add(new InfoSection("Tags", tags));
        }
        await ShowInfoAsync("Properties", info.Name, kind, music ? "music" : "video", picture, sections, path, isFolder: false);
    }

    /// <summary>"H264 · 1920 × 1080 · 25 fps · 4.2 Mb/s", "AAC · 2 channels · 48 kHz · English".</summary>
    private static string StreamLine(PlayerEngine.StreamFacts s)
    {
        var parts = new List<string> { s.Codec };
        if (s.Width > 0) parts.Add($"{s.Width} × {s.Height}");
        if (s.FrameRate > 0) parts.Add(string.Format(CultureInfo.CurrentCulture, "{0:0.##} fps", s.FrameRate));
        if (s.Channels > 0) parts.Add(string.Format(Loc.T(s.Channels == 1 ? "{0} channel" : "{0} channels"), s.Channels));
        if (s.SampleRate > 0) parts.Add(string.Format(CultureInfo.CurrentCulture, "{0:0.#} kHz", s.SampleRate / 1000.0));
        if (s.Bitrate > 0) parts.Add(s.Bitrate >= 1_000_000
            ? string.Format(CultureInfo.CurrentCulture, "{0:0.#} Mb/s", s.Bitrate / 1_000_000.0)
            : string.Format(CultureInfo.CurrentCulture, "{0:0} kb/s", s.Bitrate / 1000.0));
        if (s.Language is { } language) parts.Add(language);
        if (s.Description is { } description && description != s.Language) parts.Add(description);
        return string.Join(" · ", parts.Where(p => p.Length > 0));
    }

    private async Task ShowInfoAsync(string title, string name, string kind, string glyph, ImageSource? picture,
                                     IEnumerable<InfoSection> sections, string path, bool isFolder)
    {
        var body = new StackPanel { Spacing = 18 };

        // The head: the picture (or the icon) beside the name and what it is.
        var box = new Grid { Width = 112, Height = 63, CornerRadius = new CornerRadius(6), Background = Ui.B(root, "BG.A1") };
        box.Children.Add(new VIcon { Glyph = glyph, Size = 28, Foreground = Ui.B(root, "FG.A3") });
        if (picture is not null) box.Children.Add(new Image { Source = picture, Stretch = Stretch.UniformToFill });
        var nameText = Ui.Text(root, name, "FG.A1", 17, semibold: true);
        nameText.TextWrapping = TextWrapping.Wrap;
        nameText.IsTextSelectionEnabled = true;
        var titles = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center, Children = { nameText, Ui.Text(root, kind, "FG.A3", 13) } };
        var head = new Grid { ColumnSpacing = 16 };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(titles, 1);
        head.Children.Add(box);
        head.Children.Add(titles);
        body.Children.Add(head);

        foreach (var section in sections)
        {
            var panel = new StackPanel { Spacing = 8 };
            if (section.Heading is { } heading) panel.Children.Add(Kit.Heading(root, heading));
            foreach (var (label, value) in section.Rows) panel.Children.Add(InfoRow(label, value));
            body.Children.Add(panel);
        }

        // Where it is, with Copy and Show in Explorer.
        var pathText = Ui.Text(root, path, "FG.A1");
        pathText.TextWrapping = TextWrapping.Wrap;
        pathText.IsTextSelectionEnabled = true;
        AutomationProperties.SetName(pathText, $"Location: {path}");
        var copy = Kit.Tool(root, "copy", "Copy path", () => { });
        copy.Click += async (_, _) =>
        {
            var package = new DataPackage();
            package.SetText(path);
            Clipboard.SetContent(package);
            if (copy.Content is not VIcon icon) return;
            icon.Glyph = "check.active"; // copied
            await Task.Delay(1500);
            icon.Glyph = "copy";
        };
        var explorer = Kit.Tool(root, "open", "Show in Explorer", () =>
            Process.Start(new ProcessStartInfo("explorer.exe", isFolder ? $"\"{path}\"" : $"/select,\"{path}\"") { UseShellExecute = false }));
        var where = new Grid { ColumnSpacing = 8 };
        where.ColumnDefinitions.Add(new ColumnDefinition());
        where.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Top, Children = { copy, explorer } };
        Grid.SetColumn(tools, 1);
        where.Children.Add(pathText);
        where.Children.Add(tools);
        body.Children.Add(new StackPanel { Spacing = 8, Children = { Kit.Heading(root, "Location"), where } });

        var dialog = new DialogFrame(root, title, body, null, 600, cancel: "Close", scroll: true);
        dialog.MaxHeight = Math.Max(240, root.ActualHeight - 96);
        await dialogs.ShowAsync(dialog);
    }

    /// <summary>A label (140 px, dim) and its value (wrapped, selectable so it can be copied).</summary>
    private Grid InfoRow(string label, string value)
    {
        var row = new Grid { ColumnSpacing = 12 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        var name = Ui.Text(root, Loc.T(label), "FG.A3");
        name.VerticalAlignment = VerticalAlignment.Top;
        var text = Ui.Text(root, value, "FG.A1");
        text.TextWrapping = TextWrapping.Wrap;
        text.IsTextSelectionEnabled = true;
        text.VerticalAlignment = VerticalAlignment.Top;
        AutomationProperties.SetName(text, $"{label}: {value}");
        Grid.SetColumn(text, 1);
        row.Children.Add(name);
        row.Children.Add(text);
        return row;
    }
}
