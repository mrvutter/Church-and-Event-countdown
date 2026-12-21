using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace ChurchCountdownTimer;

/// <summary>
/// Dark or light for the control window, switched while the program runs. The colours live in Themes/Dark.xaml and
/// Themes/Light.xaml; this puts one of them first in the program's resources, and every control repaints at once.
/// The projector screen (DisplayView) never uses these colours, so it keeps its own look.
/// </summary>
public static class ThemeManager
{
    public const string Dark = "Dark", Light = "Light", MatchWindows = "System";

    private static readonly ResourceDictionary DarkColors = new() { Source = new Uri("pack://application:,,,/Themes/Dark.xaml") };
    private static readonly ResourceDictionary LightColors = new() { Source = new Uri("pack://application:,,,/Themes/Light.xaml") };

    /// <summary>The operator's choice: Dark, Light or System (match Windows).</summary>
    public static string Choice { get; private set; } = Dark;

    /// <summary>What is on screen now, after "match Windows" is worked out.</summary>
    public static bool IsLight { get; private set; }

    public static event Action? Changed;

    public static string Normalise(string? choice) => choice switch { Light => Light, MatchWindows => MatchWindows, _ => Dark };

    public static void Apply(string? choice)
    {
        Choice = Normalise(choice);
        IsLight = Choice == Light || Choice == MatchWindows && WindowsUsesLightApps();
        var colors = IsLight ? LightColors : DarkColors;
        // Swap the colour set in place (App.xaml starts with Dark). Never stack a second one: the last one loaded would win.
        var merged = Application.Current.Resources.MergedDictionaries;
        int at = -1;
        for (int i = 0; i < merged.Count; i++) if (merged[i].Contains("C.TitleBar")) { at = i; break; }
        if (at < 0) merged.Insert(0, colors);
        else if (merged[at] != colors) merged[at] = colors;

        foreach (Window w in Application.Current.Windows)
            if (w is MainWindow) ApplyTitleBar(w);
        Changed?.Invoke();
    }

    /// <summary>Windows changed its own light/dark setting: follow it if the operator chose "Match Windows".</summary>
    public static void WindowsThemeChanged()
    {
        if (Choice == MatchWindows) Apply(MatchWindows);
    }

    /// <summary>Windows' "app mode" (Settings, Personalisation, Colours). Light when the value is missing, as Windows itself does.</summary>
    public static bool WindowsUsesLightApps()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is not int v || v != 0;
        }
        catch { return true; }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    /// <summary>The title bar follows the theme: dark or light frame (Windows 10 2004 and later), and on Windows 11
    /// the bar takes the window's own colour, so bar and window read as one piece. Ignored on older Windows.</summary>
    public static void ApplyTitleBar(Window w)
    {
        try
        {
            var hwnd = new WindowInteropHelper(w).Handle;
            if (hwnd == IntPtr.Zero) return;
            int dark = IsLight ? 0 : 1;
            DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
            int back = Bgr((Color)Application.Current.FindResource("C.TitleBar"));
            int text = Bgr((Color)Application.Current.FindResource("C.TitleText"));
            DwmSetWindowAttribute(hwnd, 35, ref back, sizeof(int));
            DwmSetWindowAttribute(hwnd, 36, ref text, sizeof(int));
        }
        catch { }
    }

    private static int Bgr(Color c) => c.R | c.G << 8 | c.B << 16;
}
