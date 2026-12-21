using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace ChurchCountdownTimer;

/// <summary>
/// The operator's control panel. It stays on the operator's own screen while the
/// separate <see cref="OutputWindow"/> shows the timer on the projector / stage screen.
/// </summary>
public partial class MainWindow : Window
{
    private static Brush B(string name) => (Brush)Application.Current.FindResource("B." + name);
    private const int WM_SETTINGCHANGE = 0x001A;

    private readonly Settings _s = App.TestMode ? new Settings() : Settings.Load();
    private readonly TimerEngine _engine = new();
    private readonly OutputWindow _output = new();
    private readonly DispatcherTimer _ui = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(100) };
    private List<DisplayInfo> _displays = new();
    private bool _loading = true;
    private bool _outputWanted;      // the operator asked for the timer to be on screen
    private string _message = "";
    private DateTime _messageAt;
    private RemoteServer? _remote;
    private volatile string _stateJson = "{}";

    private static readonly string[] TextColors = { "#FFFFFF", "#FFEB3B", "#4CAF50", "#03A9F4", "#FF9800", "#E91E63", "#000000" };
    private static readonly string[] BackColors = { "#000000", "#0D1B3E", "#0B3D2E", "#3E0B0B", "#2E1A47", "#333333", "#FFFFFF" };

    private enum Hk { Toggle = 1, Plus1, Minus1, Plus5, Reset, ShowHide, ClearMsg }

    public MainWindow()
    {
        ThemeManager.Apply(_s.Appearance);
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width - 20);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height - 20);

        BuildPresets();
        BuildQuickMessages();
        BuildSwatches(TextSwatches, TextColors, c => _s.TextColor = c);
        BuildSwatches(BackSwatches, BackColors, c => _s.BackgroundColor = c);
        LoadIntoUi();
        RefreshDisplays();
        _loading = false;

        ApplyMode();
        ApplyLookAndPlacement();

        _ui.Tick += (_, _) => Tick();
        _ui.Start();

        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            ThemeManager.ApplyTitleBar(this);
            HwndSource.FromHwnd(hwnd)!.AddHook(WndProc);
            if (!App.TestMode) RegisterHotkeys(hwnd);
        };
        PreviewKeyDown += OnPreviewKeyDown;
        Closing += (_, _) => Shutdown();
        // The swatch rings are set from code, so repaint them on a theme change. ThemeManager lives for the whole program,
        // so let go of this window when it closes, or the event would keep it alive.
        ThemeManager.Changed += MarkSelectedSwatches;
        Closed += (_, _) => ThemeManager.Changed -= MarkSelectedSwatches;
        if (_s.RemoteEnabled) StartRemote();
    }

    // ───────────────────────── setup ─────────────────────────

    private void LoadIntoUi()
    {
        var d = TimeSpan.FromSeconds(_s.DurationSeconds);
        MinutesInput.Text = ((int)d.TotalMinutes).ToString();
        SecondsInput.Text = d.Seconds.ToString();
        UntilInput.Text = _s.UntilTime;
        LabelInput.Text = _s.Label;
        (_s.Mode == 1 ? ModeUntil : _s.Mode == 2 ? ModeUp : ModeCountdown).IsChecked = true;

        (_s.Overlay ? OverlayRadio : FullscreenRadio).IsChecked = true;
        foreach (ComboBoxItem item in PositionCombo.Items)
            if ((string)item.Tag == _s.OverlayPosition) PositionCombo.SelectedItem = item;
        if (PositionCombo.SelectedIndex < 0) PositionCombo.SelectedIndex = 5;
        ScaleSlider.Value = _s.OverlayScale;
        OpacitySlider.Value = _s.OverlayOpacity;
        KeepOnTopCheck.IsChecked = _s.KeepOnTop;

        WarnInput.Text = (_s.WarnSeconds / 60.0).ToString("0.##", CultureInfo.InvariantCulture);
        DangerInput.Text = _s.DangerSeconds.ToString();
        OvertimeCheck.IsChecked = _s.AllowOvertime;
        FlashCheck.IsChecked = _s.FlashOvertime;
        ProgressCheck.IsChecked = _s.ShowProgressBar;
        ClockCheck.IsChecked = _s.ShowClock;
        RemoteCheck.IsChecked = _s.RemoteEnabled;
        (ThemeManager.Choice == ThemeManager.Light ? ThemeLight : ThemeManager.Choice == ThemeManager.MatchWindows ? ThemeSystem : ThemeDark).IsChecked = true;

        _engine.SetDuration(d);
    }

    private void BuildPresets()
    {
        PresetPanel.Children.Clear();
        foreach (var part in _s.Presets.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!int.TryParse(part, out var min) || min <= 0) continue;
            var b = new Button { Content = $"{min} min", Style = (Style)FindResource("Btn") };
            b.Click += (_, _) => SetDurationFromPreset(TimeSpan.FromMinutes(min));
            PresetPanel.Children.Add(b);
        }
    }

    private void BuildQuickMessages()
    {
        QuickMessagePanel.Children.Clear();
        foreach (var msg in _s.QuickMessages)
        {
            var b = new Button { Content = msg, Style = (Style)FindResource("Btn") };
            b.Click += (_, _) => { MessageInput.Text = msg; SetMessage(msg); };
            QuickMessagePanel.Children.Add(b);
        }
    }

    private void BuildSwatches(WrapPanel panel, string[] colors, Action<string> pick)
    {
        foreach (var hex in colors)
        {
            var b = new Button
            {
                Width = 30, Height = 30, Margin = new Thickness(0, 0, 4, 4), Cursor = Cursors.Hand, Tag = hex, Focusable = false,
                Background = new SolidColorBrush(DisplayView.ParseColor(hex, Colors.Black)),
                BorderBrush = B("LineStrong"), BorderThickness = new Thickness(1), ToolTip = hex,
            };
            b.Template = SwatchTemplate();
            b.Click += (_, _) => { pick(hex); ApplyLookAndPlacement(); };
            panel.Children.Add(b);
        }
    }

    private static ControlTemplate SwatchTemplate()
    {
        System.Windows.Data.Binding Own(string path) => new(path) { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent };
        var chip = new FrameworkElementFactory(typeof(Border));
        chip.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        chip.SetResourceReference(Border.BorderBrushProperty, "B.LineStrong");
        chip.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        chip.SetBinding(Border.BackgroundProperty, Own("Background"));
        // The ring stands clear of the colour, so it shows around white as well.
        var ring = new FrameworkElementFactory(typeof(Border));
        ring.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
        ring.SetValue(Border.PaddingProperty, new Thickness(2));
        ring.SetValue(Border.BorderThicknessProperty, new Thickness(1.5));
        ring.SetBinding(Border.BorderBrushProperty, Own("BorderBrush"));
        ring.AppendChild(chip);
        return new ControlTemplate(typeof(Button)) { VisualTree = ring };
    }

    private void MarkSelectedSwatches()
    {
        foreach (Button b in TextSwatches.Children) MarkSwatch(b, (string)b.Tag == _s.TextColor);
        foreach (Button b in BackSwatches.Children) MarkSwatch(b, (string)b.Tag == _s.BackgroundColor);
    }

    private static void MarkSwatch(Button b, bool selected)
    {
        b.BorderBrush = selected ? B("Light") : Brushes.Transparent;
    }

    // ───────────────────────── screens ─────────────────────────

    private void RefreshDisplays(bool afterDisplayChange = false)
    {
        var wasLoading = _loading;
        _loading = true;
        _displays = DisplayInfo.GetAll();
        DisplayCombo.ItemsSource = _displays;

        // Remembered screen first. At start-up, fall back to the first screen that is NOT the operator's
        // main screen. After a cable is pulled, pick nothing: never move the timer onto the operator's screen.
        var pick = _displays.FirstOrDefault(d => d.DeviceName == _s.OutputDevice);
        if (pick == null && (!afterDisplayChange || _s.OutputDevice == null))
            pick = _displays.FirstOrDefault(d => !d.IsPrimary) ?? (afterDisplayChange ? null : _displays.FirstOrDefault());
        DisplayCombo.SelectedItem = pick;
        _loading = wasLoading;
    }

    private DisplayInfo? CurrentDisplay => DisplayCombo.SelectedItem as DisplayInfo;

    private Native.RECT OutputRect(DisplayInfo d)
    {
        var b = d.Bounds;
        if (!_s.Overlay) return b;
        int w = Math.Max(160, b.Width * _s.OverlayScale / 100);
        int h = w * 9 / 16;
        int m = b.Width / 60;
        int x = _s.OverlayPosition.EndsWith("Left") ? b.Left + m
              : _s.OverlayPosition.EndsWith("Right") ? b.Right - w - m
              : b.Left + (b.Width - w) / 2;
        int y = _s.OverlayPosition.StartsWith("Top") ? b.Top + m : b.Bottom - h - m;
        return new Native.RECT(x, y, x + w, y + h);
    }

    private void ApplyLookAndPlacement()
    {
        if (_loading) return;
        ReadLookFromUi();
        _output.View.ApplyLook(_s, _s.Overlay);
        Preview.ApplyLook(_s, _s.Overlay);
        _output.KeepOnTop = _s.KeepOnTop;
        OverlayOptions.Visibility = _s.Overlay ? Visibility.Visible : Visibility.Collapsed;
        MarkSelectedSwatches();

        var d = CurrentDisplay;
        if (d != null && !App.TestMode)
        {
            _output.SetTarget(OutputRect(d));
            if (_outputWanted && !_output.IsVisible)
            {
                _output.View.ForceNextRender();
                _output.ShowOutput();
            }
        }
        _s.Save();
    }

    private void ReadLookFromUi()
    {
        _s.Label = LabelInput.Text;
        _s.Overlay = OverlayRadio.IsChecked == true;
        _s.OverlayPosition = (PositionCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "BottomRight";
        _s.OverlayScale = (int)ScaleSlider.Value;
        _s.OverlayOpacity = (int)OpacitySlider.Value;
        _s.KeepOnTop = KeepOnTopCheck.IsChecked == true;
        if (double.TryParse(WarnInput.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var warnMin) && warnMin >= 0)
            _s.WarnSeconds = (int)(warnMin * 60);
        if (int.TryParse(DangerInput.Text, out var dangerSec) && dangerSec >= 0) _s.DangerSeconds = dangerSec;
        _s.AllowOvertime = OvertimeCheck.IsChecked == true;
        _s.FlashOvertime = FlashCheck.IsChecked == true;
        _s.ShowProgressBar = ProgressCheck.IsChecked == true;
        _s.ShowClock = ClockCheck.IsChecked == true;
        if (CurrentDisplay != null) _s.OutputDevice = CurrentDisplay.DeviceName;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Native.WM_HOTKEY)
        {
            OnHotkey((Hk)wParam.ToInt32());
            handled = true;
        }
        else if (msg == WM_SETTINGCHANGE && lParam != IntPtr.Zero && Marshal.PtrToStringUni(lParam) == "ImmersiveColorSet")
        {
            // Windows switched between light and dark: follow it when the operator chose "Match Windows".
            Dispatcher.BeginInvoke(ThemeManager.WindowsThemeChanged, DispatcherPriority.Background);
        }
        else if (msg == Native.WM_DISPLAYCHANGE)
        {
            // A projector was plugged in, unplugged or changed resolution. Re-measure after Windows settles.
            Dispatcher.BeginInvoke(() =>
            {
                RefreshDisplays(afterDisplayChange: true);
                // Projector gone: take the timer down rather than dropping it onto the operator's screen.
                // When it comes back, ApplyLookAndPlacement puts the timer back on it.
                if (CurrentDisplay == null) _output.HideOutput();
                ApplyLookAndPlacement();
            }, DispatcherPriority.Background);
        }
        return IntPtr.Zero;
    }

    // ───────────────────────── the clock ─────────────────────────

    private static readonly Brush KeyOnAmber = new SolidColorBrush(Color.FromArgb(0xB3, 0x14, 0x14, 0x14));

    private void Tick()
    {
        if (_engine.Mode == TimerMode.Countdown && !_s.AllowOvertime && _engine.IsRunning && _engine.Remaining <= TimeSpan.Zero)
            _engine.StopAtZero();

        var st = BuildState();
        Preview.Render(st);
        if (_output.IsVisible) _output.View.Render(st);   // DisplayView skips frames where nothing changed

        const string Play = "\uE768", Pause = "\uE769", Tick = "\uE73E", Screen = "\uE7F4", Hide = "\uED1A";
        (StartIcon.Text, StartText.Text) = _engine.Mode == TimerMode.UntilTime
                ? (_output.IsVisible ? (Tick, "ON THE PROJECTOR") : (Screen, "SHOW ON PROJECTOR"))
            : _engine.IsRunning ? (Pause, "PAUSE") : (Play, _engine.Elapsed > TimeSpan.Zero ? "CONTINUE" : "START");
        // Amber while it is the thing to press next, calm once it is doing its job.
        bool calm = _engine.IsRunning || _engine.Mode == TimerMode.UntilTime && _output.IsVisible;
        StartButton.Background = B(calm ? "Raised" : "Go");
        StartButton.Foreground = B(calm ? "Text" : "OnGo");
        StartKey.Foreground = calm ? B("Muted") : KeyOnAmber;
        ShowHideIcon.Text = _output.IsVisible ? Hide : Screen;
        ShowHideText.Text = _output.IsVisible ? "Take the timer off the projector" : "Put on projector without starting";
        ShowHideButton.Background = B(_output.IsVisible ? "LiveSoft" : "Raised");
        ShowHideButton.Foreground = B(_output.IsVisible ? "LiveText" : "Text");
        PreviewFrame.BorderBrush = B(_output.IsVisible ? "Stop" : "LineStrong");
        PreviewHiddenBanner.Visibility = _output.IsVisible ? Visibility.Collapsed : Visibility.Visible;
        RunningHint.Visibility = _engine.Elapsed > TimeSpan.Zero && _engine.Mode == TimerMode.Countdown ? Visibility.Visible : Visibility.Collapsed;

        var d = CurrentDisplay;
        if (_output.IsVisible && d != null)
        {
            OnAirBadge.Background = B("LiveSoft"); OnAirDot.Fill = B("Stop"); OnAirText.Foreground = B("LiveText");
            OnAirText.Text = $"On the projector ({d.WindowsName})";
        }
        else
        {
            OnAirBadge.Background = Brushes.Transparent; OnAirDot.Fill = B("LineStrong"); OnAirText.Foreground = B("Muted");
            OnAirText.Text = _outputWanted && d == null ? "Projector disconnected" : "Not on the projector";
        }

        StatusText.Text = StatusLine(d);
        Native.SetThreadExecutionState(_output.IsVisible
            ? Native.ES_CONTINUOUS | Native.ES_DISPLAY_REQUIRED | Native.ES_SYSTEM_REQUIRED
            : Native.ES_CONTINUOUS);

        _stateJson = JsonSerializer.Serialize(new
        {
            time = st.Time,
            color = $"#{st.TimeColor.R:X2}{st.TimeColor.G:X2}{st.TimeColor.B:X2}",
            running = _engine.IsRunning || _engine.Mode == TimerMode.UntilTime,
            visible = _output.IsVisible,
            message = _message,
        });
    }

    private string StatusLine(DisplayInfo? d)
    {
        if (d == null) return "No projector found. Connect it and it is picked up automatically.";
        if (_displays.Count == 1)
            return "Only one screen is connected, so the timer will cover this window. Connect the projector, or press Ctrl+Shift+F10 to take the timer off.";
        if (d.IsPrimary)
            return $"Careful: the timer is set to go on {d.WindowsName}, which is this main screen. Choose the projector in Settings (the gear, top right).";
        return $"The timer goes on {d.WindowsName} ({d.Bounds.Width}×{d.Bounds.Height}), in front of your other programs."
               + (_s.KeepOnTop ? "" : " (Keep-in-front is off, so other programs can cover it.)");
    }

    private DisplayState BuildState()
    {
        var rem = _engine.Remaining;
        var mode = _engine.Mode;
        if (!_s.AllowOvertime && mode != TimerMode.CountUp && rem < TimeSpan.Zero) rem = TimeSpan.Zero;
        var text = TimerEngine.Format(rem, mode);

        var color = DisplayView.ParseColor(_s.TextColor, Colors.White);
        bool over = mode != TimerMode.CountUp && rem <= TimeSpan.Zero;
        if (mode != TimerMode.CountUp)
        {
            if (over || rem.TotalSeconds <= _s.DangerSeconds) color = DisplayView.ParseColor(_s.DangerColor, Colors.Red);
            else if (rem.TotalSeconds <= _s.WarnSeconds) color = DisplayView.ParseColor(_s.WarningColor, Colors.Gold);
        }

        bool blinkPhase = DateTime.Now.Millisecond >= 500;
        bool dim = over && rem.TotalSeconds <= -1 && _s.FlashOvertime && blinkPhase;
        bool msgDim = FlashMessageCheck.IsChecked == true && _message.Length > 0
                      && (DateTime.Now - _messageAt).TotalSeconds < 5 && blinkPhase;

        return new DisplayState(text, color, dim, _s.Label, _message, msgDim, _engine.Progress,
            _s.ShowClock ? DateTime.Now.ToString("t") : "");
    }

    // ───────────────────────── actions ─────────────────────────

    private void ShowOutput()
    {
        _outputWanted = true;
        if (CurrentDisplay == null || App.TestMode) return;
        _output.SetTarget(OutputRect(CurrentDisplay));
        _output.View.Render(BuildState());
        _output.ShowOutput();
    }

    private void HideOutput()
    {
        _outputWanted = false;
        _output.HideOutput();
    }

    private void ToggleStart()
    {
        if (_engine.Mode == TimerMode.UntilTime) { ShowOutput(); return; }
        if (!_engine.IsRunning && !_output.IsVisible) ShowOutput();
        if (!_engine.IsRunning && _engine.Mode == TimerMode.Countdown && _engine.StoppedAtZero)
        {
            _engine.SetDuration(InputDuration() ?? _engine.Duration);
        }
        _engine.Toggle();
    }

    private void ResetTimer()
    {
        if (_engine.Mode == TimerMode.Countdown) _engine.SetDuration(InputDuration() ?? _engine.Duration);
        _engine.Reset();
    }

    private void SetMessage(string msg)
    {
        _message = msg.Trim();
        _messageAt = DateTime.Now;
    }

    private void OnHotkey(Hk k)
    {
        switch (k)
        {
            case Hk.Toggle: ToggleStart(); break;
            case Hk.Plus1: _engine.Adjust(TimeSpan.FromMinutes(1)); break;
            case Hk.Minus1: _engine.Adjust(TimeSpan.FromMinutes(-1)); break;
            case Hk.Plus5: _engine.Adjust(TimeSpan.FromMinutes(5)); break;
            case Hk.Reset: ResetTimer(); break;
            case Hk.ShowHide: if (_output.IsVisible) HideOutput(); else ShowOutput(); break;
            case Hk.ClearMsg: SetMessage(""); break;
        }
    }

    private void RegisterHotkeys(IntPtr hwnd)
    {
        // Many PCs already have Ctrl+Alt shortcuts taken (graphics drivers, keyboard tools),
        // so each action tries a neat F-key row first, then fallbacks, and the panel lists what really works.
        const uint cs = Native.MOD_CONTROL | Native.MOD_SHIFT, ca = Native.MOD_CONTROL | Native.MOD_ALT;
        var actions = new (Hk id, string what, (uint mods, uint vk, string name)[] keys)[]
        {
            (Hk.Reset,    "reset",            new[] { (cs, 0x74u, "Ctrl+Shift+F5"),  (ca, 0x52u, "Ctrl+Alt+R") }),
            (Hk.Minus1,   "−1 min",           new[] { (cs, 0x75u, "Ctrl+Shift+F6"),  (ca, 0x22u, "Ctrl+Alt+PgDn") }),
            (Hk.Plus1,    "+1 min",           new[] { (cs, 0x76u, "Ctrl+Shift+F7"),  (ca, 0x21u, "Ctrl+Alt+PgUp") }),
            (Hk.Plus5,    "+5 min",           new[] { (cs, 0x77u, "Ctrl+Shift+F8"),  (ca, 0x24u, "Ctrl+Alt+Home") }),
            (Hk.Toggle,   "start/pause",      new[] { (cs, 0x78u, "Ctrl+Shift+F9"),  (ca, 0x20u, "Ctrl+Alt+Space"), (ca, 0x13u, "Ctrl+Alt+Pause") }),
            (Hk.ShowHide, "show/hide timer",  new[] { (cs, 0x79u, "Ctrl+Shift+F10"), (ca, 0x48u, "Ctrl+Alt+H") }),
            (Hk.ClearMsg, "clear message",    new[] { (cs, 0x7Au, "Ctrl+Shift+F11"), (ca, 0x4Du, "Ctrl+Alt+M"), (ca, 0x23u, "Ctrl+Alt+End") }),
        };
        var working = new List<string>();
        var failed = new List<string>();
        foreach (var (id, what, keys) in actions)
        {
            var got = keys.FirstOrDefault(k => Native.RegisterHotKey(hwnd, (int)id, k.mods | Native.MOD_NOREPEAT, k.vk));
            if (got.name != null) working.Add($"{got.name} {what}");
            else failed.Add(what);
        }
        HotkeyHint.Text = working.Count > 0
            ? "These work even while you are in another program:\n" + string.Join("\n", working)
            : "";
        if (failed.Count > 0)
        {
            HotkeyWarning.Text = $"No free shortcut on this PC for: {string.Join(", ", failed)}. Use the buttons, or these keys while this window is active: Space, ↑, ↓, →, R, H.";
            HotkeyWarning.Visibility = Visibility.Visible;
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (SettingsLayer.Visibility == Visibility.Visible)   // keys belong to the settings while they are open
        {
            if (e.Key == Key.Escape && Keyboard.FocusedElement is not ComboBoxItem) { CloseSettings(); e.Handled = true; }
            return;
        }
        if (Keyboard.FocusedElement is TextBox or ComboBox or ComboBoxItem or Slider) return;
        switch (e.Key)
        {
            case Key.Space: ToggleStart(); break;
            case Key.Up: _engine.Adjust(TimeSpan.FromMinutes(1)); break;
            case Key.Down: _engine.Adjust(TimeSpan.FromMinutes(-1)); break;
            case Key.Right: _engine.Adjust(TimeSpan.FromMinutes(5)); break;
            case Key.R: ResetTimer(); break;
            case Key.H: if (_output.IsVisible) HideOutput(); else ShowOutput(); break;
            default: return;
        }
        e.Handled = true;
    }

    // ───────────────────────── timer inputs ─────────────────────────

    private TimeSpan? InputDuration()
    {
        static int N(string t) => int.TryParse(t.Trim(), out var v) && v >= 0 ? v : -1;
        int m = N(MinutesInput.Text), s = N(SecondsInput.Text);
        if (m < 0 || s < 0) return null;
        return TimeSpan.FromMinutes(m) + TimeSpan.FromSeconds(s);
    }

    private void SetDurationFromPreset(TimeSpan d)
    {
        _loading = true;
        MinutesInput.Text = ((int)d.TotalMinutes).ToString();
        SecondsInput.Text = d.Seconds.ToString();
        _loading = false;
        if (_engine.Mode != TimerMode.Countdown) ModeCountdown.IsChecked = true;
        _engine.SetDuration(d);
        _s.DurationSeconds = (int)d.TotalSeconds;
        _s.Save();
    }

    private void Duration_Changed(object sender, TextChangedEventArgs e)
    {
        if (_loading) return;
        var d = InputDuration();
        MarkInput((TextBox)sender, d != null);
        if (d == null) return;
        _s.DurationSeconds = (int)d.Value.TotalSeconds;
        // Never change a live timer under the speaker because someone is typing.
        if (!_engine.IsRunning && _engine.Elapsed == TimeSpan.Zero) _engine.SetDuration(d.Value);
        _s.Save();
    }

    private void Until_Changed(object sender, TextChangedEventArgs e)
    {
        if (_loading) return;
        _s.UntilTime = UntilInput.Text;
        ApplyUntilTarget();
        _s.Save();
    }

    private static void MarkInput(TextBox box, bool valid)
    {
        if (valid) box.ClearValue(BorderBrushProperty); else box.BorderBrush = B("Stop");
    }

    private void ApplyUntilTarget()
    {
        if (DateTime.TryParse(UntilInput.Text, CultureInfo.CurrentCulture, DateTimeStyles.NoCurrentDateDefault, out var t) ||
            DateTime.TryParse(UntilInput.Text, CultureInfo.InvariantCulture, DateTimeStyles.NoCurrentDateDefault, out t))
        {
            var target = DateTime.Today + t.TimeOfDay;
            // Typed a time that already passed more than an hour ago? They mean tomorrow.
            if (target < DateTime.Now.AddHours(-1)) target = target.AddDays(1);
            _engine.SetTarget(target);
            UntilHint.Text = $"Counting to {target:dddd h:mm tt}.";
            MarkInput(UntilInput, true);
        }
        else
        {
            UntilHint.Text = "Type a time like 10:30 or 6:45 PM.";
            MarkInput(UntilInput, false);
        }
    }

    private void Mode_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        ApplyMode();
    }

    private void ApplyMode()
    {
        var mode = ModeUntil.IsChecked == true ? TimerMode.UntilTime : ModeUp.IsChecked == true ? TimerMode.CountUp : TimerMode.Countdown;
        _s.Mode = (int)mode;
        _engine.SetMode(mode);
        CountdownPanel.Visibility = mode == TimerMode.Countdown ? Visibility.Visible : Visibility.Collapsed;
        UntilPanel.Visibility = mode == TimerMode.UntilTime ? Visibility.Visible : Visibility.Collapsed;
        UpPanel.Visibility = mode == TimerMode.CountUp ? Visibility.Visible : Visibility.Collapsed;
        if (mode == TimerMode.Countdown) _engine.SetDuration(InputDuration() ?? TimeSpan.FromSeconds(_s.DurationSeconds));
        if (mode == TimerMode.UntilTime) ApplyUntilTarget();
        _s.Save();
    }

    // ───────────────────────── event handlers ─────────────────────────

    private void Start_Click(object sender, RoutedEventArgs e) => ToggleStart();
    private void Reset_Click(object sender, RoutedEventArgs e) => ResetTimer();
    private void Minus1_Click(object sender, RoutedEventArgs e) => _engine.Adjust(TimeSpan.FromMinutes(-1));
    private void Plus1_Click(object sender, RoutedEventArgs e) => _engine.Adjust(TimeSpan.FromMinutes(1));
    private void Plus5_Click(object sender, RoutedEventArgs e) => _engine.Adjust(TimeSpan.FromMinutes(5));
    private void ShowHide_Click(object sender, RoutedEventArgs e) { if (_output.IsVisible) HideOutput(); else ShowOutput(); }

    private void SendMessage_Click(object sender, RoutedEventArgs e) => SetMessage(MessageInput.Text);
    private void ClearMessage_Click(object sender, RoutedEventArgs e) { MessageInput.Text = ""; SetMessage(""); }
    private void MessageInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { SetMessage(MessageInput.Text); e.Handled = true; }
    }

    private void LabelPreset_Click(object sender, RoutedEventArgs e)
    {
        LabelInput.Text = sender == NoTitleButton ? "" : (string)((Button)sender).Content;
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        if (SettingsLayer.Visibility == Visibility.Visible) { CloseSettings(); return; }
        SettingsLayer.Visibility = Visibility.Visible;
        DisplayCombo.Focus();   // so Tab starts in the settings
        if (App.TestMode || !SystemParameters.ClientAreaAnimation) return;
        var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
        var slide = new TranslateTransform();
        SettingsPanel.RenderTransform = slide;
        slide.BeginAnimation(TranslateTransform.XProperty, new System.Windows.Media.Animation.DoubleAnimation(16, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
        SettingsLayer.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease });
    }
    private void Scrim_Click(object sender, MouseButtonEventArgs e) => CloseSettings();
    private void CloseSettings()
    {
        SettingsLayer.Visibility = Visibility.Collapsed;
        Keyboard.ClearFocus();   // so Space goes back to start / pause
        Focus();
    }

    private void Look_Changed(object sender, RoutedEventArgs e) => ApplyLookAndPlacement();

    /// <summary>Dark, Light or Match Windows: repaints this window straight away and is remembered.</summary>
    private void Appearance_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _s.Appearance = ThemeManager.Normalise((string)((FrameworkElement)sender).Tag);
        ThemeManager.Apply(_s.Appearance);
        _s.Save();
    }
    private void Slider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e) => ApplyLookAndPlacement();
    private void Display_Changed(object sender, SelectionChangedEventArgs e) => ApplyLookAndPlacement();
    private void SelectAll(object sender, KeyboardFocusChangedEventArgs e) => ((TextBox)sender).SelectAll();

    private void Identify_Click(object sender, RoutedEventArgs e)
    {
        foreach (var d in _displays) IdentifyWindow.Flash(d);
    }

    // ───────────────────────── phone remote ─────────────────────────

    private void Remote_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _s.RemoteEnabled = RemoteCheck.IsChecked == true;
        _s.Save();
        if (_s.RemoteEnabled) StartRemote(); else StopRemote();
    }

    private void StartRemote()
    {
        StopRemote();
        if (string.IsNullOrEmpty(_s.RemotePin) || _s.RemotePin.Length < 8)
        {
            _s.RemotePin = System.Security.Cryptography.RandomNumberGenerator.GetInt32(10_000_000, 100_000_000).ToString();
            _s.Save();
        }
        try
        {
            _remote = new RemoteServer(_s.RemotePort, _s.RemotePin, () => _stateJson,
                (cmd, text) => Dispatcher.Invoke(() => RemoteCommand(cmd, text)));
            _remote.Start();
            var ips = RemoteServer.LocalAddresses();
            RemoteUrl.Text = ips.Count == 0
                ? "This PC is not on a network."
                : string.Join(Environment.NewLine, ips.Select(ip => $"http://{ip}:{_s.RemotePort}/?k={_s.RemotePin}"));
            RemoteUrl.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            RemoteUrl.Text = $"Could not start the phone remote: {ex.Message}";
            RemoteUrl.Visibility = Visibility.Visible;
        }
    }

    private void StopRemote()
    {
        _remote?.Dispose();
        _remote = null;
        RemoteUrl.Visibility = Visibility.Collapsed;
    }

    private void RemoteCommand(string cmd, string text)
    {
        switch (cmd)
        {
            case "toggle": ToggleStart(); break;
            case "reset": ResetTimer(); break;
            case "add60": _engine.Adjust(TimeSpan.FromMinutes(1)); break;
            case "sub60": _engine.Adjust(TimeSpan.FromMinutes(-1)); break;
            case "add300": _engine.Adjust(TimeSpan.FromMinutes(5)); break;
            case "hide": if (_output.IsVisible) HideOutput(); else ShowOutput(); break;
            case "msg": MessageInput.Text = text; SetMessage(text); break;
            case "clear": MessageInput.Text = ""; SetMessage(""); break;
        }
        Tick();
    }

    private void Shutdown()
    {
        ReadLookFromUi();
        _s.Save();
        _ui.Stop();
        StopRemote();
        Native.SetThreadExecutionState(Native.ES_CONTINUOUS);
        _output.Close();
    }
}
