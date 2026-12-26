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
        await TimeUpChecks(dir, Is, Shot);
        await SetTimeChecks(Is, Shot);
        Click(HelpButton); await Shot(1160, 720, "help.png");
        HelpScroll.ScrollToEnd(); await Shot(1093, 574, "help-small-end.png");
        Click(HelpButton); Is("help closes", HelpLayer.Visibility, Visibility.Collapsed);
        ModeUp.IsChecked = true; await Shot(1093, 574, "up-small.png"); Is("count up mode", _engine.Mode, TimerMode.CountUp);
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

    /// <summary>Time runs out, and the next timer is set.</summary>
    private async Task TimeUpChecks(string dir, Action<string, object, object> Is, Func<double, double, string, Task> Shot)
    {
        static void Click(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        void Projector(string name, DisplayState st, bool corner = false)
        {
            var v = new DisplayView { Width = 1920, Height = 1080 };
            v.ApplyLook(_s, corner); v.Render(st);
            v.Measure(new Size(1920, 1080)); v.Arrange(new Rect(0, 0, 1920, 1080)); v.UpdateLayout();
            Png(v, 1920, 1080, 0.5, Path.Combine(dir, name));
        }
        string Now() { Tick(); var s = BuildState(); return $"{s.Time} [{s.Over}] {StartText.Text}"; }

        Is("paused: typing another time replaces the timer", $"{_engine.Duration.TotalMinutes} {_engine.Elapsed.TotalSeconds} {StartText.Text}", "7 0 CONTINUE");
        MinutesInput.Text = "0"; SecondsInput.Text = "1";
        Is("a fresh timer", Now(), "00:01 [] START");
        Click(StartButton); await Task.Delay(1400);
        Is("time is up: 00:00, nothing under it in the first second", Now(), "00:00 [] NEW TIMER");
        await Task.Delay(1000);
        Is("then the extra time counts on its own line", Now(), "00:00 [\u221200:01] NEW TIMER");
        _engine.Adjust(TimeSpan.FromSeconds(-85)); _engine.Adjust(TimeSpan.Zero);
        Is("and the big number stays", BuildState().Time, "00:00");
        _message = ""; _s.FlashOvertime = false;
        await Shot(1160, 720, "time-up.png");
        var red = DisplayView.ParseColor(_s.DangerColor, Colors.Red);
        Projector("projector-over.png", new DisplayState("00:00", red, "\u221201:25", false, "", "", false, 1, ""));
        Projector("projector-over-full.png", new DisplayState("00:00", red, "\u22121:01:25", false, "Sermon", "Please wrap up", false, 1, "10:42"));
        Projector("projector-over-corner.png", new DisplayState("00:00", red, "\u221201:25", false, "", "", false, 1, ""), corner: true);
        var bare = new DisplayView { Width = 1920, Height = 1080 }; bare.ApplyLook(_s, false);
        Rect Digits(string over)
        {
            bare.Render(new DisplayState("00:00", red, over, false, "", "", false, 1, ""));
            bare.Measure(new Size(1920, 1080)); bare.Arrange(new Rect(0, 0, 1920, 1080)); bare.UpdateLayout();
            return bare.TimeText.TransformToAncestor(bare).TransformBounds(new Rect(bare.TimeText.RenderSize));
        }
        Is("the big number does not move when the extra time appears", Digits("") == Digits("\u221201:25"), true);
        _s.AllowOvertime = false; Is("extra time switched off", Now(), "00:00 [] NEW TIMER"); _s.AllowOvertime = true;
        _s.FlashOvertime = true;

        ClearTimer(); SecondsInput.Text = "1"; MinutesInput.Text = "0"; Click(StartButton); await Task.Delay(2400);
        SecondsInput.Text = "0"; MinutesInput.Text = "12";
        Is("over: typing the next time changes nothing on the projector yet", $"{BuildState().Time} [{(BuildState().Over.Length > 0 ? "extra" : "")}] {_engine.IsRunning}", "00:00 [extra] True");
        Tick(); Is("the big button offers it", StartText.Text, "START 12:00");
        Click(StartButton); Is("one press runs it", $"{Now()} running {_engine.IsRunning}", "12:00 [] PAUSE running True");
        MinutesInput.Text = "3"; Is("running: typing changes nothing", Now(), "12:00 [] PAUSE");
        Click(ClearButton); Is("running: Clear asks first", $"{Now()} {ClearText.Text}", "12:00 [] PAUSE Press again");
        Click(ClearButton); Is("second press clears, the typed time is ready", $"{Now()} {ClearText.Text}", "03:00 [] START Clear");
        SecondsInput.Text = "1"; MinutesInput.Text = "0"; Click(StartButton); await Task.Delay(1300);
        Click(PresetPanel.Children.OfType<Button>().First(b => (string)b.Content == "20 min"));
        Is("over: a quick button sets the next one, waiting for START", $"{Now()} running {_engine.IsRunning}", "20:00 [] START running False");
        SecondsInput.Text = "1"; MinutesInput.Text = "0"; Click(StartButton); await Task.Delay(1300);
        Click(StartButton); Is("over: the big button clears", $"{Now()} running {_engine.IsRunning}", "00:01 [] START running False");
        Click(StartButton); await Task.Delay(1300); _engine.Adjust(TimeSpan.FromMinutes(5));
        Is("over: +5 min gives more time and keeps running", $"{_engine.Remaining.TotalMinutes > 4.9} {_engine.IsRunning} {_engine.TimeUp}", "True True False");
        ClearTimer();
        SecondsInput.Text = "0"; Click(StartButton); Is("no time chosen: START does nothing", _engine.IsRunning, false);
        MinutesInput.Text = "7";
    }

    /// <summary>End at a set time.</summary>
    private async Task SetTimeChecks(Action<string, object, object> Is, Func<double, double, string, Task> Shot)
    {
        static void Click(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        _outputWanted = false;
        ModeUntil.IsChecked = true; Is("set time mode", _engine.Mode, TimerMode.UntilTime);
        var soon = DateTime.Now.AddMinutes(48); soon = soon.Date.AddHours(soon.Hour).AddMinutes(soon.Minute);
        void Type(string h, string m, bool pm) { (pm ? UntilPm : UntilAm).IsChecked = true; UntilHour.Text = h; UntilMinute.Text = m; Tick(); }
        string H(DateTime t) => t.ToString("%h", System.Globalization.CultureInfo.InvariantCulture);
        Type(H(soon), soon.ToString("mm"), soon.Hour >= 12);
        Is("typing a time aims at it", $"{_engine.Target:g} {StartText.Text}", $"{soon:g} START");
        Is("and says so in words", UntilHint.Text, $"It is {Clock(DateTime.Now)} now. The timer will show 48 minutes and reach 00:00 at {Clock(soon)}{(soon.Date == DateTime.Today ? "." : " tomorrow.")}");
        await Shot(1160, 720, "until.png"); await Shot(1093, 574, "until-small.png");
        Click(StartButton); Tick(); Is("START shows it", $"{_outputWanted} {StartText.Text}", $"True ENDS AT {Clock(soon)}");
        var later = soon.AddMinutes(30);
        Type(H(later), later.ToString("mm"), later.Hour >= 12);
        Is("on the projector: a typed time waits for the button", $"{_engine.Target:g} {StartText.Text}", $"{soon:g} CHANGE TO {Clock(later)}");
        Click(StartButton); Tick(); Is("the button changes it", $"{_engine.Target:g} {StartText.Text}", $"{later:g} ENDS AT {Clock(later)}");
        Adjust(5); Tick(); Is("+5 min moves the time, and the boxes follow", $"{_engine.Target:g} {UntilMinute.Text}", $"{later.AddMinutes(5):g} {later.AddMinutes(5):mm}");
        _engine.SetTarget(DateTime.Now.AddSeconds(-85.5)); Tick();
        Is("the time has come: 00:00, the extra time below", $"{BuildState().Time} [{BuildState().Over}] {StartText.Text}", "00:00 [\u221201:25] NEW TIMER");
        Click(UntilQuick.Children.OfType<Button>().First()); Tick();
        Is("a quick time sets the next one at once", _engine.Remaining > TimeSpan.Zero && _engine.Remaining <= TimeSpan.FromMinutes(15), true);
        Click(ClearButton); Click(ClearButton); Tick(); Is("Clear takes it off the projector", $"{_outputWanted} {StartText.Text}", "False START");
        _outputWanted = true; _engine.SetTarget(DateTime.Now.AddSeconds(-30)); Tick(); Click(StartButton); Tick();
        Is("over: the big button clears", $"{_outputWanted} {StartText.Text} {_engine.TimeUp}", "False START False");
        Type("18", "05", false); Is("18:05 is 6:05 in the evening", $"{ReadUntil()} {UntilPm.IsChecked}", "18:05:00 True");
        Type("0", "10", true); Is("0:10 is just after midnight", $"{ReadUntil()} {UntilAm.IsChecked}", "00:10:00 True");
        UntilPm.IsChecked = true; Is("choosing PM after it", $"{UntilHour.Text} {ReadUntil()}", "12 12:10:00");
        Type("12", "00", true); Is("12 PM is noon", ReadUntil()!.Value, TimeSpan.FromHours(12));
        Type("12", "00", false); Is("12 AM is midnight", ReadUntil()!.Value, TimeSpan.Zero);
        var gone = DateTime.Now.AddMinutes(-1);
        Type(H(gone), gone.ToString("mm"), gone.Hour >= 12); Is("a time gone by means tomorrow, and says so", $"{(_engine.Target - gone).TotalHours > 23} {UntilHint.Text.Contains("tomorrow")}", "True True");
        await Shot(1093, 574, "until-tomorrow.png");
        var kept = _engine.Target; Type("25", "00", false); Is("not a time: marked, and nothing changes", $"{UntilHour.BorderBrush == B("Stop")} {UntilMinute.BorderBrush == B("Stop")} {_engine.Target == kept}", "True False True");
        Click(StartButton); Is("and START does nothing", _outputWanted, false);
        Is("remembered as 24-hour time", _s.UntilTime, kept.ToString("HH:mm"));
        ShowUntil(new TimeSpan(10, 30, 0)); ApplyUntilTarget(); ModeCountdown.IsChecked = true;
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
