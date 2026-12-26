using System.IO;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ChurchCountdownTimer;

/// <summary>Test mode (--snapshot folder --store): the pictures for the Microsoft Store listing, at 1920x1080.</summary>
public partial class MainWindow
{
    public async Task StorePicturesAsync(string dir)
    {
        static void Click(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        async Task Shot(string name)
        {
            Width = 1600; Height = 900;
            await Task.Delay(400);
            var el = (FrameworkElement)Content;
            el.UpdateLayout();
            Png(el, (int)el.ActualWidth, (int)el.ActualHeight, 1.2, Path.Combine(dir, name));
        }
        void Projector(string name, DisplayState st)
        {
            var v = new DisplayView { Width = 1920, Height = 1080 };
            v.ApplyLook(_s, false);
            v.Render(st);
            v.Measure(new Size(1920, 1080)); v.Arrange(new Rect(0, 0, 1920, 1080)); v.UpdateLayout();
            Png(v, 1920, 1080, 1, Path.Combine(dir, name));
        }
        Directory.CreateDirectory(dir);
        await Task.Delay(300);
        SetDurationFromPreset(TimeSpan.FromMinutes(30));
        LabelInput.Text = "Sermon";
        Click(StartButton); await Task.Delay(1200);
        MessageInput.Text = "Please wrap up"; SetMessage(MessageInput.Text);
        await Shot("1-control-panel.png");
        var text = DisplayView.ParseColor(_s.TextColor, Colors.White);
        var warn = DisplayView.ParseColor(_s.WarningColor, Colors.Gold);
        var clock = _s.ShowClock ? new DateTime(2026, 1, 4, 10, 42, 0).ToString("t") : "";
        Projector("2-projector-countdown.png", new DisplayState("24:59", text, "", false, "Sermon", "", false, 0.17, clock));
        Projector("3-projector-message.png", new DisplayState("01:30", warn, "", false, "Sermon", "Please wrap up", false, 0.95, clock));
        Click(StartButton);
        Click(SettingsButton);
        await Shot("4-settings.png");
        CloseSettings();
        File.WriteAllText(Path.Combine(dir, "store.txt"), $"projector window opened: {_output.IsVisible}");
    }

    private static void Png(FrameworkElement el, int w, int h, double scale, string path)
    {
        var rtb = new RenderTargetBitmap((int)Math.Round(w * scale), (int)Math.Round(h * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        rtb.Render(el);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(path);
        enc.Save(fs);
    }
}
