using System.Text;
using System.Text.Json;

namespace VlcAlHulm.Library;

/// <summary>A saved playlist: its title, an optional picture, and its files (paths or URLs) in order.</summary>
public sealed class Playlist
{
    public string Name { get; set; } = "";
    public string? Thumbnail { get; set; }
    public List<string> Items { get; set; } = [];
    public DateTime Created { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// The user's playlists, in %LocalAppData%\VlcAlHulm\playlists.json
/// (a JSON array of { Name, Thumbnail, Items, Created }).
/// </summary>
public sealed class PlaylistStore
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };
    private readonly string _file;
    private readonly List<Playlist> _items;

    /// <param name="folder">Where playlists.json is; the app's data folder unless a test gives its own.</param>
    public PlaylistStore(string? folder = null)
    {
        _file = Path.Combine(folder ?? AppData.Folder, "playlists.json");
        try
        {
            _items = File.Exists(_file) ? JsonSerializer.Deserialize<List<Playlist>>(File.ReadAllText(_file)) ?? [] : [];
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            Log.Warn("store", "The playlists could not be read; starting empty.", e);
            _items = [];
        }
    }

    public IReadOnlyList<Playlist> Items => _items;

    public Playlist? Find(string name) =>
        _items.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.CurrentCultureIgnoreCase));

    /// <summary>"Cool Songs", or "Cool Songs (2)" when that title is taken.</summary>
    public string UniqueName(string name)
    {
        name = name.Trim();
        if (name.Length == 0) name = "New Playlist";
        var candidate = name;
        for (var i = 2; Find(candidate) is not null; i++) candidate = $"{name} ({i})";
        return candidate;
    }

    public Playlist Create(string name, string? thumbnail, IEnumerable<string> files)
    {
        var playlist = new Playlist { Name = UniqueName(name), Thumbnail = thumbnail, Items = files.Distinct(StringComparer.OrdinalIgnoreCase).ToList() };
        _items.Add(playlist);
        Save();
        return playlist;
    }

    public void AddFiles(Playlist playlist, IEnumerable<string> files)
    {
        foreach (var file in files)
        {
            if (!playlist.Items.Contains(file, StringComparer.OrdinalIgnoreCase)) playlist.Items.Add(file);
        }
        Save();
    }

    public void RemoveFile(Playlist playlist, string file)
    {
        playlist.Items.RemoveAll(p => string.Equals(p, file, StringComparison.OrdinalIgnoreCase));
        Save();
    }

    public void Rename(Playlist playlist, string name)
    {
        if (string.Equals(playlist.Name, name.Trim(), StringComparison.CurrentCulture)) return;
        playlist.Name = UniqueName(name);
        Save();
    }

    public void Delete(Playlist playlist)
    {
        _items.Remove(playlist);
        Save();
    }

    /// <summary>Writes an extended M3U that VLC (and most players) open.</summary>
    public static void Export(Playlist playlist, string path)
    {
        var text = new StringBuilder("#EXTM3U\n").Append("#PLAYLIST:").Append(playlist.Name).Append('\n');
        foreach (var item in playlist.Items)
        {
            text.Append("#EXTINF:-1,").Append(Path.GetFileNameWithoutExtension(item)).Append('\n').Append(item).Append('\n');
        }
        File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            File.WriteAllText(_file, JsonSerializer.Serialize(_items, Indented));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn("store", "The playlists could not be saved.", e);
            // Not fatal: the playlists stay in memory for this session.
        }
    }
}
