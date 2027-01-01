using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace Undock.UI;

/// <summary>A small note by the clock that never takes the keyboard away from what you are doing.</summary>
public sealed class Toast : Window
{
    public Toast(string title, string text)
    {
        ShowActivated = false; ShowInTaskbar = false; Topmost = true; CanResize = false;
        SystemDecorations = SystemDecorations.None; Background = Brushes.Transparent;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        SizeToContent = SizeToContent.WidthAndHeight;
        var body = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 300 }; body.Classes.Add("dim");
        var panel = new Border { Margin = new(12), BorderThickness = new(1), Child = new StackPanel { Spacing = 4, Children = { new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, MaxWidth = 300, TextWrapping = TextWrapping.Wrap }, body } } };
        panel.Classes.Add("panel"); panel.Padding = new(18, 14);
        panel[!Border.BorderBrushProperty] = this.GetResourceObservable("Line").ToBinding();
        Content = panel;
        PointerPressed += (_, _) => Close();
        Opened += (_, _) =>
        {
            if ((Screens.Primary ?? Screens.All.FirstOrDefault()) is { } s)
            {
                var size = PixelSize.FromSize(ClientSize, s.Scaling);
                Position = new PixelPoint(s.WorkingArea.Right - size.Width, s.WorkingArea.Bottom - size.Height);
            }
            DispatcherTimer.RunOnce(Close, TimeSpan.FromSeconds(6));
        };
    }
}
