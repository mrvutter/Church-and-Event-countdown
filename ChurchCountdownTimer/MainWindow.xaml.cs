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
        ShowUntil(DateTime.TryParse(_s.UntilTime, CultureInfo.InvariantCulture, DateTimeStyles.NoCurrentDateDefault, out var at)
                  || DateTime.TryParse(_s.UntilTime, CultureInfo.CurrentCulture, DateTimeStyles.NoCurrentDateDefault, out at) ? at.TimeOfDay : new TimeSpan(10, 30, 0));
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

        // A clock time left from an earlier service means the next time the clock gets there.
        if (_engine.Mode == TimerMode.UntilTime && !_outputWanted && _engine.Remaining < TimeSpan.FromHours(-1)) ApplyUntilTarget();

        var st = BuildState();
        Preview.Render(st);
        if (_output.IsVisible) _output.View.Render(st);   // DisplayView skips frames where nothing changed

        const string Play = "\uE768", Pause = "\uE769", Tick = "\uE73E", Again = "\uE72C", Screen = "\uE7F4", Hide = "\uED1A";
        bool until = _engine.Mode == TimerMode.UntilTime, live = until ? _outputWanted : _engine.IsRunning, up = _engine.TimeUp;
        (StartIcon.Text, StartText.Text) =
            until && live && _untilWaiting && ReadUntil() is { } next ? (Tick, "CHANGE TO " + Clock(NextTime(next)))
            : up && !until && _durationWaiting && InputDuration() is { } wanted ? (Play, "START " + TimerEngine.Format(wanted, TimerMode.Countdown))
            : up && (live || !until) ? (Again, "NEW TIMER")
            : until ? (live ? (Tick, "ENDS AT " + Clock(_engine.Target)) : (Play, "START"))
            : live ? (Pause, "PAUSE") : (Play, _engine.Elapsed > TimeSpan.Zero ? "CONTINUE" : "START");
        // Amber while it is the thing to press next, calm once it is doing its job.
        bool calm = live && !up && !(until && _untilWaiting);
        bool asking = ClearAsking;
        ClearText.Text = asking ? "Press again" : "Clear";
        ClearButton.Background = B(asking ? "LiveSoft" : "Raised");
        ClearButton.Foreground = B(asking ? "LiveText" : "Text");
        ShowTimeHints();
        StartButton.Background = B(calm ? "Raised" : "Go");
        StartButton.Foreground = B(calm ? "Text" : "OnGo");
        StartKey.Foreground = calm ? B("Muted") : KeyOnAmber;
        ShowHideIcon.Text = _output.IsVisible ? Hide : Screen;
        ShowHideText.Text = _output.IsVisible ? "Take the timer off the projector" : "Put on projector without starting";
        ShowHideButton.Visibility = until && !_output.IsVisible ? Visibility.Collapsed : Visibility.Visible;   // START does just that for a clock time
        ShowHideButton.Background = B(_output.IsVisible ? "LiveSoft" : "Raised");
        ShowHideButton.Foreground = B(_output.IsVisible ? "LiveText" : "Text");
        PreviewFrame.BorderBrush = B(_output.IsVisible ? "Stop" : "LineStrong");
        PreviewHiddenBanner.Visibility = _output.IsVisible ? Visibility.Collapsed : Visibility.Visible;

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
            over = st.Over,
            go = StartText.Text,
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
        var overText = mode == TimerMode.CountUp ? "" : TimerEngine.FormatOver(rem);   // rem never goes below zero when the extra time is switched off
        bool dim = overText.Length > 0 && _s.FlashOvertime && blinkPhase;
        bool msgDim = FlashMessageCheck.IsChecked == true && _message.Length > 0
                      && (DateTime.Now - _messageAt).TotalSeconds < 5 && blinkPhase;

        return new DisplayState(text, color, overText, dim, _s.Label, _message, msgDim, _engine.Progress,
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

    /// <summary>The big button. Start, pause or continue; and once time is up, get ready for the next timer.</summary>
    private void ToggleStart(bool here = false)
    {
        if (_engine.Mode == TimerMode.UntilTime)
        {
            if (_outputWanted && _engine.TimeUp && !_untilWaiting) { ClearTimer(here); return; }
            if (ReadUntil() == null) { if (here) UntilHour.Focus(); return; }
            if (_untilWaiting || !_outputWanted && _engine.TimeUp) ApplyUntilTarget();
            ShowOutput();
            return;
        }
        if (_engine.TimeUp)
        {
            bool next = _durationWaiting && _engine.Mode == TimerMode.Countdown;   // the next time is typed already: clear and start in one press
            ClearTimer(here && !next);
            if (!next) return;
        }
        if (!_engine.IsRunning && _engine.Mode == TimerMode.Countdown && _engine.Duration == TimeSpan.Zero) { if (here) MinutesInput.Focus(); return; }
        if (!_engine.IsRunning && !_output.IsVisible) ShowOutput();
        _engine.Toggle();
    }

    /// <summary>Stops the timer and puts it back to the chosen time, ready for the next one. Pressed in this window, the
    /// cursor goes to the time, so the next one can be typed straight away.</summary>
    private void ClearTimer(bool here = false)
    {
        _clearAsked = default;
        _durationWaiting = false;
        if (_engine.Mode == TimerMode.Countdown)
        {
            _engine.Reset();
            _engine.SetDuration(InputDuration() ?? _engine.Duration);
            if (here) MinutesInput.Focus();
        }
        else if (_engine.Mode == TimerMode.UntilTime)
        {
            HideOutput();   // a clock time cannot stand still, so it comes off the projector until the next START
            ApplyUntilTarget();
            if (here) UntilHour.Focus();
        }
        else _engine.Reset();
    }

    private bool _durationWaiting;   // a new length is typed while a timer is running or over

    // A timer that is running in front of people is cleared only on a second press.
    private DateTime _clearAsked;
    private bool ClearAsking => DateTime.UtcNow - _clearAsked < TimeSpan.FromSeconds(3);

    private void AskClear()
    {
        bool live = !_engine.TimeUp && (_engine.IsRunning || _engine.Mode == TimerMode.UntilTime && _outputWanted);
        if (live && !ClearAsking) { _clearAsked = DateTime.UtcNow; return; }
        ClearTimer(here: true);
    }

    private void Adjust(int minutes)
    {
        _engine.Adjust(TimeSpan.FromMinutes(minutes));
        if (_engine.Mode == TimerMode.UntilTime) { ShowUntil(_engine.Target.TimeOfDay); RememberUntil(); }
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
            case Hk.Plus1: Adjust(1); break;
            case Hk.Minus1: Adjust(-1); break;
            case Hk.Plus5: Adjust(5); break;
            case Hk.Reset: ClearTimer(); break;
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
            (Hk.Reset,    "clear",            new[] { (cs, 0x74u, "Ctrl+Shift+F5"),  (ca, 0x52u, "Ctrl+Alt+R") }),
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
        if (HelpLayer.Visibility == Visibility.Visible)
        {
            if (e.Key == Key.Escape) { HelpLayer.Visibility = Visibility.Collapsed; e.Handled = true; }
            return;
        }
        if (e.Key is Key.Enter or Key.Space && (Keyboard.FocusedElement == MinutesInput || Keyboard.FocusedElement == SecondsInput
            || Keyboard.FocusedElement == UntilHour || Keyboard.FocusedElement == UntilMinute))
        {
            // The time is typed: Enter (or Space, as everywhere else) starts it. It never pauses one that is running.
            Keyboard.ClearFocus(); Focus();
            if (!_engine.IsRunning || _engine.TimeUp) ToggleStart(here: true);
            e.Handled = true;
            return;
        }
        if (Keyboard.FocusedElement is TextBox or ComboBox or ComboBoxItem or Slider) return;
        switch (e.Key)
        {
            case Key.Space: ToggleStart(here: true); break;
            case Key.Up: Adjust(1); break;
            case Key.Down: Adjust(-1); break;
            case Key.Right: Adjust(5); break;
            case Key.R: AskClear(); break;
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
        _durationWaiting = false;
        if (_engine.TimeUp) _engine.Reset();   // over: the next one waits for START
        _engine.SetDuration(d);
        MarkInput(MinutesInput, true); MarkInput(SecondsInput, true);
        _s.DurationSeconds = (int)d.TotalSeconds;
        _s.Save();
    }

    private void Duration_Changed(object sender, TextChangedEventArgs e)
    {
        if (_loading) return;
        var d = InputDuration();
        MarkInput((TextBox)sender, d != null);
        if (d == null) { _durationWaiting = false; return; }
        _s.DurationSeconds = (int)d.Value.TotalSeconds;
        // Never change a live timer under the speaker because someone is typing.
        // Time over is live too: people are watching it. What is typed then waits for the big button. A paused one is replaced.
        _durationWaiting = (_engine.IsRunning || _engine.TimeUp) && d.Value > TimeSpan.Zero;
        if (!_engine.IsRunning && !_engine.TimeUp) { _engine.Reset(); _engine.SetDuration(d.Value); }
        _s.Save();
    }

    private void Until_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        if (sender is RadioButton && Number(UntilHour) is 0 or (> 12 and <= 23))   // AM or PM chosen after "18": it is 6 now
        {
            _loading = true;
            UntilHour.Text = (Number(UntilHour) % 12 == 0 ? 12 : Number(UntilHour) % 12).ToString();
            _loading = false;
        }
        var at = ReadUntil();
        MarkInput(UntilHour, at != null || HourOk); MarkInput(UntilMinute, at != null || MinuteOk);
        if (at == null) { _untilWaiting = false; return; }
        if (at.Value.Hours != (Number(UntilHour) % 12) + (UntilPm.IsChecked == true ? 12 : 0))   // typed on the 24-hour clock
        {
            _loading = true;
            (at.Value.Hours >= 12 ? UntilPm : UntilAm).IsChecked = true;
            _loading = false;
        }
        // On the projector, a time being typed waits for the button: half of it must never flash up in front of people.
        if (_outputWanted) _untilWaiting = NextTime(at.Value) != _engine.Target;
        else ApplyUntilTarget();
    }

    private static void MarkInput(TextBox box, bool valid)
    {
        if (valid) box.ClearValue(BorderBrushProperty); else box.BorderBrush = B("Stop");
    }

    // ───────────────────────── end at a set time ─────────────────────────

    private bool _untilWaiting;        // a new time is typed while another one is on the projector
    private DateTime _quickFrom;       // the quick times were made for this quarter of an hour

    private static int Number(TextBox b) => int.TryParse(b.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : -1;
    private bool HourOk => Number(UntilHour) is >= 0 and <= 23;
    private bool MinuteOk => Number(UntilMinute) is >= 0 and <= 59;

    /// <summary>The time of day in the boxes. 18 means 6 in the evening whatever AM or PM says. Null while it is not a time.</summary>
    private TimeSpan? ReadUntil()
    {
        if (!HourOk || !MinuteOk) return null;
        int h = Number(UntilHour);
        if (h is > 0 and <= 12) h = h % 12 + (UntilPm.IsChecked == true ? 12 : 0);
        return new TimeSpan(h, Number(UntilMinute), 0);
    }

    private void ShowUntil(TimeSpan t)
    {
        bool was = _loading;
        _loading = true;
        UntilHour.Text = (t.Hours % 12 == 0 ? 12 : t.Hours % 12).ToString();
        UntilMinute.Text = t.Minutes.ToString("00");
        (t.Hours >= 12 ? UntilPm : UntilAm).IsChecked = true;
        MarkInput(UntilHour, true); MarkInput(UntilMinute, true);
        _untilWaiting = false;
        _loading = was;
    }

    /// <summary>The next moment the clock shows this time: today, or tomorrow when it has gone by.</summary>
    private static DateTime NextTime(TimeSpan t) => DateTime.Today + t is var at && at > DateTime.Now ? at : at.AddDays(1);

    private static string Clock(DateTime t) => t.ToString("h:mm tt", CultureInfo.InvariantCulture);

    private void ApplyUntilTarget()
    {
        if (ReadUntil() is not { } t) return;
        _untilWaiting = false;
        _engine.SetTarget(NextTime(t));
        RememberUntil();
    }

    private void RememberUntil()
    {
        _s.UntilTime = _engine.Target.ToString("HH:mm", CultureInfo.InvariantCulture);
        _s.Save();
    }

    /// <summary>Buttons for the next quarter hours and full hours, made again as the clock moves on.</summary>
    private void RefreshQuickTimes()
    {
        var now = DateTime.Now;
        var from = now.Date.AddMinutes(((int)now.TimeOfDay.TotalMinutes / 15 + 1) * 15);
        if (from == _quickFrom) return;
        _quickFrom = from;
        UntilQuick.Children.Clear();
        var hour = from.Date.AddHours(from.Hour);
        foreach (var at in Enumerable.Range(0, 4).Select(i => from.AddMinutes(15 * i)).Concat(new[] { hour.AddHours(2), hour.AddHours(3) }).Distinct())
        {
            var b = new Button { Content = Clock(at), Style = (Style)FindResource("Btn") };
            b.Click += (_, _) => { ShowUntil(at.TimeOfDay); ApplyUntilTarget(); };
            UntilQuick.Children.Add(b);
        }
    }

    private static string InWords(TimeSpan t)
    {
        int min = (int)Math.Ceiling(t.TotalMinutes), h = min / 60, m = min % 60;
        static string N(int n, string what) => $"{n} {what}{(n == 1 ? "" : "s")}";
        return h == 0 ? N(m, "minute") : m == 0 ? N(h, "hour") : $"{N(h, "hour")} {N(m, "minute")}";
    }

    /// <summary>The line under the time: what will happen, in plain words, and always true right now.</summary>
    private void ShowTimeHints()
    {
        if (_engine.Mode == TimerMode.Countdown)
        {
            RunningHint.Text = _engine.TimeUp ? _durationWaiting ? "Time is up. Press START for the next timer." : "Time is up. Choose the next time above, then press START."
                : _engine.IsRunning ? "The timer is running. A time you type waits until you press Clear. The quick buttons change it straight away."
                : _engine.Elapsed > TimeSpan.Zero ? "Paused. Press CONTINUE, or choose another time to replace it." : "";
            RunningHint.Visibility = RunningHint.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        if (_engine.Mode != TimerMode.UntilTime) return;
        RefreshQuickTimes();
        var now = DateTime.Now;
        if (ReadUntil() is not { } t) { UntilHint.Text = "Type the hour in the first box and the minutes in the second, like 10 and 30."; return; }
        if (_outputWanted && _engine.TimeUp && !_untilWaiting) { UntilHint.Text = $"It is {Clock(now)}. Time is up. Choose the next time above."; return; }
        var at = _untilWaiting || _engine.TimeUp ? NextTime(t) : _engine.Target;
        var text = $"It is {Clock(now)} now. The timer {(_outputWanted && !_untilWaiting ? $"shows {InWords(at - now)} and reaches" : $"will show {InWords(at - now)} and reach")} 00:00 at {Clock(at)}";
        if (at.Date == now.Date) text += ".";
        else
        {
            text += " tomorrow.";
            var other = at.AddHours(-12);   // 10:30 AM has gone by, but 10:30 PM has not
            if (other > now && other.Date == now.Date) text += $" For {Clock(other)} today, choose {(other.Hour >= 12 ? "PM" : "AM")}.";
        }
        UntilHint.Text = text;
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
        _durationWaiting = false;
        CountdownPanel.Visibility = mode == TimerMode.Countdown ? Visibility.Visible : Visibility.Collapsed;
        UntilPanel.Visibility = mode == TimerMode.UntilTime ? Visibility.Visible : Visibility.Collapsed;
        ModeHint.Text = mode switch
        {
            TimerMode.Countdown => "How long should it run? It counts down to 00:00.",
            TimerMode.UntilTime => "What time should it reach 00:00? For example, when the service starts.",
            _ => "Starts at 00:00 and counts up, like a stopwatch.",
        };
        if (mode == TimerMode.Countdown) _engine.SetDuration(InputDuration() ?? TimeSpan.FromSeconds(_s.DurationSeconds));
        if (mode == TimerMode.UntilTime) ApplyUntilTarget();
        _s.Save();
    }

    // ───────────────────────── event handlers ─────────────────────────

    private void Start_Click(object sender, RoutedEventArgs e) => ToggleStart(here: true);
    private void Clear_Click(object sender, RoutedEventArgs e) => AskClear();
    private void Minus1_Click(object sender, RoutedEventArgs e) => Adjust(-1);
    private void Plus1_Click(object sender, RoutedEventArgs e) => Adjust(1);
    private void Plus5_Click(object sender, RoutedEventArgs e) => Adjust(5);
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

    private void Help_Click(object sender, RoutedEventArgs e) => HelpLayer.Visibility = HelpLayer.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
    private void HelpScrim_Click(object sender, MouseButtonEventArgs e) => HelpLayer.Visibility = Visibility.Collapsed;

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
            case "reset": ClearTimer(); break;
            case "add60": Adjust(1); break;
            case "sub60": Adjust(-1); break;
            case "add300": Adjust(5); break;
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
