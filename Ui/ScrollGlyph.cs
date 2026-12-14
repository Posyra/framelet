using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Posyra.Framelet.Ui;

/// <summary>A long receipt inside capture corners with a downward continuation arrow.</summary>
internal sealed partial class Kit
{
    public Control ScrollGlyph(double size, IBrush? color = null)
    {
        var line = color ?? Ink;
        var layers = new Panel { Width = 24, Height = 24 };
        void Stroke(string path, IBrush brush, double thickness) => layers.Children.Add(new Avalonia.Controls.Shapes.Path
        {
            Data = StreamGeometry.Parse(path), Stroke = brush, StrokeThickness = thickness,
            StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round, Stretch = Stretch.None
        });
        Stroke("M2 7V4Q2 2 4 2H8 M16 2H20Q22 2 22 4V7 M2 17V20Q2 22 4 22H8", line, 1.95);
        Stroke("M15.5 9V6H6.5V18H11 M9.5 10H12.5 M9.5 14H11", line, 1.8);
        Stroke("M18 11V21.5 M14.25 17.8L18 21.5L21.75 17.8", Accent, 2.35);
        var icon = new Viewbox { Child = layers, Width = size, Height = size, Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, IsHitTestVisible = false };
        AutomationProperties.SetAccessibilityView(icon, AccessibilityView.Raw);
        return icon;
    }
}
