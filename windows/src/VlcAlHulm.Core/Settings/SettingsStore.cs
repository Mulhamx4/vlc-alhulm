using System.Text.Json;

namespace VlcAlHulm.Settings;

// The settings model, read from Assets/settings.json (written by tools/gen_settings.py
// from the Figma "Settings - *" frames). The window renders it; nothing here is hand-listed.

public sealed class SettingsModel
{
    public List<SettingsGroup> Groups { get; set; } = [];
}

public sealed class SettingsGroup
{
    public string Title { get; set; } = "";
    public List<SettingsCategory> Categories { get; set; } = [];
}

public sealed class SettingsCategory
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    public string Icon { get; set; } = "";
    public string Title { get; set; } = "";
    public List<SettingsSection> Sections { get; set; } = [];
}

public sealed class SettingsSection
{
    public string Title { get; set; } = "";
    public bool Advanced { get; set; }
    public List<SettingRow> Rows { get; set; } = [];
}

/// <summary>
/// One setting. Type is toggle, dropdown, segmented, swatches, slider (0..1),
/// browse, button, color, text, startvolume or equalizer.
/// </summary>
public sealed class SettingRow
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    public bool Info { get; set; }
    public string Type { get; set; } = "";
    public JsonElement Value { get; set; }
    public List<string>? Options { get; set; }
    public List<string>? Ticks { get; set; }
    public string? Caption { get; set; }
    public string? Field { get; set; }

    /// <summary>
    /// The app applies this setting (stamped by tools/audit_settings.py, checked in CI). A row that is
    /// not wired yet is shown shaded as incomplete, with its control disabled.
    /// </summary>
    public bool Wired { get; set; }
}

/// <summary>
/// The user's values, keyed by row id, saved as JSON in %LocalAppData%\VlcAlHulm\settings.json.
/// Anything the user never changed reads as the design's default.
/// </summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions ModelOptions = new() { PropertyNameCaseInsensitive = true };
    private static readonly JsonSerializerOptions SaveOptions = new() { WriteIndented = true };

    private readonly Dictionary<string, JsonElement> _values;
    private readonly Dictionary<string, SettingRow> _rows = new(StringComparer.Ordinal);

    /// <summary>The app's data folder, which also holds storyboards, extensions and logs.</summary>
    public static string Folder => AppData.Folder;

    private readonly string _folder;
    private string FilePath => Path.Combine(_folder, "settings.json");

    public SettingsModel Model { get; }

    /// <summary>Raised with the id of the setting that changed, or "*" after a reset.</summary>
    public event EventHandler<string>? Changed;

    /// <param name="folder">Where settings.json is kept; the app's data folder unless a test gives its own.</param>
    /// <param name="modelPath">The settings model; Assets\settings.json next to the app unless given.</param>
    public SettingsStore(string? folder = null, string? modelPath = null)
    {
        _folder = folder ?? AppData.Folder;
        modelPath ??= Path.Combine(AppContext.BaseDirectory, "Assets", "settings.json");
        Model = File.Exists(modelPath)
            ? JsonSerializer.Deserialize<SettingsModel>(File.ReadAllText(modelPath), ModelOptions) ?? new()
            : new();
        foreach (var row in Model.Groups.SelectMany(g => g.Categories).SelectMany(c => c.Sections).SelectMany(s => s.Rows))
        {
            _rows[row.Id] = row;
        }

        _values = [];
        try
        {
            if (File.Exists(FilePath))
            {
                _values = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(File.ReadAllText(FilePath)) ?? [];
            }
        }
        catch (JsonException e)
        {
            // A damaged file just means defaults; it is rewritten on the next change.
            Log.Warn("settings", "settings.json is damaged: the defaults are used until the next change.", e);
        }
    }

    public SettingRow? Row(string id) => _rows.GetValueOrDefault(id);

    public JsonElement? Raw(string id) =>
        _values.TryGetValue(id, out var v) ? v
        : _rows.TryGetValue(id, out var row) && row.Value.ValueKind != JsonValueKind.Undefined ? row.Value
        : null;

    public bool Bool(string id) => Raw(id) is { ValueKind: JsonValueKind.True };

    public string String(string id) => Raw(id) is { ValueKind: JsonValueKind.String } v ? v.GetString() ?? "" : "";

    public double Number(string id, double fallback = 0) =>
        Raw(id) is { ValueKind: JsonValueKind.Number } v ? v.GetDouble() : fallback;

    public double[]? Numbers(string id) =>
        Raw(id) is { ValueKind: JsonValueKind.Array } v ? v.EnumerateArray().Select(e => e.GetDouble()).ToArray() : null;

    public void Set(string id, object value)
    {
        _values[id] = JsonSerializer.SerializeToElement(value);
        Save();
        Changed?.Invoke(this, id);
    }

    public void Reset()
    {
        _values.Clear();
        Save();
        Changed?.Invoke(this, "*");
    }

    private void Save()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(_values, SaveOptions));
    }
}
