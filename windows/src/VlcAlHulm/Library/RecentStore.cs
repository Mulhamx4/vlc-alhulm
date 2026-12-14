using System.Text.Json;

namespace VlcAlHulm.Library;

/// <summary>
/// Remembers what was played, newest first, in %LocalAppData%\VlcAlHulm\recent.json
/// (a JSON array of paths / URLs). Feeds the Recent section and the "watched" dimming.
/// </summary>
public sealed class RecentStore
{
    private const int Limit = 100;
    private readonly string _file = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VlcAlHulm", "recent.json");
    private readonly List<string> _items;

    public RecentStore()
    {
        try
        {
            _items = File.Exists(_file) ? JsonSerializer.Deserialize<List<string>>(File.ReadAllText(_file)) ?? [] : [];
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            Log.Warn("store", "The Recent list could not be read; starting empty.", e);
            _items = [];
        }
    }

    public IReadOnlyList<string> Items => _items;

    public bool Contains(string path) => _items.Contains(path, StringComparer.OrdinalIgnoreCase);

    public void Add(string path)
    {
        _items.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        _items.Insert(0, path);
        if (_items.Count > Limit) _items.RemoveRange(Limit, _items.Count - Limit);
        Save();
    }

    /// <summary>"Mark as unwatched": forget one item.</summary>
    public void Remove(string path)
    {
        if (_items.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase)) > 0) Save();
    }

    /// <summary>Settings › Privacy › "Clear history now".</summary>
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
            Log.Warn("store", "The Recent list could not be saved.", e);
            // Not being able to save history must never stop playback.
        }
    }
}
