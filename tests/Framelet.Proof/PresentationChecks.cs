using Posyra.Framelet.Core;
using Posyra.Framelet.Services;
using SkiaSharp;

namespace Posyra.Framelet.Proof;

internal static class PresentationChecks
{
    public static void Run(Action<bool, string> check)
    {
        var settings = new FrameletSettings();
        var soft = FrameStyle.ForCapture(settings);
        using var source = PixelChecks.Pattern(580, 350);
        var pad = soft.EffectivePadding(source.Width, source.Height);
        check(soft is { Enabled: true, AutoPadding: true, Radius: 32, Shadow: 32, Backdrop: Backdrop.Transparent } && pad is > 18 and < 37,
            $"new screenshots have balanced transparent margins, soft shadows and rounded corners ({pad} px on 580 × 350)");
        check(soft.EffectivePadding(130, 90) < pad && soft.EffectivePadding(1920, 1080) > pad && soft.EffectivePadding(350, 580) == pad &&
            soft.EffectivePadding(580, 1160) == soft.EffectivePadding(580, 23_500) && soft.EffectivePadding(1, 1) == 1,
            "automatic margins adapt to crop size and orientation without inflating tall pages or tiny swatches");
        using var framed = soft.Render(source);
        var center = framed.Width / 2;
        var bottom = pad + source.Height;
        var alpha = framed.GetPixel(center, bottom + 1).Alpha;
        check(framed.Width == source.Width + 2 * pad && framed.Height == source.Height + 2 * pad &&
            framed.GetPixel(pad + 35, pad + 53) == source.GetPixel(35, 53) && framed.GetPixel(0, 0).Alpha == 0 &&
            framed.GetPixel(center, framed.Height - 1).Alpha == 0 && framed.GetPixel(0, framed.Height / 2).Alpha == 0 &&
            alpha is > 10 and < 128 && alpha > framed.GetPixel(center, pad - 2).Alpha &&
            alpha > framed.GetPixel(center, bottom + pad / 2).Alpha,
            $"a feathered shadow fades before the outside edge while the selected pixels stay 1:1 (lower alpha {alpha})");
        using (var clean = (soft with { Shadow = 0 }).Render(source))
            check(clean.GetPixel(center, bottom + 1).Alpha == 0 && clean.GetPixel(pad, pad).Alpha == 0 && clean.Width == framed.Width,
                "padding, corner transparency and dimensions survive disabling just the shadow");
        using (var transparent = Pixels.New(256, 256))
        {
            transparent.Erase(SKColors.Transparent);
            using var layered = soft.Render(transparent);
            check(layered.GetPixel(layered.Width / 2, layered.Height / 2).Alpha == 0, "the shadow does not darken fully transparent image interiors");
        }
        foreach (var format in Enum.GetValues<OutputFormat>())
        {
            using var image = Pixels.Decode(Pixels.Encode(framed, format));
            var corner = image.GetPixel(0, 0);
            check(format == OutputFormat.Jpeg ? corner.Alpha == 255 && corner.Red > 242 :
                corner.Alpha == 0 && image.GetPixel(center, bottom + 1).Alpha == alpha, $"{format} exports the real padded alpha or a flattened white background");
        }
        settings.HasCapturePadding = false;
        check(!settings.HasCaptureShadow && FrameStyle.ForCapture(settings) is { Enabled: true, Radius: 32, Shadow: 0, Padding: 0, AutoPadding: false },
            "disabling transparent margins also disables the shadow without losing rounding");
        settings.HasCaptureShadow = true;
        check(settings.HasCapturePadding && FrameStyle.ForCapture(settings) == soft, "turning shadows back on restores the required margin");
        settings.HasRoundedCorners = false;
        settings.AutoCapturePadding = false;
        settings.CapturePadding = 17;
        settings.CaptureShadow = 60;
        var square = FrameStyle.ForCapture(settings);
        using (var manual = square.Render(source))
            check(square.EffectiveRadius(580, 350) == 0 && manual.GetPixel(17, 17) == source.GetPixel(0, 0) &&
                manual.GetPixel(manual.Width / 2, 367).Alpha > alpha && manual.Width == 614, "square corners respect a manual margin and stronger shadow");
        var restored = new FrameletSettings();
        square.Remember(restored);
        check(!restored.HasFrame && FrameStyle.ForCapture(restored) == square, "transparent manual settings round-trip without enabling decorative backgrounds");
        (square with { Enabled = false }).Remember(restored);
        check(!restored.HasRoundedCorners && !restored.HasCaptureShadow && !restored.HasCapturePadding &&
            !FrameStyle.ForCapture(restored).Enabled, "remembering Original disables all capture effects");
        (soft with { Backdrop = Backdrop.Iris }).Remember(restored);
        check(restored is { AutoFramePadding: true, HasFrame: true, FrameShadow: 32 } && FrameStyle.ForCapture(restored).EffectivePadding(580, 350) == pad,
            "decorative frames can remember automatic sizing independently");
        restored.AutoFramePadding = false;
        restored.FramePadding = 0;
        var flat = restored.FrameShadow == 0;
        restored.FrameShadow = 22;
        check(flat && restored.AutoFramePadding && FrameStyle.ForCapture(restored).EffectivePadding(580, 350) > 0,
            "decorative shadow and margin settings obey the same dependency");
        check(soft.Size(200, Pixels.MaxEdge - 6) == new SKSizeI(206, Pixels.MaxEdge) && soft.Size(6000, 8000) == new SKSizeI(6000, 8000) &&
            soft.EffectivePadding(5990, 7990) == 5 && soft.EffectivePadding(200, Pixels.MaxEdge) == 0,
            "images close to the edge and area ceilings sacrifice only spare margin, never source pixels");
    }
}
