using Posyra.Framelet.Services;
using SkiaSharp;

namespace Posyra.Framelet.Core;

/// <summary>Non-destructive presentation settings. A frame is composed only after crop and redaction.</summary>
internal readonly record struct FrameStyle(bool Enabled, Backdrop Backdrop, int Padding, int Radius, int Shadow, SKColor Color)
{
    public static FrameStyle From(FrameletSettings settings) => new(settings.HasFrame, settings.Backdrop, settings.FramePadding,
        settings.FrameRadius, settings.FrameShadow, Clip.TryColor(settings.FrameColor, out var color) ? color : SKColor.Parse("#D9E9EE"));

    public static FrameStyle ForCapture(FrameletSettings settings)
    {
        var presentation = From(settings);
        if (settings.HasFrame) return presentation;
        return presentation with { Enabled = settings.HasRoundedCorners && settings.CaptureRadius > 0,
            Backdrop = Backdrop.Transparent, Padding = 0, Shadow = 0, Radius = settings.CaptureRadius };
    }

    public float EffectiveRadius(int width, int height) => Enabled
        ? Math.Min(Math.Clamp(Radius, 0, 160), Math.Min(width, height) * .5f) : 0;

    public void Remember(FrameletSettings settings)
    {
        if (!Enabled || Backdrop == Backdrop.Transparent && Padding == 0)
        {
            settings.HasFrame = false;
            settings.HasRoundedCorners = Enabled && Radius > 0;
            if (Enabled) settings.CaptureRadius = Radius;
            return;
        }
        settings.HasFrame = true;
        settings.Backdrop = Backdrop;
        settings.FramePadding = Padding;
        settings.FrameRadius = Radius;
        settings.FrameShadow = Shadow;
        settings.FrameColor = Pixels.Hex(Color);
    }

    public SKSizeI Size(int width, int height)
    {
        var border = Enabled ? Math.Clamp(Padding, 0, 240) * 2 : 0;
        return new(width + border, height + border);
    }

    public (SKColor Start, SKColor End) Colors => Backdrop switch
    {
        Backdrop.Transparent => (SKColors.Transparent, SKColors.Transparent),
        Backdrop.Iris => (SKColor.Parse("#9BBAFF"), SKColor.Parse("#F7CAE6")),
        Backdrop.Sunset => (SKColor.Parse("#FFF1AA"), SKColor.Parse("#F68170")),
        Backdrop.Midnight => (SKColor.Parse("#244455"), SKColor.Parse("#081320")),
        Backdrop.Paper => (SKColor.Parse("#FFFCF3"), SKColor.Parse("#F1EBDD")),
        Backdrop.Solid => (Color.WithAlpha(255), Color.WithAlpha(255)),
        Backdrop.Mist => (SKColor.Parse("#D9F8FC"), SKColor.Parse("#B3C7F6")),
        Backdrop.Blossom => (SKColor.Parse("#FFE9DB"), SKColor.Parse("#F2B6CE")),
        _ => (SKColor.Parse("#C6F7E0"), SKColor.Parse("#65BFD7"))
    };

    public SKBitmap Render(SKBitmap input)
    {
        var size = Size(input.Width, input.Height);
        var result = Pixels.New(size.Width, size.Height);
        try
        {
            using (var canvas = new SKCanvas(result))
            using (var image = SKImage.FromBitmap(input))
            {
                canvas.Clear(SKColors.Transparent);
                Draw(canvas, image, input.Width, input.Height, false);
            }
            result.SetImmutable();
            return result;
        }
        catch { result.Dispose(); throw; }
    }

    public void Draw(SKCanvas canvas, SKImage image, int width, int height, bool preview)
    {
        using var state = new SKAutoCanvasRestore(canvas);
        var size = Size(width, height);
        var inset = (size.Width - width) / 2;
        var picture = SKRect.Create(inset, inset, width, height);
        if (Enabled)
        {
            var (start, end) = Colors;
            if (start.Alpha != 0)
            {
                using var gradient = SKShader.CreateLinearGradient(new(0, 0), new(size.Width, size.Height), [start, end], SKShaderTileMode.Clamp);
                using var surface = new SKPaint { Shader = gradient, IsDither = true };
                canvas.DrawRect(SKRect.Create(size.Width, size.Height), surface);
            }
            var radius = EffectiveRadius(width, height);
            if (Shadow > 0 && inset > 0)
            {
                var sigma = Math.Min(inset * .29f, Math.Min(48, Math.Max(2, height * .045f)));
                using var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, sigma, true);
                using var shadow = new SKPaint { Color = new SKColor(6, 21, 39, (byte)(Math.Clamp(Shadow, 0, 100) * 2.4)),
                    IsAntialias = true, MaskFilter = blur };
                var offset = picture;
                offset.Offset(0, sigma * .58f);
                canvas.DrawRoundRect(offset, radius, radius, shadow);
            }
            if (radius > 0)
            {
                using var corners = new SKRoundRect(picture, radius);
                canvas.ClipRoundRect(corners, SKClipOperation.Intersect, true);
            }
        }
        canvas.DrawImage(image, picture, preview ? Pixels.Smooth : Pixels.Sharp);
    }
}
