using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ChurchCountdownTimer;

/// <summary>Test mode (--snapshot folder): presses the panel's buttons, checks the result and saves pictures.</summary>
public partial class MainWindow
{
    public async Task SnapshotAsync(string dir)
    {
        var log = new List<string>();
        void Is(string what, object got, object want) => log.Add($"{(Equals(got, want) ? "PASS" : "FAIL")}  {what}: {got}" + (Equals(got, want) ? "" : $" (expected {want})"));
        static void Click(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        async Task Shot(double w, double h, string name)
        {
            Width = w; Height = h;
            await Task.Delay(300);
            Save(Path.Combine(dir, name));
        }

        await Task.Delay(300);
        Click(PresetPanel.Children.OfType<Button>().First(b => (string)b.Content == "10 min"));
        Is("10 min button", _engine.Duration, TimeSpan.FromMinutes(10));
        await Shot(1160, 720, "idle.png");
        Click(StartButton); await Task.Delay(150);
        Is("START runs the timer", _engine.IsRunning, true);
        Is("START button now pauses", StartText.Text, "PAUSE");
        var before = _engine.Remaining; _engine.Adjust(TimeSpan.FromMinutes(5));
        Is("+5 min", Math.Round((_engine.Remaining - before).TotalMinutes), 5.0);
        MessageInput.Text = "Please wrap up"; SetMessage(MessageInput.Text);
        LabelInput.Text = "Service begins in";
        await Shot(1366, 728, "running-1366.png");
        Click(StartButton); Is("PAUSE stops it", _engine.IsRunning, false);
        await Shot(1093, 574, "small.png");
        Click(NoTitleButton); Is("No title clears the title", LabelInput.Text, "");
        MinutesInput.Text = "x"; Is("a wrong time is marked red", MinutesInput.BorderBrush == B("Stop"), true);
        MinutesInput.Text = "7"; Is("a good time is not", MinutesInput.BorderBrush == B("Stop"), false);
        ModeUntil.IsChecked = true; Is("clock time mode", _engine.Mode, TimerMode.UntilTime);
        await Shot(1093, 574, "until-small.png");
        ModeUp.IsChecked = true; Is("count up mode", _engine.Mode, TimerMode.CountUp);
        Click(SettingsButton); Is("gear opens settings", SettingsLayer.Visibility, Visibility.Visible);
        OverlayRadio.IsChecked = true;
        await Shot(1160, 720, "settings.png");
        SettingsScroll.ScrollToEnd();
        await Shot(1093, 574, "settings-small-end.png");
        CloseSettings(); Is("settings close", SettingsLayer.Visibility, Visibility.Collapsed);
        await ThemeSnapshotsAsync(dir, log);
        Is("projector window never opened by the test", _output.IsVisible, false);
        File.WriteAllLines(Path.Combine(dir, "checks.txt"), log);
    }

    private void Save(string path)
    {
        var el = (FrameworkElement)Content;
        el.UpdateLayout();
        var rtb = new RenderTargetBitmap((int)el.ActualWidth, (int)el.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(el);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(path);
        enc.Save(fs);
    }
}
