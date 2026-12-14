using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace VlcAlHulm;

public partial class App : Application
{
    private MainWindow? _window;

    public App()
    {
        // Plan 5, C5: every error nobody caught goes to the log (Log.cs). One on the UI thread (an event
        // handler, an async void after its await) is shown in the app's own dialog and the app goes on.
        UnhandledException += (_, e) =>
        {
            Log.Error("crash", "An error nobody caught, on the UI thread.", e.Exception);
            if (_window is null) return; // while starting: nothing to go on with
            e.Handled = true;
            _window.ShowError(e.Exception);
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Error("task", "A background task failed and nothing waited for it.", e.Exception);
            e.SetObserved();
        };
        // An error in an await's continuation or an async void comes back through the UI thread's
        // synchronization context: wrapped, so it is reported like the rest instead of closing the app.
        if (SynchronizationContext.Current is { } ui) SynchronizationContext.SetSynchronizationContext(new GuardedContext(ui));
        Guarded.Report = error => _window?.ShowError(error);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Log.Error("crash", "An error nobody caught, off the UI thread: the app closes.", e.ExceptionObject as Exception);
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            // A file passed on the command line ("Open with" / double-click) plays straight away.
            var file = Environment.GetCommandLineArgs().Skip(1).FirstOrDefault(File.Exists);
            // The settings first, so the log follows them before the library's stores read their files.
            var settings = new Settings.SettingsStore();
            MainWindow.ApplyLogSettings(settings);
            _window = new MainWindow(file, settings);
            _window.Activate();
        }
        catch (Exception e)
        {
            Log.Error("start", "The window could not open.", e);
            throw;
        }
    }
}

/// <summary>
/// Plan 5, C5: an error in a DispatcherQueue callback (TryEnqueue, a timer's Tick) never reaches
/// Application.UnhandledException: WinUI closes the app at once. Those callbacks run through here
/// instead, so the error is logged, shown, and the app goes on.
/// </summary>
internal static class Guarded
{
    /// <summary>Shows a caught error (App: the window's error dialog).</summary>
    public static Action<Exception>? Report;

    private static readonly Queue<DateTime> Recent = new();

    public static void Run(Action action)
    {
        try { action(); }
        catch (Exception e) { Fail(e); }
    }

    public static void Fail(Exception error)
    {
        Log.Error("crash", "An error nobody caught, in a posted callback.", error);
        // A callback that fails over and over is logged each time, but shown only for the first few.
        var now = DateTime.UtcNow;
        while (Recent.Count > 0 && now - Recent.Peek() > TimeSpan.FromSeconds(10)) Recent.Dequeue();
        Recent.Enqueue(now);
        if (Recent.Count <= 3) Report?.Invoke(error);
    }

    public static bool EnqueueGuarded(this DispatcherQueue queue, Action action) => queue.TryEnqueue(() => Run(action));

    public static bool EnqueueGuarded(this DispatcherQueue queue, DispatcherQueuePriority priority, Action action) =>
        queue.TryEnqueue(priority, () => Run(action));

    /// <summary>The timer's Tick, guarded.</summary>
    public static void OnTick(this DispatcherQueueTimer timer, Action action) => timer.Tick += (_, _) => Run(action);

    /// <summary>XAML's timer, guarded the same way.</summary>
    public static void OnTick(this DispatcherTimer timer, Action action) => timer.Tick += (_, _) => Run(action);
}

/// <summary>The UI thread's synchronization context, with each posted continuation guarded.</summary>
internal sealed class GuardedContext(SynchronizationContext inner) : SynchronizationContext
{
    public override void Post(SendOrPostCallback d, object? state) => inner.Post(s => Guarded.Run(() => d(s)), state);

    public override void Send(SendOrPostCallback d, object? state) => inner.Send(s => Guarded.Run(() => d(s)), state);

    public override SynchronizationContext CreateCopy() => this;
}
