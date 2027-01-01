using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Undock.Core;

namespace Undock.UI;

/// <summary>Draws the screens to scale, where they sit next to each other.</summary>
sealed class ScreenMap : Control
{
    readonly IReadOnlyList<ScreenMode> screens; readonly bool labels;
    public ScreenMap(IReadOnlyList<ScreenMode> screens, bool labels) { this.screens = screens; this.labels = labels; }

    public override void Render(DrawingContext c)
    {
        if (screens.Count == 0) return;
        double l = screens.Min(s => s.X), t = screens.Min(s => s.Y), r = screens.Max(s => s.X + s.Width), b = screens.Max(s => s.Y + s.Height);
        double k = Math.Min((Bounds.Width - 4) / (r - l), (Bounds.Height - 4) / (b - t));
        double ox = (Bounds.Width - (r - l) * k) / 2, oy = (Bounds.Height - (b - t) * k) / 2;
        double gap = labels ? 3 : 1.5;
        foreach (var s in screens)
        {
            var box = new Rect(ox + (s.X - l) * k, oy + (s.Y - t) * k, s.Width * k, s.Height * k).Deflate(gap);
            var fill = new SolidColorBrush(Color.Parse(s.Primary ? "#254638" : "#2F3439"));
            var pen = new Pen(new SolidColorBrush(Color.Parse(s.Primary ? "#5ED6A0" : "#6B737B")), labels ? 2 : 1.5);
            c.DrawRectangle(fill, pen, box, labels ? 8 : 3, labels ? 8 : 3);
            if (!labels) continue;
            var text = new FormattedText(s.Internal ? "Laptop" : s.Name, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(TextElementFont()), 13, new SolidColorBrush(Color.Parse("#EEF0F2"))) { MaxTextWidth = Math.Max(20, box.Width - 12), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
            c.DrawText(text, new Point(box.X + (box.Width - text.Width) / 2, box.Y + (box.Height - text.Height) / 2));
        }
    }
    FontFamily TextElementFont() => GetValue(Avalonia.Controls.Documents.TextElement.FontFamilyProperty);
}
