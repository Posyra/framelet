using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Posyra.Framelet.Ui;

namespace Posyra.Framelet.Proof;

internal static class Renders
{
    public static void Save(Control control, string output, string file, double scale = 1)
    {
        var size = control.Bounds.Size;
        var pixels = PixelSize.FromSize(size, scale);
        using var bitmap = new RenderTargetBitmap(pixels, new Vector(96 * scale, 96 * scale));
        bitmap.Render(control);
        bitmap.Save(Path.Combine(output, file + ".png"), PngBitmapEncoderOptions.Default);
    }

    public static void Icon(string output, Action<bool, string> check)
    {
        var icon = Brand.Mark(256);
        icon.Measure(new Size(256, 256));
        icon.Arrange(new Rect(0, 0, 256, 256));
        Save(icon, output, "icon", 2);
        check(new FileInfo(Path.Combine(output, "icon.png")).Length > 9000, "mod icon renders from embedded SVG");
        Brand.Release();
    }
}
