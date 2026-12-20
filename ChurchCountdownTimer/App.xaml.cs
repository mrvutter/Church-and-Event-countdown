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

    private static string LogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ChurchCountdownTimer", "error.log");

    protected override void OnStartup(StartupEventArgs e)
    {
        // A surprise error must never take the timer off the screen mid-sermon: log it and keep going.
        DispatcherUnhandledException += (_, ex) => { Log(ex.Exception); ex.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, ex) => Log(ex.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, ex) => { Log(ex.Exception); ex.SetObserved(); };

        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((w, _) => { if (w is MainWindow m) DarkTitleBar(m); }));
        if (e.Args.Length >= 2 && e.Args[0] == "--snapshot")
        {
            // Test mode: draws the control panel off-screen into pictures. Saves no settings, takes no shortcuts,
            // and never opens the projector window, so it is safe even while the real timer is running.
            TestMode = true;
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

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    /// <summary>A dark title bar to match the panel (Windows 10 2004 and later; ignored elsewhere).</summary>
    private static void DarkTitleBar(Window w)
    {
        try
        {
            int on = 1;
            var hwnd = new System.Windows.Interop.WindowInteropHelper(w).Handle;
            DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int));
            int back = 0x141414, text = 0x9C9C9C;   // 0xBBGGRR: the window colour, so bar and window read as one piece (Windows 11)
            DwmSetWindowAttribute(hwnd, 35, ref back, sizeof(int));
            DwmSetWindowAttribute(hwnd, 36, ref text, sizeof(int));
        }
        catch { }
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
