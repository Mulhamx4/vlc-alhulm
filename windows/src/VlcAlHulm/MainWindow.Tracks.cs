using System.Text.RegularExpressions;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using VlcAlHulm.Controls;
using VlcAlHulm.Library;
using VlcAlHulm.Settings;
using Windows.Storage.Pickers;

namespace VlcAlHulm;

/// <summary>
/// "Add Subtitles" (Figma 1911:7545 …) and its audio twin: external subtitle / audio files picked
/// for one video or paired with every video of a folder. The choice is stored and loaded each
/// time the video plays.
/// </summary>
public sealed partial class MainWindow
{
    private readonly ExternalTrackStore _subtitleStore = new("subtitles.json");
    private readonly ExternalTrackStore _audioStore = new("audio-tracks.json");

    private static readonly string[] SubtitleTypes = [".srt", ".ass", ".ssa", ".vtt", ".sub", ".idx", ".smi", ".txt"];
    private static readonly string[] AudioTypes = [".mp3", ".aac", ".ac3", ".eac3", ".dts", ".flac", ".m4a", ".mka", ".ogg", ".opus", ".wav"];

    /// <summary>Adds the stored external tracks of <paramref name="video"/> to the playing media.</summary>
    private void LoadExternalTracks(string video)
    {
        foreach (var file in _subtitleStore.For(video))
        {
            if (_engine.AddSubtitleFile(file) && !_externalSubtitles.Contains(file, StringComparer.OrdinalIgnoreCase)) _externalSubtitles.Add(file);
        }
        foreach (var file in _audioStore.For(video)) _engine.AddAudioFile(file);
    }

    /// <summary>
    /// Opens the dialog. <paramref name="file"/> set: starts in "To This File" for it; otherwise
    /// "To This Folder" for <paramref name="folder"/>.
    /// </summary>
    private async Task EditTracksAsync(bool audio, string folder, string? file = null)
    {
        var store = audio ? _audioStore : _subtitleStore;
        var types = audio ? AudioTypes : SubtitleTypes;
        var noun = audio ? "audio" : "subtitle";
        var videos = Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder).Where(Library.Library.IsVideo).OrderBy(p => Path.GetFileName(p), StringComparer.CurrentCultureIgnoreCase).ToList()
            : [];
        var toFile = file is not null;
        var source = folder;
        var tracks = new List<string>();
        // Folder mode: the track paired with each video (null = none). File mode: the tracks ticked.
        var pairs = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var ticked = new HashSet<string>(file is null ? [] : store.For(file), StringComparer.OrdinalIgnoreCase);

        void Scan()
        {
            tracks = TrackFiles(source, types);
            foreach (var video in videos)
            {
                var saved = store.For(video).FirstOrDefault();
                pairs[video] = saved ?? MatchTrack(video, tracks);
            }
        }

        // Title bar row: target, origin, source folder.
        var target = PickerButton("", 200, out var targetText);
        AutomationProperties.SetName(target, "Target");
        var origin = PickerButton("From Computer", 200, out _);
        AutomationProperties.SetName(origin, "Origin");
        var path = PickerButton("", 0, out var pathText, "folder");
        AutomationProperties.SetName(path, "Source Folder");
        pathText.TextTrimming = TextTrimming.CharacterEllipsis;
        var toolbar = new Grid { ColumnSpacing = 10 };
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        toolbar.ColumnDefinitions.Add(new ColumnDefinition());
        toolbar.Children.Add(target);
        if (!audio)
        {
            Grid.SetColumn(origin, 1);
            toolbar.Children.Add(origin);
        }
        Grid.SetColumn(path, 2);
        toolbar.Children.Add(path);

        var list = new StackPanel();
        var dialog = new DialogFrame(Root, audio ? "Add Audio Tracks" : "Add Subtitles", list, "Save", 1048, toolbar, scroll: true)
        {
            Background = Ui.B(Root, "BG.B1"),
        };

        void Fill()
        {
            targetText.Text = toFile ? "To This File" : "To This Folder";
            pathText.Text = source;
            ToolTipService.SetToolTip(path, source);
            list.Children.Clear();
            if (toFile) FillFile(); else FillFolder();
            dialog.PrimaryEnabled = toFile || videos.Count > 0;
        }

