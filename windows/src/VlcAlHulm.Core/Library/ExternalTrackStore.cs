using System.Text.Json;

namespace VlcAlHulm.Library;

/// <summary>
/// External subtitle or audio files chosen for a video in the "Add Subtitles" / "Edit Audio Tracks"
/// dialog; they load every time the video plays. Kept in %LocalAppData%\VlcAlHulm\ as
/// subtitles.json / audio-tracks.json, each { videoPath: [trackPath] }.
/// </summary>
public sealed class ExternalTrackStore
{
    private readonly string _file;
    private readonly Dictionary<string, List<string>> _items;

    /// <param name="folder">The app's data folder unless a test gives its own.</param>
    public ExternalTrackStore(string fileName, string? folder = null)
    {
        _file = Path.Combine(folder ?? AppData.Folder, fileName);
        try
        {
            var saved = File.Exists(_file) ? JsonSerializer.Deserialize<Dictionary<string, List<string>>>(File.ReadAllText(_file)) : null;
            _items = new Dictionary<string, List<string>>(saved ?? [], StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            Log.Warn("store", "The added subtitle and audio files could not be read; starting empty.", e);
            _items = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <summary>The chosen files that still exist.</summary>
    public IReadOnlyList<string> For(string video) =>
        _items.TryGetValue(video, out var files) ? files.Where(File.Exists).ToList() : [];

    /// <summary>Replaces the choice for each video; an empty list forgets the video.</summary>
    public void Set(IEnumerable<(string Video, IReadOnlyList<string> Subtitles)> choices)
    {
        foreach (var (video, subtitles) in choices)
        {
            if (subtitles.Count == 0) _items.Remove(video);
            else _items[video] = subtitles.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        Save();
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            File.WriteAllText(_file, JsonSerializer.Serialize(_items));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn("store", "The added subtitle and audio files could not be saved.", e);
            // The choice stays for this session; playback is never blocked by it.
        }
    }
}
