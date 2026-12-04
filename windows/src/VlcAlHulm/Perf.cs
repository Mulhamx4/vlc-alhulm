using System.Diagnostics;
using System.Globalization;

namespace VlcAlHulm;

/// <summary>
/// Timing marks for tools/perf.ps1. Off unless the environment variable VLCALHULM_PERF_LOG names a
/// file; then each mark appends "name TAB milliseconds since the process started TAB value".
/// VLCALHULM_PERF_FRAMES=1 also logs every UI frame interval (it keeps the UI rendering, so the
/// script turns it on only for the scrolling run).
/// </summary>
public static class Perf
{
    private static readonly string? LogPath = Environment.GetEnvironmentVariable("VLCALHULM_PERF_LOG");
    private static readonly Lock Gate = new();
    private static DateTime _start;

    public static bool Enabled => LogPath is not null;

    public static bool Frames => Enabled && Environment.GetEnvironmentVariable("VLCALHULM_PERF_FRAMES") == "1";

    /// <summary>Safe from any thread (libvlc raises its events on its own threads).</summary>
    public static void Mark(string name, double value = 0)
    {
        if (LogPath is null) return;
        lock (Gate)
        {
            if (_start == default) _start = Process.GetCurrentProcess().StartTime;
            var ms = (DateTime.Now - _start).TotalMilliseconds;
            try
            {
                File.AppendAllText(LogPath, string.Create(CultureInfo.InvariantCulture, $"{name}\t{ms:F1}\t{value:F1}\n"));
            }
            catch (IOException)
            {
                // A measurement mark is not worth crashing playback for (this can run on a libvlc thread).
            }
        }
    }
}