        void FillFolder()
        {
            if (videos.Count == 0)
            {
                list.Children.Add(Ui.Text(Root, "There are no videos in this folder.", "FG.A3"));
                return;
            }
            if (tracks.Count == 0) list.Children.Add(NoTracks());
            var rows = new StackPanel { Spacing = 4 };
            foreach (var video in videos)
            {
                var row = new Grid { ColumnSpacing = 20, MinHeight = 36 };
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.Children.Add(TrackLabel(Path.GetFileName(video), "video", "FG.A1"));
                var pair = pairs[video];
                var choose = PickerButton(pair is null ? "None" : Path.GetRelativePath(source, pair), 0, out _, audio ? "audio" : "subtitles");
                choose.Height = 36;
                choose.Background = pair is null ? null : Ui.B(Root, "BG.B2");
                AutomationProperties.SetName(choose, $"{Path.GetFileName(video)} {noun}");
                choose.Click += (_, _) => MenuSheet.ShowAt(Root, choose,
                    new[] { (string?)null }.Concat(tracks)
                        .Select(t => new MenuEntry(t is null ? "None" : Path.GetRelativePath(source, t), Checked: string.Equals(t, pairs[video], StringComparison.OrdinalIgnoreCase),
                            Invoke: () => { pairs[video] = t; Fill(); }))
                        .ToList(), Math.Max(265, choose.ActualWidth));
                Grid.SetColumn(choose, 1);
                row.Children.Add(choose);
                rows.Children.Add(row);
            }
            list.Children.Add(rows);
        }

        void FillFile()
        {
            list.Children.Add(TrackLabel(Path.GetFileName(file!), "video", "FG.A1"));
            if (tracks.Count == 0)
            {
                list.Children.Add(NoTracks());
                return;
            }
            var rows = new StackPanel { Spacing = 4, Margin = new Thickness(0, 16, 0, 0) };
            foreach (var track in tracks)
            {
                var on = ticked.Contains(track);
                var content = new Grid();
                content.Children.Add(TrackLabel(Path.GetRelativePath(source, track), audio ? "audio" : "subtitles", on ? "Text.Heading" : "FG.A1"));
                if (on) content.Children.Add(new VIcon { Glyph = "tick", Size = 20, HorizontalAlignment = HorizontalAlignment.Right, Foreground = Ui.B(Root, "Accent.Main") });
                var row = new Button
                {
                    Style = Ui.S("PlainButton"), Height = 36, CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(12, 0, 12, 0), Background = on ? Ui.B(Root, "BG.B2") : null,
                    HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    Content = content,
                };
                AutomationProperties.SetName(row, Path.GetRelativePath(source, track));
                row.Click += (_, _) => { if (!ticked.Remove(track)) ticked.Add(track); Fill(); };
                rows.Children.Add(row);
            }
            list.Children.Add(rows);
        }

        TextBlock NoTracks()
        {
            var none = Ui.Text(Root, $"There are no {noun} files in this folder. Pick the folder that has them.", "FG.A3");
            none.Margin = new Thickness(0, 16, 0, 16);
            return none;
        }

