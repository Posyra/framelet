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

    // Only publish the six synthetic controls. Diagnostic renders can include test-host chrome.
    public static void PublishExamples(string output)
    {
        var destination = Directory.CreateDirectory("docs/images").FullName;
        string[] scenes = ["home", "select", "editor", "ask", "pin", "clipboard"];
        var files = scenes.SelectMany(scene => new[] { scene + ".png", scene + ".zh-Hans.png" }).ToArray();
        foreach (var file in files)
            if (new FileInfo(Path.Combine(output, file)).Length < 10000) throw new InvalidDataException(file);
        foreach (var file in files) File.Copy(Path.Combine(output, file), Path.Combine(destination, file), true);
        var supplemental = Directory.CreateDirectory("docs/examples").FullName;
        string[] extras = ["hover", "look", "frame", "detailed", "favorites", "ask-menu", "ask-empty", "ask-tab", "assistants", "seam", "margins", "scroll", "scroll-small", "scroll-reader", "scroll-overview"];
        foreach (var name in extras)
        foreach (var locale in new[] { "", ".zh-Hans" })
        {
            var file = name + locale + ".png";
            if (new FileInfo(Path.Combine(output, file)).Length < 10000) throw new InvalidDataException(file);
            File.Copy(Path.Combine(output, file), Path.Combine(supplemental, file), true);
        }
        Console.WriteLine($"Refreshed {files.Length} gallery screenshots and {extras.Length * 2} supplementary examples.");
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
