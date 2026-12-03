using System.Text.Json;

namespace VlcAlHulm.Library;

/// <summary>
/// How far each file was watched (0..1), for the progress bar under a library thumbnail
/// (Figma "media" 2404:9167). Kept in %LocalAppData%\VlcAlHulm\progress.json as { path: fraction }.
/// Files watched to the end, or barely started, are not kept.
/// </summary>
public sealed class ProgressStore
{
    private const int Limit = 500;
    private readonly string _file = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VlcAlHulm", "progress.json");
    private readonly Dictionary<string, double> _items;

    public ProgressStore()
    {
        try
        {
            var saved = File.Exists(_file) ? JsonSerializer.Deserialize<Dictionary<string, double>>(File.ReadAllText(_file)) : null;
            _items = new Dictionary<string, double>(saved ?? [], StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            _items = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <summary>0 when the file was never stopped part-way.</summary>
    public double Get(string path) => _items.TryGetValue(path, out var value) ? value : 0;

    public void Set(string path, double fraction)
    {
        if (fraction is > 0.01 and < 0.97)
        {
            _items[path] = Math.Round(fraction, 4);
            if (_items.Count > Limit) _items.Remove(_items.Keys.First());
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
            // Losing a progress mark must never stop playback.
        }
    }
}
