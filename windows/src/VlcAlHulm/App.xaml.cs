using Microsoft.UI.Xaml;

namespace VlcAlHulm;

public partial class App : Application
{
    private MainWindow? _window;

    /// <summary>%LocalAppData%\VlcAlHulm\crash.log: the last unhandled error, for bug reports.</summary>
    public static string CrashLog { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VlcAlHulm", "crash.log");

    public App()
    {
        UnhandledException += (_, e) => WriteCrash(e.Exception);
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            // A file passed on the command line ("Open with" / double-click) plays straight away.
            var file = Environment.GetCommandLineArgs().Skip(1).FirstOrDefault(File.Exists);
            _window = new MainWindow(file);
            _window.Activate();
        }
        catch (Exception e)
        {
            WriteCrash(e);
            throw;
        }
    }

    private static void WriteCrash(Exception e)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(CrashLog)!);
            File.WriteAllText(CrashLog, $"{DateTime.Now:O}\n{e}\n");
        }
        catch (IOException)
        {
            // Nothing more we can do while crashing.
        }
    }
}
