using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace ChurchCountdownTimer;

public partial class App : Application
{
    private const string InstanceName = "ChurchCountdownTimer.SingleInstance";
    private const string WakeName = "ChurchCountdownTimer.BringToFront";
    private Mutex? _instance;

    private static string LogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ChurchCountdownTimer", "error.log");

    protected override void OnStartup(StartupEventArgs e)
    {
        // A surprise error must never take the timer off the screen mid-sermon: log it and keep going.
        DispatcherUnhandledException += (_, ex) => { Log(ex.Exception); ex.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, ex) => Log(ex.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, ex) => { Log(ex.Exception); ex.SetObserved(); };

        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        if (!Installer.HandleStartup(e.Args)) { Shutdown(); return; }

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
