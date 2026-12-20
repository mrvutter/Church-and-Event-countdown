using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace ChurchCountdownTimer;

/// <summary>Shows a big screen number on every screen for 3 seconds so the operator knows which is which.</summary>
internal static class IdentifyWindow
{
    public static void Flash(DisplayInfo d)
    {
        var w = new Window
        {
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            ShowInTaskbar = false, ShowActivated = false, Topmost = true, ResizeMode = ResizeMode.NoResize,
            Content = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(235, 0x14, 0x12, 0x0B)), CornerRadius = new CornerRadius(30),
                Child = new Viewbox
                {
                    Margin = new Thickness(20),
                    Child = new TextBlock { Text = d.Number.ToString(), Foreground = Brushes.White, FontWeight = FontWeights.Bold, FontFamily = (FontFamily)Application.Current.Resources["F.Text"] },
                },
            },
        };
        var hwnd = new WindowInteropHelper(w).EnsureHandle();
        int size = Math.Min(d.Bounds.Width, d.Bounds.Height) / 3;
        int x = d.Bounds.Left + (d.Bounds.Width - size) / 2, y = d.Bounds.Top + (d.Bounds.Height - size) / 2;
        Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, x, y, size, size, Native.SWP_NOACTIVATE);
        w.Show();
        Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, x, y, size, size, Native.SWP_NOACTIVATE);
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        t.Tick += (_, _) => { t.Stop(); w.Close(); };
        t.Start();
    }
}
