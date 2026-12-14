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

    public static void Release()
    {
        _picture?.Source?.Dispose();
        _picture = null;
    }
}
