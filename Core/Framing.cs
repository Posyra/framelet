using Posyra.Framelet.Services;
using SkiaSharp;

namespace Posyra.Framelet.Core;

/// <summary>Non-destructive presentation settings. A frame is composed only after crop and redaction.</summary>
internal readonly record struct FrameStyle(bool Enabled, Backdrop Backdrop, int Padding, int Radius, int Shadow,
    SKColor Color, bool AutoPadding = false)
{
    public static FrameStyle From(FrameletSettings settings) => new(settings.HasFrame, settings.Backdrop, settings.FramePadding,
        settings.FrameRadius, settings.FrameShadow, Clip.TryColor(settings.FrameColor, out var color) ? color : SKColor.Parse("#D9E9EE"),
        settings.AutoFramePadding);

    public static FrameStyle ForCapture(FrameletSettings settings)
    {
        var presentation = From(settings);
        if (settings.HasFrame) return presentation;
        var radius = settings.HasRoundedCorners ? settings.CaptureRadius : 0;
        var padded = settings.HasCapturePadding;
        return presentation with
        {
            Enabled = padded || radius > 0, Backdrop = Backdrop.Transparent, Radius = radius,
            AutoPadding = padded && settings.AutoCapturePadding, Padding = padded ? settings.CapturePadding : 0,
            Shadow = padded && settings.HasCaptureShadow ? settings.CaptureShadow : 0
        };
    }

    public float EffectiveRadius(int width, int height) => Enabled
        ? Math.Min(Math.Clamp(Radius, 0, 160), Math.Min(width, height) * .5f) : 0;

    // Use the geometric mean, capped at a 2:1 aspect ratio. A ten-page scroll should
    // have the same side margins as a two-page scroll at the same viewport width.
    public static int SuggestedPadding(int width, int height)
    {
        var shorter = Math.Min(width, height);
        var longer = Math.Min(Math.Max(width, height), shorter * 2d);
        return Math.Clamp((int)Math.Round(4 + Math.Sqrt(shorter * longer) * .052), 1, Math.Clamp((shorter + 4) / 5, 1, 112));
    }

    public int EffectivePadding(int width, int height)
    {
        if (!Enabled) return 0;
        var requested = AutoPadding ? SuggestedPadding(width, height) : Math.Clamp(Padding, 0, 240);
        return Math.Min(requested, (int.MaxValue - Math.Max(width, height)) / 2);
    }

    public void Remember(FrameletSettings settings)
    {
        if (!Enabled || Backdrop == Backdrop.Transparent)
        {
            settings.HasFrame = false;
            settings.HasRoundedCorners = Enabled && Radius > 0;
            if (Enabled && Radius > 0) settings.CaptureRadius = Radius;
            settings.HasCapturePadding = Enabled && (AutoPadding || Padding > 0);
            if (settings.HasCapturePadding)
            {
                settings.AutoCapturePadding = AutoPadding;
                if (!AutoPadding) settings.CapturePadding = Padding;
                settings.HasCaptureShadow = Shadow > 0;
                if (Shadow > 0) settings.CaptureShadow = Shadow;
            }
            return;
        }
        settings.HasFrame = true;
        settings.Backdrop = Backdrop;
        settings.AutoFramePadding = AutoPadding;
        if (!AutoPadding) settings.FramePadding = Padding;
        settings.FrameRadius = Radius;
        settings.FrameShadow = Shadow;
        settings.FrameColor = Pixels.Hex(Color);
    }

    public SKSizeI Size(int width, int height)
    {
        var border = EffectivePadding(width, height) * 2;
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
        var result = CaptureSurface.Create(size.Width, size.Height);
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

    public void Draw(SKCanvas canvas, SKImage image, int width, int height, bool preview) =>
        Compose(canvas, width, height, picture => canvas.DrawImage(image, picture, preview ? Pixels.Smooth : Pixels.Sharp));

    public void Compose(SKCanvas canvas, int width, int height, Action<SKRect> draw)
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
                using var shadeState = new SKAutoCanvasRestore(canvas);
                var visible = canvas.LocalClipBounds;
                var reach = radius * 2 + inset * 2 + 8;
                var bounded = new SKRect(picture.Left, Math.Max(picture.Top, visible.Top - reach),
                    picture.Right, Math.Min(picture.Bottom, visible.Bottom + reach));
                canvas.ClipRect(new(picture.Left + radius, picture.Top, picture.Right - radius, picture.Bottom), SKClipOperation.Difference);
                canvas.ClipRect(new(picture.Left, picture.Top + radius, picture.Right, picture.Bottom - radius), SKClipOperation.Difference);
                if (radius > 0) Corners(canvas, picture, radius, true);
                var spread = Math.Min(inset * .245f, Math.Clamp(Math.Min(width, height) * .045f, 1, 44));
                var strength = Math.Clamp(Shadow, 0, 100) / 100f;
                // A wide cool penumbra and a closer contact shadow, both fading to zero
                // inside the margin. The cutout keeps transparent source pixels clear.
                Shade(canvas, bounded, radius, spread, .63f * spread, strength * .68f);
                Shade(canvas, bounded, radius, spread * .38f, .27f * spread, strength * .40f);
            }
            if (radius > 0) Corners(canvas, picture, radius, false);
        }
        draw(picture);
    }

    // Isolate the four short arcs. Very long paths can produce different corner
    // coverage across GPU backends and even between successive raster bands.
    private static void Corners(SKCanvas canvas, SKRect picture, float radius, bool shadow)
    {
        if (!shadow) canvas.ClipRect(picture);
        var visible = canvas.LocalClipBounds;
        Cut(picture.Left, picture.Top, radius, radius);
        Cut(picture.Right, picture.Top, -radius, radius);
        Cut(picture.Left, picture.Bottom, radius, -radius);
        Cut(picture.Right, picture.Bottom, -radius, -radius);
        void Cut(float x, float y, float dx, float dy)
        {
            if (Math.Max(y, y + dy) < visible.Top || Math.Min(y, y + dy) > visible.Bottom) return;
            using var corner = new SKPathBuilder();
            if (shadow) corner.AddCircle(x + dx, y + dy, radius);
            else
            {
                corner.MoveTo(x, y);
                corner.LineTo(x + dx, y);
                corner.ConicTo(x, y, x, y + dy, .70710678f);
                corner.Close();
            }
            using var path = corner.Detach();
            canvas.ClipPath(path, SKClipOperation.Difference, true);
        }
    }

    private static void Shade(SKCanvas canvas, SKRect rect, float radius, float sigma, float offset, float strength)
    {
        using var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, Math.Max(.35f, sigma), true);
        using var shadow = new SKPaint { Color = new SKColor(17, 37, 58, (byte)Math.Round(255 * strength)),
            IsAntialias = true, MaskFilter = blur };
        rect.Offset(0, offset);
        canvas.DrawRoundRect(rect, radius, radius, shadow);
    }
}
