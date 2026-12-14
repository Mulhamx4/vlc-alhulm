namespace VlcAlHulm;

/// <summary>Where the app keeps its files: %LocalAppData%\VlcAlHulm (settings, library lists, logs).</summary>
public static class AppData
{
    public static string Folder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VlcAlHulm");
}
