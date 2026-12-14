using System.Text.Json;

namespace VlcAlHulm.Library;

/// <summary>
/// How far each file was watched (0..1), for the progress bar under a library thumbnail
/// (Figma "media" 2404:9167). Kept in %LocalAppData%\VlcAlHulm\progress.json as { path: fraction },
/// the file stopped last at the end. Past 90% a file counts as watched (plan 1 Y6) and is kept as 1:
/// its bar stays full, it leaves "Continue watching" and it starts again from the beginning.
/// Barely started files are not kept.
/// </summary>
public sealed class ProgressStore
{
    private const int Limit = 500;
    private readonly string _file;
    private readonly OrderedDictionary<string, double> _items; // kept in the order files were stopped

    /// <param name="folder">Where progress.json is; the app's data folder unless a test gives its own.</param>
    public ProgressStore(string? folder = null)
    {
        _file = Path.Combine(folder ?? AppData.Folder, "progress.json");
        try
        {
            var saved = File.Exists(_file) ? JsonSerializer.Deserialize<Dictionary<string, double>>(File.ReadAllText(_file)) : null;
            _items = new OrderedDictionary<string, double>(saved ?? [], StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            Log.Warn("store", "The resume positions could not be read; starting empty.", e);
            _items = new OrderedDictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public const double WatchedAt = 0.9;

    /// <summary>0 when the file was never stopped part-way, 1 when it was watched.</summary>
    public double Get(string path) => _items.TryGetValue(path, out var value) ? value : 0;

    /// <summary>Where to carry on from: nothing for a file never started or already watched.</summary>
    public double ResumeAt(string path) => Get(path) is var f && f < WatchedAt ? f : 0;

    /// <summary>Files stopped part-way, the one stopped last first ("Continue watching").</summary>
    public IEnumerable<string> InProgress() => _items.Where(i => i.Value < WatchedAt).Select(i => i.Key).Reverse();

    public void Set(string path, double fraction)
    {
        var watched = Get(path) >= WatchedAt;
        if (fraction <= 0.01 && watched) return; // opened again and left at once: still watched
        if (fraction > 0.01)
        {
            _items.Remove(path); // moved to the end: the one stopped last
            _items[path] = fraction >= WatchedAt ? 1 : Math.Round(fraction, 4);
            if (_items.Count > Limit) _items.RemoveAt(0);
        }
        else if (!_items.Remove(path))
        {
            return;
        }
        Save();
    }

    public void Clear()
    {
        _items.Clear();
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
            Log.Warn("store", "A resume position could not be saved.", e);
            // Losing a progress mark must never stop playback.
        }
    }
}
