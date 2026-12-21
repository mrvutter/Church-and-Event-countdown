using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ChurchCountdownTimer;

/// <summary>Test mode: the control window and every kind of control in both themes, plus the title bar.</summary>
public partial class MainWindow
{
    private async Task ThemeSnapshotsAsync(string dir, List<string> log)
    {
        void Is(string what, object got, object want) => log.Add($"{(Equals(got, want) ? "PASS" : "FAIL")}  {what}: {got}" + (Equals(got, want) ? "" : $" (expected {want})"));
        static void Click(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        async Task Shot(double w, double h, string name) { Width = w; Height = h; await Task.Delay(300); Save(Path.Combine(dir, name)); }
        var projectorLookBefore = ((SolidColorBrush)Preview.Panel.Background).Color;

        foreach (var (radio, name) in new[] { (ThemeDark, "dark"), (ThemeLight, "light") })
        {
            if (SettingsLayer.Visibility == Visibility.Visible) CloseSettings();
            radio.IsChecked = true;
            await Task.Delay(200);
            Is($"{name}: the switch sets the theme", ThemeManager.IsLight, name == "light");
            Is($"{name}: the window repaints at once", ((SolidColorBrush)Background).Color, (Color)ColorConverter.ConvertFromString(name == "light" ? "#F5F5F5" : "#141414"));
            Is($"{name}: the choice is kept in the settings", _s.Appearance, name == "light" ? "Light" : "Dark");

            ModeCountdown.IsChecked = true;
            Click(PresetPanel.Children.OfType<Button>().First(b => (string)b.Content == "10 min"));
            await Shot(1160, 720, $"theme-{name}-idle.png");
            Click(StartButton); await Task.Delay(150);
            MessageInput.Text = "Please wrap up"; SetMessage(MessageInput.Text);
            Click(ShowHideButton); await Task.Delay(100);     // test mode: the projector window is never really shown
            await Shot(1160, 720, $"theme-{name}-running.png");
            Click(StartButton);
            MinutesInput.Text = "x";
            Click(SettingsButton); SettingsScroll.ScrollToHome();
            await Shot(1160, 720, $"theme-{name}-settings.png");
            SettingsScroll.ScrollToEnd();
            await Shot(1160, 720, $"theme-{name}-settings-end.png");
            CloseSettings();
            MinutesInput.Text = "7";

            await Gallery(Path.Combine(dir, $"theme-{name}-controls.png"));
            await DropDown(Path.Combine(dir, $"theme-{name}-dropdown.png"));
            await TitleBar(Path.Combine(dir, $"theme-{name}-titlebar.png"));
        }

        // No duplicates and no leaks: repeated applies do nothing, switching back and forth makes no new colour sets,
        // and the window listens to the theme event exactly once.
        var merged = Application.Current.Resources.MergedDictionaries;
        int countBefore = merged.Count, fired = 0;
        void Count() => fired++;
        ThemeManager.Changed += Count;
        ThemeManager.Apply(ThemeManager.Light); ThemeManager.Apply(ThemeManager.Light); ThemeManager.Apply(ThemeManager.Light);
        var light1 = merged.First(d => d.Contains("C.TitleBar"));
        ThemeManager.Apply(ThemeManager.Dark);
        var dark1 = merged.First(d => d.Contains("C.TitleBar"));
        ThemeManager.Apply(ThemeManager.Light);
        var light2 = merged.First(d => d.Contains("C.TitleBar"));
        ThemeManager.Apply(ThemeManager.Dark);
        Is("the same choice applied again repaints nothing", fired, 3);
        Is("switching back and forth reuses the same light colours", ReferenceEquals(light1, light2), true);
        Is("switching back and forth reuses the same dark colours", ReferenceEquals(merged.First(d => d.Contains("C.TitleBar")), dark1), true);
        Is("only one colour set is ever loaded at a time", merged.Count, countBefore);
        ThemeManager.Changed -= Count;
        Is("the window listens to theme changes once", ThemeManager.ListenerCount, 1);
        await Task.Run(() => ThemeManager.Apply(ThemeManager.Light));   // from another thread: handed to the UI thread
        await Task.Delay(100);
        Is("a theme change from another thread lands safely", ThemeManager.IsLight, true);
        ThemeManager.Apply(ThemeManager.Dark);
        ThemeSystem.IsChecked = true; await Task.Delay(100);
        Is("Match Windows follows Windows' own setting", ThemeManager.IsLight, ThemeManager.WindowsUsesLightApps());
        Is("projector look unchanged by the theme", ((SolidColorBrush)Preview.Panel.Background).Color, projectorLookBefore);
        ThemeDark.IsChecked = true;
    }

    /// <summary>One of each control, in its normal, hover, pressed and switched-off looks. Hover and pressed are drawn by
    /// turning on the same template parts the mouse would (the pictures are drawn off-screen, so there is no real mouse).</summary>
    private async Task Gallery(string path)
    {
        Style S(string key) => (Style)FindResource(key);
        T Named<T>(Control c, string part) where T : class { c.ApplyTemplate(); return (T)c.Template.FindName(part, c); }
        TextBlock Caption(string t) => new() { Text = t, Style = (Style)FindResource("Hint"), Width = 120, VerticalAlignment = VerticalAlignment.Center };
        StackPanel Row(string label, params UIElement[] items)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
            p.Children.Add(Caption(label));
            foreach (var i in items) { if (i is FrameworkElement f && f.Margin == default) f.Margin = new Thickness(0, 0, 10, 0); p.Children.Add(i); }
            return p;
        }
        Button Btn(string style, string text, string state)
        {
            var b = new Button { Content = text, Width = 120 };
            if (style != "") b.Style = S(style);   // "" = the plain button style every button starts from
            if (state == "off") b.IsEnabled = false;
            b.Tag = state;
            return b;
        }
        var buttons = new List<Button>();
        UIElement[] States(string style) { var l = new[] { Btn(style, "Normal", ""), Btn(style, "Hover", "hover"), Btn(style, "Pressed", "press"), Btn(style, "Off", "off") }; buttons.AddRange(l); return l; }

        var tbNormal = new TextBox { Text = "Service begins in", Width = 180 };
        var tbFocus = new TextBox { Text = "Focused", Width = 120 };
        var tbBad = new TextBox { Text = "x", Width = 80 };
        var tbEmpty = new TextBox { Width = 80 };
        var combo = new ComboBox { Width = 200, ItemsSource = new[] { "Screen 2 (1920 x 1080)" }, SelectedIndex = 0 };
        var comboHover = new ComboBox { Width = 200, ItemsSource = new[] { "Bottom right" }, SelectedIndex = 0 };
        var thumbHover = new Slider { Width = 160, Minimum = 0, Maximum = 100, Value = 60 };
        var scroll = new ScrollViewer { Height = 70, Width = 200, VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
            Content = new TextBlock { Text = string.Join("\n", Enumerable.Range(1, 12).Select(i => $"Line {i}")) } };
        var seg = new Border { Style = S("SegmentTrack"), Child = new StackPanel { Orientation = Orientation.Horizontal, Children =
        {
            new RadioButton { Style = S("Segment"), Content = "Dark", GroupName = "g1", IsChecked = true },
            new RadioButton { Style = S("Segment"), Content = "Light", GroupName = "g1" },
            new RadioButton { Style = S("Segment"), Content = "Match Windows", GroupName = "g1" },
        } } };

        var panel = new StackPanel { Margin = new Thickness(24) };
        panel.Children.Add(Row("Button", States("")));
        panel.Children.Add(Row("Quiet button", States("Quiet")));
        panel.Children.Add(Row("Send button", States("Primary")));
        panel.Children.Add(Row("Icon / text button", States("Ghost")));
        var live = new Button { Style = (Style)Resources["Act"], Width = 300, Content = "Take the timer off the projector", Margin = new Thickness(0, 0, 10, 0) };
        live.SetResourceReference(BackgroundProperty, "B.LiveSoft"); live.SetResourceReference(ForegroundProperty, "B.LiveText");
        var go = new Button { Style = S("Big"), Width = 160, Content = "START" };
        go.SetResourceReference(BackgroundProperty, "B.Go"); go.SetResourceReference(ForegroundProperty, "B.OnGo");
        var badge = new Border { CornerRadius = new CornerRadius(8), Height = 28, Padding = new Thickness(10, 0, 10, 0), Child = new TextBlock { Text = "On the projector (Screen 2)", FontSize = 13, FontWeight = FontWeights.Medium, VerticalAlignment = VerticalAlignment.Center } };
        badge.SetResourceReference(Border.BackgroundProperty, "B.LiveSoft"); ((TextBlock)badge.Child).SetResourceReference(TextBlock.ForegroundProperty, "B.LiveText");
        var warn = new TextBlock { Text = "Ctrl+Shift+F10 is taken by another program", VerticalAlignment = VerticalAlignment.Center };
        warn.SetResourceReference(TextBlock.ForegroundProperty, "B.Warn");
        panel.Children.Add(Row("Main actions", go, live, badge));
        panel.Children.Add(Row("Warning text", warn));
        panel.Children.Add(Row("Text box", tbNormal, tbFocus, tbBad, tbEmpty));
        panel.Children.Add(Row("Combo box", combo, comboHover));
        panel.Children.Add(Row("Check box", new CheckBox { Content = "Off" }, new CheckBox { Content = "On", IsChecked = true }, new CheckBox { Content = "Off, disabled", IsEnabled = false }));
        panel.Children.Add(Row("Radio", new RadioButton { Content = "Fill the whole screen", GroupName = "r" }, new RadioButton { Content = "Small timer", GroupName = "r", IsChecked = true }));
        panel.Children.Add(Row("Switch", new CheckBox { Style = S("Switch"), Content = "Off" }, new CheckBox { Style = S("Switch"), Content = "On", IsChecked = true }, new CheckBox { Style = S("Switch"), Content = "On, disabled", IsChecked = true, IsEnabled = false }));
        panel.Children.Add(Row("Slider", new Slider { Width = 160, Minimum = 0, Maximum = 100, Value = 25 }, thumbHover));
        panel.Children.Add(Row("Tabs", seg));
        panel.Children.Add(Row("Scroll bar", scroll, new Label { Style = S("Key"), Content = "Space" }));
        var root = new Border { Child = panel };
        root.SetResourceReference(Border.BackgroundProperty, "B.Card");
        root.SetResourceReference(TextElement.ForegroundProperty, "B.Text");
        root.SetResourceReference(TextElement.FontFamilyProperty, "F.Text");
        TextElement.SetFontSize(root, 14);

        root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        root.Arrange(new Rect(root.DesiredSize));
        root.UpdateLayout();

        foreach (var b in buttons)
        {
            switch (b.Tag as string)
            {
                case "hover":
                    Named<Border>(b, "Wash").Opacity = 1;
                    if (b.Style == S("Primary")) b.SetResourceReference(BackgroundProperty, "B.LightHover");
                    if (b.Style == S("Ghost")) b.SetResourceReference(ForegroundProperty, "B.Text");
                    break;
                case "press":
                    Named<Border>(b, "Press").Visibility = Visibility.Visible;
                    Named<Grid>(b, "Root").RenderTransform = new ScaleTransform(0.97, 0.97);
                    break;
            }
        }
        tbFocus.ApplyTemplate(); Named<Border>(tbFocus, "B").SetResourceReference(Border.BorderBrushProperty, "B.Muted");
        tbBad.SetResourceReference(BorderBrushProperty, "B.Stop");
        var toggle = (ToggleButton)VisualTreeHelper.GetChild(VisualTreeHelper.GetChild(comboHover, 0), 0);
        toggle.ApplyTemplate();
        var face = (Border)toggle.Template.FindName("B", toggle);
        face.SetResourceReference(Border.BackgroundProperty, "B.FieldHover"); face.SetResourceReference(Border.BorderBrushProperty, "B.LineStrong");
        thumbHover.ApplyTemplate();
        var track = (Track)thumbHover.Template.FindName("PART_Track", thumbHover);
        track.Thumb.ApplyTemplate(); ((System.Windows.Shapes.Ellipse)track.Thumb.Template.FindName("E", track.Thumb)).StrokeThickness = 2;
        root.UpdateLayout();
        await Task.Delay(50);
        Png(root, (int)root.ActualWidth, (int)root.ActualHeight, 1, path);
    }