        target.Click += (_, _) => MenuSheet.ShowAt(Root, target,
        [
            new("To This Folder", Checked: !toFile, Enabled: videos.Count > 0, Invoke: () => { toFile = false; Fill(); }),
            new("To This File", Checked: toFile, Enabled: file is not null, Tooltip: file is null ? "Open this from a file's menu" : null,
                Invoke: () => { toFile = true; Fill(); }),
        ], 200);
        origin.Click += (_, _) => MenuSheet.ShowAt(Root, origin,
        [
            new("From Computer", Checked: true),
            new("From OpenSubtitles", Enabled: false, Tooltip: "Needs an OpenSubtitles account and API key; not set up"),
        ], 200);
        path.Click += async (_, _) =>
        {
            var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.VideosLibrary };
            picker.FileTypeFilter.Add("*");
            WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
            if (await picker.PickSingleFolderAsync() is not { } chosen) return;
            source = chosen.Path;
            Scan();
            Fill();
        };

        Scan();
        Fill();
        dialog.MaxWidth = Math.Max(400, Root.ActualWidth - 48);
        dialog.Height = Math.Min(800, Math.Max(360, Root.ActualHeight - 96));
        if (!await ShowDialogAsync(dialog)) return;

        List<(string Video, IReadOnlyList<string> Tracks)> choices = toFile
            ? [(file!, tracks.Where(ticked.Contains).ToList())]
            : videos.Select(v => (v, FolderChoice(store.For(v), pairs[v]))).ToList();
        store.Set(choices);
        if (_engine.CurrentSource is { } playing && choices.Any(c => string.Equals(c.Video, playing, StringComparison.OrdinalIgnoreCase)))
        {
            LoadExternalTracks(playing);
            _panel?.Refresh();
        }
    }

    /// <summary>
    /// V / B: the next subtitle track (round through "None") or the next audio track. The setting is
    /// libvlc's; the open Tracks panel is redrawn to show it.
    /// </summary>
    private string? _trackShown; // the track a key just chose, for its feedback

    private void CycleTrack(bool subtitles)
    {
        var tracks = (subtitles ? _engine.SubtitleTracks : _engine.AudioTracks)
            .Where(t => subtitles || t.Id >= 0).ToList();
        _trackShown = null;
        if (tracks.Count < 2) return;
        var current = subtitles ? _engine.SubtitleTrack : _engine.AudioTrack;
        var next = tracks[(tracks.FindIndex(t => t.Id == current) + 1) % tracks.Count];
        _trackShown = next.Id < 0 ? Loc.T("Off") : next.Name;
        if (subtitles) _engine.SetSubtitleTrack(next.Id);
        else _engine.SetAudioTrack(next.Id);
        if (_panelKind == PanelKind.Tracks) _panel?.Refresh();
    }

    /// <summary>
    /// Folder mode pairs one track per video; a video that keeps its first stored track also
    /// keeps the others picked for it in "To This File".
    /// </summary>
    private static IReadOnlyList<string> FolderChoice(IReadOnlyList<string> saved, string? pair) =>
        pair is null ? [] : saved.FirstOrDefault() is { } first && string.Equals(first, pair, StringComparison.OrdinalIgnoreCase) ? saved : [pair];

    /// <summary>Files of <paramref name="types"/> in the folder and its direct subfolders ("Subs", "Audio" …).</summary>
    private static List<string> TrackFiles(string folder, string[] types)
    {
        if (!Directory.Exists(folder)) return [];
        try
        {
            return Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 1, IgnoreInaccessible = true })
                .Where(p => types.Contains(Path.GetExtension(p), StringComparer.OrdinalIgnoreCase))
                .OrderBy(p => Path.GetRelativePath(folder, p), StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>
    /// The track that belongs to a video: one named like it ("Movie.en.srt" for "Movie.mkv"),
    /// else one with the same episode tag ("S01E02").
    /// </summary>
    private static string? MatchTrack(string video, List<string> tracks)
    {
        var stem = Path.GetFileNameWithoutExtension(video);
        var named = tracks.FirstOrDefault(t => Path.GetFileNameWithoutExtension(t).StartsWith(stem, StringComparison.OrdinalIgnoreCase));
        if (named is not null || Episode(stem) is not { } episode) return named;
        return tracks.FirstOrDefault(t => Episode(Path.GetFileNameWithoutExtension(t)) == episode);
    }

    private static (int Season, int Number)? Episode(string name) =>
        Regex.Match(name, @"[Ss](\d{1,2})[ ._-]?[Ee](\d{1,3})") is { Success: true } m
            ? (int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value))
            : null;

    /// <summary>An icon (FG/A3) and a file name, as in the design's list rows.</summary>
    private StackPanel TrackLabel(string name, string glyph, string fg)
    {
        var text = Ui.Text(Root, name, fg);
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        text.VerticalAlignment = VerticalAlignment.Center;
        var label = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        label.Children.Add(new VIcon { Glyph = glyph, Size = 20, Foreground = Ui.B(Root, "FG.A3") });
        label.Children.Add(text);
        return label;
    }

    /// <summary>
    /// The design's dropdown: #151515, radius 6, 34 high, text and a chevron on the right
    /// (<paramref name="width"/> 0 = stretch; <paramref name="glyph"/> adds an icon on the left).
    /// </summary>
    private Button PickerButton(string text, double width, out TextBlock label, string? glyph = null)
    {
        label = Ui.Text(Root, text, "FG.A1");
        label.VerticalAlignment = VerticalAlignment.Center;
        var content = new Grid { ColumnSpacing = 8 };
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition());
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (glyph is not null) content.Children.Add(new VIcon { Glyph = glyph, Size = 20, Foreground = Ui.B(Root, "FG.A3") });
        Grid.SetColumn(label, 1);
        content.Children.Add(label);
        var chevron = new VIcon { Glyph = "chevron.down", Size = 20, Foreground = Ui.B(Root, "FG.A3") };
        Grid.SetColumn(chevron, 2);
        content.Children.Add(chevron);
        var button = new Button
        {
            Style = Ui.S("PlainButton"), Height = 34, CornerRadius = new CornerRadius(6),
            Background = Ui.B(Root, "BG.A5"), Padding = new Thickness(12, 0, 8, 0),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = content,
        };
        if (width > 0) button.Width = width;
        return button;
    }
}
