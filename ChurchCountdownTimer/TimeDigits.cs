using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace ChurchCountdownTimer;

/// <summary>The big time. Every digit has a place of the same width, so nothing moves sideways as the seconds change,
/// and the 1 keeps its plain shape (fonts put a foot under it when they space digits evenly themselves).</summary>
public sealed class TimeDigits : StackPanel
{
    private string _text = "";

    public TimeDigits() => Orientation = Orientation.Horizontal;

    public FontFamily FontFamily { get => TextElement.GetFontFamily(this); set => TextElement.SetFontFamily(this, value); }
    public FontWeight FontWeight { get => TextElement.GetFontWeight(this); set => TextElement.SetFontWeight(this, value); }
    public double FontSize { get => TextElement.GetFontSize(this); set => TextElement.SetFontSize(this, value); }
    public Brush Foreground { get => TextElement.GetForeground(this); set => TextElement.SetForeground(this, value); }

    public string Text
    {
        get => _text;
        set
        {
            if (_text == value) return;
            _text = value;
            while (Children.Count > value.Length) Children.RemoveAt(Children.Count - 1);
            while (Children.Count < value.Length) Children.Add(new TextBlock { TextAlignment = TextAlignment.Center });
            for (int i = 0; i < value.Length; i++)
            {
                var t = (TextBlock)Children[i];
                var c = value[i].ToString();
                if (t.Text == c) continue;
                t.Text = c;
                bool digit = char.IsDigit(value[i]);
                t.Width = digit ? FontSize * 0.7 : double.NaN;
                t.Margin = digit ? new Thickness(FontSize * -0.025, 0, FontSize * -0.025, 0) : default;
                // The font sets the colon and minus for small letters; lift them to the middle of the digits.
                double lift = value[i] == ':' ? 0.09 : value[i] is '-' or '−' or '–' ? 0.03 : 0;
                t.RenderTransform = lift > 0 ? new TranslateTransform(0, -FontSize * lift) : Transform.Identity;
            }
        }
    }
}
