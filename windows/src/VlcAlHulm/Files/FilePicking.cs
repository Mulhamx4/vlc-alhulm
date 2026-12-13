using Windows.Storage.Pickers;

namespace VlcAlHulm.Files;

/// <summary>What a pick is for: one file, several, a folder, or a name to save under.</summary>
internal enum PickMode { Open, OpenMany, Folder, Save }

/// <summary>Where a pick starts when the request names no folder.</summary>
internal enum PickStart { Videos, Music, Pictures, Computer }

/// <summary>
/// The files a pick shows: by extension, or by a test (the media the player knows). Empty
/// extensions and no test is every file.
/// </summary>
internal sealed record FileFilter(string Label, string[] Extensions, Func<string, bool>? Test = null)
{
    public static readonly FileFilter All = new("All files", []);
    public static readonly FileFilter Media = new("Media", [], Library.Library.IsPlayable);
    public static readonly FileFilter Subtitles = new("Subtitles", [".srt", ".ass", ".ssa", ".vtt", ".sub", ".idx", ".smi", ".txt"]);
    public static readonly FileFilter Pictures = new("Pictures", [".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp"]);
    public static readonly FileFilter Playlists = new("M3U playlist", [".m3u8", ".m3u"]);
    public static readonly FileFilter LuaExtensions = new("Extensions", [".lua", ".luac", ".vlt"]);

    public bool Matches(string path) =>
        Test?.Invoke(path) ?? (Extensions.Length == 0 || Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase));
}

/// <param name="Title">The browser's title ("Open File", "Export Playlist" …).</param>
/// <param name="StartIn">A folder to open in; when missing or gone, <paramref name="Start"/> decides.</param>
/// <param name="SuggestedName">The name a save starts with, its extension included.</param>
/// <param name="Primary">The action's text when "Open" doesn't say it ("Add" for files added to something).</param>
internal sealed record PickRequest(string Title, PickMode Mode, FileFilter Filter, PickStart Start,
                                   string? StartIn = null, string SuggestedName = "", string? Primary = null);

/// <summary>
/// Plan 1 note 17: every file and folder the app asks for comes through here, so all of them follow
/// "Choose files with" (Interface): the app's own browser (MainWindow.FileBrowser.cs) by default, or
/// Windows' own dialogs. The browser has a "System dialog" button that calls <see cref="SystemAsync"/>
/// for one pick (network places, OneDrive files not on this PC). Nothing outside this file creates
/// a Windows picker.
/// </summary>
internal sealed class FilePicking(Func<nint> window, Func<bool> useSystem, Func<PickRequest, Task<IReadOnlyList<string>>> browse)
{
    /// <summary>The paths chosen, in the order they were picked; empty when cancelled.</summary>
    public Task<IReadOnlyList<string>> PickAsync(PickRequest request) => useSystem() ? SystemAsync(request) : browse(request);

    public async Task<string?> OpenFileAsync(string title, FileFilter filter, PickStart start, string? startIn = null) =>
        (await PickAsync(new PickRequest(title, PickMode.Open, filter, start, startIn))).FirstOrDefault();

    public Task<IReadOnlyList<string>> OpenFilesAsync(string title, FileFilter filter, PickStart start, string? startIn = null, string? primary = null) =>
        PickAsync(new PickRequest(title, PickMode.OpenMany, filter, start, startIn, Primary: primary));

    public async Task<string?> FolderAsync(string title, PickStart start, string? startIn = null) =>
        (await PickAsync(new PickRequest(title, PickMode.Folder, FileFilter.All, start, startIn))).FirstOrDefault();

    public async Task<string?> SaveAsync(string title, FileFilter filter, string suggestedName, PickStart start) =>
        (await PickAsync(new PickRequest(title, PickMode.Save, filter, start, SuggestedName: suggestedName))).FirstOrDefault();

    /// <summary>The folder a pick opens in: the one asked for if it is there, else its place.</summary>
    public static string StartFolder(PickRequest request)
    {
        if (request.StartIn is { Length: > 0 } wanted && Directory.Exists(wanted)) return wanted;
        return request.Start switch
        {
            PickStart.Music => Library.Library.Root(Library.MediaKind.Music),
            PickStart.Pictures => Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            PickStart.Computer => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            _ => Library.Library.Root(Library.MediaKind.Video),
        };
    }

    /// <summary>Windows' own dialogs: FileOpenPicker, FolderPicker and FileSavePicker.</summary>
    public async Task<IReadOnlyList<string>> SystemAsync(PickRequest request)
    {
        var location = request.Start switch
        {
            PickStart.Music => PickerLocationId.MusicLibrary,
            PickStart.Pictures => PickerLocationId.PicturesLibrary,
            PickStart.Computer => PickerLocationId.ComputerFolder,
            _ => PickerLocationId.VideosLibrary,
        };
        var hwnd = window();
        switch (request.Mode)
        {
            case PickMode.Folder:
            {
                var picker = new FolderPicker { SuggestedStartLocation = location };
                picker.FileTypeFilter.Add("*");
                WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
                return await picker.PickSingleFolderAsync() is { } folder ? [folder.Path] : [];
            }
            case PickMode.Save:
            {
                var picker = new FileSavePicker
                {
                    SuggestedStartLocation = location,
                    SuggestedFileName = Path.GetFileNameWithoutExtension(request.SuggestedName),
                };
                var types = request.Filter.Extensions.Length > 0 ? request.Filter.Extensions : [Path.GetExtension(request.SuggestedName)];
                picker.FileTypeChoices.Add(request.Filter.Label, types.Where(t => t.Length > 0).ToList());
                WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
                return await picker.PickSaveFileAsync() is { } file ? [file.Path] : [];
            }
            default:
            {
                var picker = new FileOpenPicker { SuggestedStartLocation = location };
                // A filter by test (media) can't be told to Windows: every file is offered, as before.
                if (request.Filter.Test is null && request.Filter.Extensions.Length > 0)
                {
                    foreach (var type in request.Filter.Extensions) picker.FileTypeFilter.Add(type);
                }
                else
                {
                    picker.FileTypeFilter.Add("*");
                }
                WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
                if (request.Mode == PickMode.OpenMany) return (await picker.PickMultipleFilesAsync()).Select(f => f.Path).ToList();
                return await picker.PickSingleFileAsync() is { } file ? [file.Path] : [];
            }
        }
    }
}
