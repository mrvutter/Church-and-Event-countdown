using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ChurchCountdownTimer;

public sealed record DisplayState(
    string Time, Color TimeColor, string Over, bool OverDim, string Label, string Message, bool MessageDim, double Progress, string Clock);

public partial class DisplayView : UserControl
{
    private DisplayState? _last;
    private readonly Dictionary<Color, SolidColorBrush> _brushes = new();

    public DisplayView() => InitializeComponent();

    /// <summary>Draw the next state even if it looks identical (after the window was hidden or restyled).</summary>
    public void ForceNextRender() => _last = null;

    private SolidColorBrush BrushFor(Color c)
    {
        if (!_brushes.TryGetValue(c, out var b)) { b = new SolidColorBrush(c); b.Freeze(); _brushes[c] = b; }
        return b;
    }

    public static Color ParseColor(string hex, Color fallback)
    {
        try { return (Color)ColorConverter.ConvertFromString(hex); }
        catch { return fallback; }
    }

    public void ApplyLook(Settings s, bool overlay)
    {
        var bg = ParseColor(s.BackgroundColor, Colors.Black);
        var text = ParseColor(s.TextColor, Colors.White);
        if (overlay)
        {
            Outer.Background = Brushes.Transparent;
            byte a = (byte)Math.Clamp(s.OverlayOpacity * 255 / 100, 0, 255);
            Panel.Background = new SolidColorBrush(Color.FromArgb(a, bg.R, bg.G, bg.B));
            Panel.CornerRadius = new CornerRadius(70);
        }
        else
        {
            Outer.Background = new SolidColorBrush(bg);
            Panel.Background = new SolidColorBrush(bg);
            Panel.CornerRadius = new CornerRadius(0);
        }
        LabelText.Foreground = new SolidColorBrush(text);
        ClockText.Foreground = new SolidColorBrush(text);
        _last = null;
        ProgressHost.Visibility = s.ShowProgressBar ? Visibility.Visible : Visibility.Collapsed;
        ClockText.Visibility = s.ShowClock ? Visibility.Visible : Visibility.Collapsed;
    }

    public void Render(DisplayState st)
    {
        // Progress in steps of 0.1% is smooth to the eye; redrawing only on change keeps the
        // projector window from being repainted ten times a second for nothing.
        st = st with { Progress = Math.Round(st.Progress, 3) };
        bool laidOut = ProgressHost.Visibility != Visibility.Visible || ProgressHost.ActualWidth > 0;
        if (st == _last && laidOut) return;
        _last = st;
        if (TimeText.Text != st.Time) TimeText.Text = st.Time;
        var brush = BrushFor(st.TimeColor);
        TimeText.Foreground = brush;
        OverText.Text = st.Over;
        OverText.Foreground = brush;
        OverText.Opacity = st.OverDim ? 0.25 : 1.0;

        LabelText.Text = st.Label;
        LabelText.Visibility = string.IsNullOrWhiteSpace(st.Label) ? Visibility.Collapsed : Visibility.Visible;

        MessageText.Text = st.Message;
        MessageBand.Visibility = string.IsNullOrWhiteSpace(st.Message) ? Visibility.Collapsed : Visibility.Visible;
        MessageBand.Opacity = st.MessageDim ? 0.35 : 1.0;

        ProgressFill.Background = brush;
        ProgressFill.Width = Math.Max(0, ProgressHost.ActualWidth * st.Progress);

        ClockText.Text = st.Clock;
    }
}
