using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace ChurchCountdownTimer;

public partial class App : Application
{
    private const string InstanceName = "ChurchCountdownTimer.SingleInstance";
    private const string WakeName = "ChurchCountdownTimer.BringToFront";
    private Mutex? _instance;

    /// <summary>True while drawing test pictures: nothing is saved and nothing goes on a screen.</summary>
    public static bool TestMode { get; private set; }

    /// <summary>Test mode with --frame: also bring the test window on screen for a moment to picture the real title bar.</summary>
    public static bool ShowFrame { get; private set; }

    private static string LogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ChurchCountdownTimer", "error.log");

    protected override void OnStartup(StartupEventArgs e)
    {
        // A surprise error must never take the timer off the screen mid-sermon: log it and keep going.
        DispatcherUnhandledException += (_, ex) => { Log(ex.Exception); ex.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, ex) => Log(ex.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, ex) => { Log(ex.Exception); ex.SetObserved(); };

        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        if (e.Args.Length >= 2 && e.Args[0] == "--snapshot")
        {
            // Test mode: draws the control panel off-screen into pictures. Saves no settings, takes no shortcuts,
            // and never opens the projector window, so it is safe even while the real timer is running.
            TestMode = true;
            Directory.CreateDirectory(e.Args[1]);
            ShowFrame = e.Args.Contains("--frame");
            var w = new MainWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowInTaskbar = false, ShowActivated = false };
            w.Show();
            w.Dispatcher.BeginInvoke(async () => { try { if (e.Args.Contains("--store")) await w.StorePicturesAsync(e.Args[1]); else await w.SnapshotAsync(e.Args[1]); } catch (Exception ex) { File.WriteAllText(Path.Combine(e.Args[1], "error.txt"), ex.ToString()); } Shutdown(); });
            return;
        }

        // Only one timer at a time: two output windows would fight each other for the top spot.
        _instance = new Mutex(true, InstanceName, out bool first);
        if (!first)
        {
            try { EventWaitHandle.OpenExisting(WakeName).Set(); } catch { }
            Shutdown();
            return;
        }
        var wake = new EventWaitHandle(false, EventResetMode.AutoReset, WakeName);
        new Thread(() =>
        {
            while (wake.WaitOne())
                Dispatcher.BeginInvoke(() =>
                {
                    if (MainWindow == null) return;
                    if (MainWindow.WindowState == WindowState.Minimized) MainWindow.WindowState = WindowState.Normal;
                    MainWindow.Activate();
                });
        }) { IsBackground = true }.Start();

        base.OnStartup(e);
        var main = new MainWindow();
        MainWindow = main;
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        main.Show();
    }

    private static void Log(Exception? ex)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
            File.AppendAllText(LogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\n\n");
        }
        catch { }
    }
}
