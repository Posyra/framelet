using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Svg.Skia;
using Avalonia.Threading;

namespace Posyra.Framelet.Ui;

/// <summary>The settings list, launch page and floating editor use the same resolution-independent artwork.</summary>
internal static class Brand
{
    private static SvgImage? _picture;
    private static readonly Dictionary<string, SvgImage> Artwork = [];

    public static Image Mark(double size)
    {
        Dispatcher.UIThread.VerifyAccess();
        if (_picture is null)
        {
            using var stream = typeof(FrameletMod).Assembly.GetManifestResourceStream("Posyra.Framelet.Icon.svg")
                ?? throw new InvalidOperationException("Missing Framelet icon resource.");
            _picture = new SvgImage { Source = SvgSource.LoadFromStream(stream) };
        }
        var image = new Image { Width = size, Height = size, Source = _picture, Stretch = Stretch.Uniform, IsHitTestVisible = false };
        AutomationProperties.SetAccessibilityView(image, AccessibilityView.Raw);
        return image;
    }

    public static Image Illustration(string name, double width)
    {
        Dispatcher.UIThread.VerifyAccess();
        if (!Artwork.TryGetValue(name, out var picture))
        {
            using var stream = typeof(FrameletMod).Assembly.GetManifestResourceStream($"Posyra.Framelet.Workspace.{name}.svg")
                ?? throw new InvalidOperationException("Missing workspace illustration.");
            picture = new SvgImage { Source = SvgSource.LoadFromStream(stream) };
            Artwork.Add(name, picture);
        }
        var image = new Image { Source = picture, Width = width, Height = width * 112 / 136, Stretch = Stretch.Uniform, IsHitTestVisible = false };
        AutomationProperties.SetAccessibilityView(image, AccessibilityView.Raw);
        return image;
    }

    public static void Release()
    {
        _picture?.Source?.Dispose();
        _picture = null;
        foreach (var svg in Artwork.Values) svg.Source?.Dispose();
        Artwork.Clear();
    }
}
