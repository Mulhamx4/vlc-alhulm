[assembly: AssemblyFixture(typeof(VlcAlHulm.Tests.LogToTemp))]

namespace VlcAlHulm.Tests;

/// <summary>A folder of its own for one test, deleted afterwards. The stores are given it instead of the app's data folder.</summary>
public sealed class TestFolder : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "VlcAlHulm.Tests", Guid.NewGuid().ToString("N"));

    public TestFolder() => Directory.CreateDirectory(Path);

    public string File(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        try { Directory.Delete(Path, recursive: true); }
        catch (IOException) { }
    }
}

/// <summary>
/// Before any test: the log writes to a file of the tests' own, never the app's %LocalAppData%\VlcAlHulm\logs
/// (a damaged file in a test writes a warning).
/// </summary>
public sealed class LogToTemp : IDisposable
{
    public static string File { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "VlcAlHulm.Tests", $"log-{Environment.ProcessId}.log");

    public LogToTemp()
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(File)!);
        Log.Configure(true, File, "Errors and warnings");
    }

    /// <summary>The log so far, read the way the app's own log is shared: open for writing.</summary>
    public static string Text()
    {
        using var stream = new FileStream(File, FileMode.OpenOrCreate, FileAccess.Read, FileShare.ReadWrite);
        return new StreamReader(stream).ReadToEnd();
    }

    public void Dispose() => Log.Configure(false, File, "Errors only");
}
