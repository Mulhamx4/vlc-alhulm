using System.Globalization;
using System.Text.RegularExpressions;

namespace VlcAlHulm;

/// <summary>
/// The app's log (plan 5, C6): %LocalAppData%\VlcAlHulm\logs\app.log, or the file Settings › Global ›
/// Log file names; rolled over at 1 MB into app.1.log and app.2.log. Settings › Log details picks the
/// lowest level written. libvlc's own messages come in through <see cref="FromLibVlc"/>.
/// Full paths never reach the file: a path is written as its file name, so a log can be shared.
/// </summary>
public static partial class Log
{
    public enum Level { Debug, Info, Warn, Error }

    private const long MaxBytes = 1024 * 1024;
    private const int Kept = 2; // app.1.log, app.2.log besides app.log

    // Before _path: static fields start in the order they are written.
    public static string DefaultFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VlcAlHulm", "logs");

    public static string DefaultFile => Path.Combine(DefaultFolder, "app.log");

    private static readonly object Gate = new();
    private static StreamWriter? _writer;
    private static string _path = DefaultFile;
    private static bool _on = true;
    private static Level _lowest = Level.Warn; // until the settings are read: a damaged settings.json is still written down
    private static readonly Dictionary<string, DateTime> Said = []; // libvlc lines lately written

    /// <summary>The file being written.</summary>
    public static string FilePath => _path;

    /// <summary>From the Diagnostics settings: on or off, the file (empty: the default one), and "Log details".</summary>
    public static void Configure(bool on, string? file, string details)
    {
        lock (Gate)
        {
            var path = string.IsNullOrWhiteSpace(file) ? DefaultFile : file.Trim();
            if (path != _path || !on) Close();
            _path = path;
            _on = on;
            _lowest = details switch
            {
                "Everything (debug)" => Level.Debug,
                "Errors and warnings" => Level.Warn,
                _ => Level.Error,
            };
        }
    }

    /// <summary>Whether a message of this level is written: check before building a costly one.</summary>
    public static bool Wants(Level level) => _on && level >= _lowest;

    public static void Error(string area, string message, Exception? error = null) => Write(Level.Error, area, message, error);
    public static void Warn(string area, string message, Exception? error = null) => Write(Level.Warn, area, message, error);
    public static void Info(string area, string message) => Write(Level.Info, area, message, null);
    public static void Debug(string area, string message) => Write(Level.Debug, area, message, null);

    /// <summary>libvlc's levels: 0 debug, 2 notice, 3 warning, 4 error.</summary>
    public static void FromLibVlc(int level, string? module, string? message)
    {
        var ours = level switch { >= 4 => Level.Error, 3 => Level.Warn, 2 => Level.Info, _ => Level.Debug };
        if (!Wants(ours)) return;
        // libvlc says the same thing for every opening (the seek previews open a file dozens of times):
        // a line already written in the last minute is left out.
        var key = module + "|" + message;
        var now = DateTime.UtcNow;
        lock (Gate)
        {
            if (Said.TryGetValue(key, out var last) && now - last < TimeSpan.FromMinutes(1)) return;
            if (Said.Count > 1000) Said.Clear();
            Said[key] = now;
        }
        Write(ours, "vlc " + module, message ?? "", null);
    }

    /// <summary>A path as the log may show it: its file name.</summary>
    public static string Name(string? path) => string.IsNullOrEmpty(path) ? "" : Scrub(path);

    private static void Write(Level level, string area, string message, Exception? error)
    {
        if (!Wants(level)) return;
        var line = string.Create(CultureInfo.InvariantCulture,
            $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {level.ToString().ToUpperInvariant(),-5} [{area}] {Scrub(message)}");
        if (error is not null) line += Environment.NewLine + Scrub(error.ToString());
        lock (Gate)
        {
            try
            {
                Open();
                // A full file is rolled over before the line, so the line starts the new app.log.
                if (_writer!.BaseStream.Length >= MaxBytes)
                {
                    RollOver();
                    Open();
                }
                _writer!.WriteLine(line);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                // The log can't be written (a bad Log file setting, a full disk): the app goes on without it.
                Close();
            }
        }
    }

    /// <summary>app.log → app.1.log → app.2.log; the oldest goes.</summary>
    private static void RollOver()
    {
        Close();
        var stem = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(_path))!, Path.GetFileNameWithoutExtension(_path));
        var extension = Path.GetExtension(_path);
        string Old(int n) => $"{stem}.{n}{extension}";
        File.Delete(Old(Kept));
        for (var n = Kept - 1; n >= 1; n--)
        {
            if (File.Exists(Old(n))) File.Move(Old(n), Old(n + 1));
        }
        File.Move(_path, Old(1));
    }

    private static void Open()
    {
        if (_writer is not null) return;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
        _writer = new StreamWriter(new FileStream(_path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite)) { AutoFlush = true };
    }

    private static void Close()
    {
        _writer?.Dispose();
        _writer = null;
    }

    // C:\Users\…\Videos\clip.mp4, \\server\share\clip.mp4 and file:///C:/…/clip.mp4 → clip.mp4. A path ends at a
    // quote, a line end or a character Windows doesn't allow in names; spaces inside names are kept.
    [GeneratedRegex(@"(?:file:/{2,3})?(?:[A-Za-z]:|\\\\[^\\/\s'""]+)[\\/][^'""\r\n<>|*?]*", RegexOptions.CultureInvariant)]
    private static partial Regex PathPattern();

    private static string Scrub(string text) => PathPattern().Replace(text, m =>
    {
        // A stack trace line ends in ":line 12" after the file: keep that.
        var path = m.Value;
        var suffix = "";
        var at = path.LastIndexOf(":line ", StringComparison.Ordinal);
        if (at > 2) { suffix = path[at..]; path = path[..at]; }
        var trimmed = path.TrimEnd(' ', '.', ',', ')', ';');
        var tail = path[trimmed.Length..];
        var name = trimmed.Split('\\', '/').LastOrDefault(part => part.Length > 0) ?? "";
        return name + tail + suffix;
    });
}
