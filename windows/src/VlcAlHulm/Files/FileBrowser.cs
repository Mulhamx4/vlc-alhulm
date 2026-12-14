using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using VlcAlHulm.Controls;
using VlcAlHulm.Library;
using VlcAlHulm.Settings;
using MediaLibrary = VlcAlHulm.Library.Library;

namespace VlcAlHulm.Files;

/// <summary>
/// Plan 1 note 17: the app's own file browser, on the dialog frame. Places on the left (Videos, Music,
/// Downloads, Desktop, Documents, Pictures, then the drives); on the right the crumbs of the folder and
/// its folders and files as rows, a folder saying what it holds (note 21). The toolbar filters by the
/// pick's own type or every file, and "System dialog" hands this one pick to Windows. One file is
/// chosen with a click (a double-click opens it at once), several by clicking each; a folder pick
/// takes the folder shown; a save takes a name, and says so when it would replace a file.
/// Plan 5, C3: its own class, given only what it uses.
/// </summary>
/// <param name="root">Gives the theme's brushes and hosts the dialog.</param>
/// <param name="showDialog">Shows a dialog frame; true when its main button was chosen.</param>
/// <param name="systemDialog">Windows' own dialog, for "System dialog".</param>
/// <param name="summaries">The folder summaries the library's tiles share (note 21), by folder and modified time.</param>
internal sealed class FileBrowser(FrameworkElement root, Func<DialogFrame, Task<bool>> showDialog,
    Func<PickRequest, Task<IReadOnlyList<string>>> systemDialog, Dictionary<string, (DateTime Written, FolderSummary? Summary)> summaries)
{
    private const int BrowserRowLimit = 3000; // a folder with more shows the first ones and says so
    private readonly Dictionary<PickStart, string> _lastBrowsed = [];

    public async Task<IReadOnlyList<string>> BrowseAsync(PickRequest request)
    {
        var folder = FilePicking.StartFolder(request.StartIn is null && _lastBrowsed.TryGetValue(request.Start, out var last)
            ? request with { StartIn = last } : request);
        var filter = request.Filter;
        var selected = new List<string>();
        var systemAsked = false;
        var save = request.Mode == PickMode.Save;
        var folders = request.Mode == PickMode.Folder;

        var crumbs = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        var rows = new StackPanel { Spacing = 2 };
        var list = new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var name = Ui.Field(root, request.SuggestedName, Loc.T("File name"));
        AutomationProperties.SetName(name, "File name");
        var warning = Ui.Text(root, "", "Accent.Main", 13);
        warning.TextWrapping = TextWrapping.Wrap;
        warning.TextTrimming = TextTrimming.None;

        var right = new Grid { RowSpacing = 12 };
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        right.Children.Add(new ScrollViewer
        {
            Content = crumbs, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            HorizontalScrollMode = ScrollMode.Enabled, VerticalScrollMode = ScrollMode.Disabled,
        });
        Grid.SetRow(list, 1);
        right.Children.Add(list);
        if (save)
        {
            var saveRow = new StackPanel { Spacing = 6, Children = { name, warning } };
            Grid.SetRow(saveRow, 2);
            right.Children.Add(saveRow);
        }

        var places = new StackPanel { Spacing = 2 };
        var body = new Grid { ColumnSpacing = 16 };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
        body.ColumnDefinitions.Add(new ColumnDefinition());
        body.Children.Add(new ScrollViewer { Content = places, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Grid.SetColumn(right, 1);
        body.Children.Add(right);

        // Toolbar: the type filter (this pick's own type, or every file) and Windows' dialog.
        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(10, 0, 0, 0) };
        var dialog = new DialogFrame(root, request.Title, body, PrimaryLabel(request), 880, toolbar);
        dialog.Height = Math.Min(640, Math.Max(380, root.ActualHeight - 96));
        dialog.MaxWidth = Math.Max(480, root.ActualWidth - 48);

        void Refresh()
        {
            ShowCrumbs();
            ShowRows();
            Validate();
        }

        void Validate()
        {
            var target = save ? SaveTarget() : null;
            warning.Text = target is not null && File.Exists(target) ? Loc.T("A file with this name is already here. Saving replaces it.") : "";
            dialog.PrimaryText = Loc.T(target is not null && File.Exists(target) ? "Replace" : PrimaryLabel(request));
            dialog.PrimaryEnabled = request.Mode switch
            {
                PickMode.Folder => Directory.Exists(folder),
                PickMode.Save => target is not null,
                _ => selected.Count > 0,
            };
        }

        string? SaveTarget()
        {
            var typed = name.Text.Trim();
            if (typed.Length == 0 || typed.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || !Directory.Exists(folder)) return null;
            // A name typed without its type gets the first one of the filter.
            if (Path.GetExtension(typed).Length == 0 && filter.Extensions.Length > 0) typed += filter.Extensions[0];
            return Path.Combine(folder, typed);
        }

        void Go(string target)
        {
            folder = target;
            if (request.Mode != PickMode.OpenMany) selected.Clear();
            Refresh();
            list.ChangeView(null, 0, null, disableAnimation: true);
        }

        void ShowCrumbs()
        {
            crumbs.Children.Clear();
            var parts = new List<(string Name, string Path)>();
            for (var dir = new DirectoryInfo(folder); dir is not null; dir = dir.Parent) parts.Insert(0, (dir.Parent is null ? dir.FullName.TrimEnd('\\') : dir.Name, dir.FullName));
            for (var i = 0; i < parts.Count; i++)
            {
                if (i > 0) crumbs.Children.Add(Crumbs.Separator(root));
                var (crumbName, crumbPath) = parts[i];
                var crumb = Crumbs.Button(root, crumbName, crumbPath, last: i == parts.Count - 1, maxWidth: 220, go: Go);
                crumbs.Children.Add(crumb);
            }
        }

        void ShowRows()
        {
            rows.Children.Clear();
            List<FileSystemInfo> entries;
            try
            {
                var dir = new DirectoryInfo(folder);
                entries = dir.EnumerateFileSystemInfos()
                    .Where(e => (e.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0)
                    .Where(e => e is DirectoryInfo || (!folders && filter.Matches(e.FullName)))
                    .OrderBy(e => e is DirectoryInfo ? 0 : 1).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
                    .Take(BrowserRowLimit + 1).ToList();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                rows.Children.Add(Ui.Text(root, Loc.T("This folder can't be opened."), "FG.A3"));
                return;
            }
            if (entries.Count == 0) rows.Children.Add(Ui.Text(root, Loc.T(folders ? "No folders here." : "Nothing here."), "FG.A3"));
            foreach (var entry in entries.Take(BrowserRowLimit)) rows.Children.Add(BrowserRow(entry));
            if (entries.Count > BrowserRowLimit) rows.Children.Add(Ui.Text(root, string.Format(Loc.T("Only the first {0} are shown."), BrowserRowLimit), "FG.A3"));
        }

        Button BrowserRow(FileSystemInfo entry)
        {
            var isFolder = entry is DirectoryInfo;
            var chosen = selected.Contains(entry.FullName, StringComparer.OrdinalIgnoreCase);
            var icon = new VIcon { Glyph = isFolder ? "folder" : Glyphs.ForEntry(false, entry.FullName), Size = 20 };
            var label = Ui.Text(root, entry.Name, chosen ? "Text.Strong" : "FG.A1");
            var detail = Ui.Text(root, isFolder ? "" : MainWindow.FormatSize(((FileInfo)entry).Length), "FG.A3", 12);
            var line = new Grid { ColumnSpacing = 10 };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition());
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(label, 1);
            Grid.SetColumn(detail, 2);
            line.Children.Add(icon);
            line.Children.Add(label);
            line.Children.Add(detail);
            if (chosen) line.Children.Add(new VIcon { Glyph = "check.active", Size = 16, Margin = new Thickness(0, 0, 64, 0), HorizontalAlignment = HorizontalAlignment.Right });
            var row = new Button
            {
                Style = Ui.S("NavButton"), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Content = line, Background = chosen ? Ui.B(root, "BG.AccentBright") : null,
            };
            AutomationProperties.SetName(row, entry.Name);
            AutomationProperties.SetItemStatus(row, chosen ? "Selected" : "");
            if (isFolder) _ = ShowBrowserFolderDetailAsync(entry.FullName, detail, row);
            row.Click += (_, _) =>
            {
                if (isFolder) { Go(entry.FullName); return; }
                if (save) { name.Text = entry.Name; return; }
                if (request.Mode == PickMode.OpenMany && chosen) selected.RemoveAll(p => string.Equals(p, entry.FullName, StringComparison.OrdinalIgnoreCase));
                else if (request.Mode == PickMode.OpenMany) selected.Add(entry.FullName);
                else { selected.Clear(); selected.Add(entry.FullName); }
                ShowRows();
                Validate();
            };
            if (!isFolder && !save) row.DoubleTapped += (_, _) =>
            {
                if (!selected.Contains(entry.FullName, StringComparer.OrdinalIgnoreCase)) selected.Add(entry.FullName);
                dialog.Close(true);
            };
            return row;
        }

        // Places: the user's folders, then the drives that are ready.
        IEnumerable<(string Label, string Glyph, string Path)> Places()
        {
            yield return ("Videos", "videos", MediaLibrary.Root(MediaKind.Video));
            yield return ("Music", "music", MediaLibrary.Root(MediaKind.Music));
            yield return ("Downloads", "arrow.down", DownloadsFolder());
            yield return ("Desktop", "tv", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            yield return ("Documents", "file", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
            yield return ("Pictures", "snapshot", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
            foreach (var drive in DriveInfo.GetDrives())
            {
                string label;
                try
                {
                    if (!drive.IsReady) continue;
                    label = drive.VolumeLabel is { Length: > 0 } volume ? $"{volume} ({drive.Name.TrimEnd('\\')})" : drive.Name.TrimEnd('\\');
                }
                catch (IOException) { continue; }
                yield return (label, "disc", drive.RootDirectory.FullName);
            }
        }
        foreach (var (label, glyph, path) in Places())
        {
            if (!Directory.Exists(path)) continue;
            var text = Ui.Text(root, Loc.T(label), "FG.A2");
            var place = new Button
            {
                Style = Ui.S("NavButton"), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
                Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { new VIcon { Glyph = glyph, Size = 20 }, text } },
            };
            AutomationProperties.SetName(place, Loc.T(label));
            place.Click += (_, _) => Go(path);
            places.Children.Add(place);
        }

        // Filter: this pick's own type, or every file (not for folders, which show no files).
        if (!folders && filter != FileFilter.All)
        {
            var own = request.Filter;
            foreach (var choice in new[] { own, FileFilter.All })
            {
                var chip = new Button { Style = Ui.S("IconButton"), Padding = new Thickness(10, 4, 10, 4), CornerRadius = new CornerRadius(6) };
                void Paint()
                {
                    var on = filter == choice;
                    chip.Background = on ? Ui.B(root, "BG.AccentBright") : Ui.B(root, "BG.A3");
                    chip.Content = Ui.Text(root, Loc.T(choice.Label), on ? "Accent.Main" : "FG.A2", 13);
                    AutomationProperties.SetItemStatus(chip, on ? "Selected" : "");
                }
                AutomationProperties.SetName(chip, $"Show: {choice.Label}");
                chip.Click += (_, _) =>
                {
                    filter = choice;
                    foreach (var other in toolbar.Children.OfType<Button>()) (other.Tag as Action)?.Invoke();
                    Refresh();
                };
                chip.Tag = (Action)Paint;
                Paint();
                toolbar.Children.Add(chip);
            }
        }
        var system = new Button { Style = Ui.S("IconButton"), Padding = new Thickness(10, 4, 10, 4), CornerRadius = new CornerRadius(6), Background = Ui.B(root, "BG.A3") };
        system.Content = Ui.Text(root, Loc.T("System dialog"), "FG.A2", 13);
        AutomationProperties.SetName(system, "System dialog");
        ToolTipService.SetToolTip(system, Loc.T("Pick with Windows' own dialog this time: for network places and OneDrive files"));
        system.Click += (_, _) => { systemAsked = true; dialog.Close(false); };
        toolbar.Children.Add(system);

        name.TextChanged += (_, _) => Validate();
        Refresh();
        var ok = await showDialog(dialog);
        if (systemAsked) return await systemDialog(request);
        if (!ok) return [];
        _lastBrowsed[request.Start] = folder;
        return request.Mode switch
        {
            PickMode.Folder => [folder],
            PickMode.Save => SaveTarget() is { } target ? [target] : [],
            _ => selected.ToList(),
        };
    }

    private static string PrimaryLabel(PickRequest request) => request.Primary ?? request.Mode switch
    {
        PickMode.Folder => "Choose this folder",
        PickMode.Save => "Save",
        _ => "Open",
    };

    /// <summary>Downloads where Windows keeps it (it can be moved off the profile folder), which .NET doesn't name.</summary>
    private static string DownloadsFolder()
    {
        var downloads = new Guid("374DE290-123F-4565-9164-39C4925E467B"); // FOLDERID_Downloads
        if (SHGetKnownFolderPath(downloads, 0, 0, out var path) == 0 && path.Length > 0) return path;
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }

    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int SHGetKnownFolderPath([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPStruct)] Guid id,
                                                   uint flags, nint token, out string path);

    /// <summary>A folder row's "2 videos · 1 folder" (note 21), worked out off the UI thread.</summary>
    private async Task ShowBrowserFolderDetailAsync(string path, TextBlock detail, Button row)
    {
        DateTime written;
        try { written = Directory.GetLastWriteTimeUtc(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; }
        if (!summaries.TryGetValue(path, out var known) || known.Written != written)
        {
            known = (written, await Task.Run(() => MediaLibrary.Summarize(path)));
            summaries[path] = known;
        }
        if (known.Summary is not { } summary) return;
        detail.Text = MainWindow.FolderDetail(summary);
        if (summary.Empty && row.Content is UIElement content) content.Opacity = 0.5;
    }
}