    /// <summary>The open list of a combo box, with the chosen row filled. Drawn from the real drop-down.</summary>
    private async Task DropDown(string path)
    {
        PositionCombo.IsDropDownOpen = true;
        await Task.Delay(400);
        var popup = (Popup)PositionCombo.Template.FindName("PART_Popup", PositionCombo);
        if (popup.Child is FrameworkElement child)
        {
            child.UpdateLayout();
            // Draw it over the settings card colour, as it appears in the drawer.
            var rtb = new RenderTargetBitmap((int)child.ActualWidth + 32, (int)child.ActualHeight + 32, 96, 96, PixelFormats.Pbgra32);
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle((Brush)FindResource("B.Card"), null, new Rect(0, 0, rtb.PixelWidth, rtb.PixelHeight));
                dc.DrawRectangle(new VisualBrush(child), null, new Rect(16, 16, child.ActualWidth, child.ActualHeight));
            }
            rtb.Render(dv);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rtb));
            using var fs = File.Create(path); enc.Save(fs);
        }
        PositionCombo.IsDropDownOpen = false;
    }

    /// <summary>The real window frame with its title bar, drawn by Windows itself (PrintWindow), so the picture holds only
    /// this test window and never anything else on the screen. With --frame the test window comes on screen for about a
    /// second (it is never the installed program, and it saves nothing), because Windows only draws the frame there.</summary>
    private async Task TitleBar(string path)
    {
        if (!App.ShowFrame) return;
        var (l, t, w, h) = (Left, Top, Width, Height);
        Left = 60; Top = 60; Width = 900; Height = 200;
        await Task.Delay(800);
        var hwnd = new WindowInteropHelper(this).Handle;
        if (GetWindowRect(hwnd, out var r))
        {
            int cw = r.Right - r.Left, ch = Math.Min(r.Bottom - r.Top, 120);
            IntPtr screen = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(screen), bmp = CreateCompatibleBitmap(screen, cw, r.Bottom - r.Top);
            var old = SelectObject(mem, bmp);
            PrintWindow(hwnd, mem, 2);   // PW_RENDERFULLCONTENT
            SelectObject(mem, old);
            var src = Imaging.CreateBitmapSourceFromHBitmap(bmp, IntPtr.Zero, new Int32Rect(0, 0, cw, ch), BitmapSizeOptions.FromEmptyOptions());
            DeleteObject(bmp); DeleteDC(mem); ReleaseDC(IntPtr.Zero, screen);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(src));
            using var fs = File.Create(path); enc.Save(fs);
        }
        (Left, Top, Width, Height) = (l, t, w, h);
        await Task.Delay(100);
    }

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr hwnd, IntPtr dc, int flags);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
}
