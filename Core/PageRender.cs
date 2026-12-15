using SkiaSharp;

namespace Posyra.Framelet.Core;

/// <summary>Borrow a snapshot for the duration of one editor action. All sizes are source pixels.</summary>
internal sealed class PageRender(SKImage source, Scene scene, FrameStyle style)
{
    public SKSizeI Size { get; } = style.Size(scene.Crop.Width, scene.Crop.Height);
    public bool UseBands => NeedsBands(Size.Width, Size.Height);
    public static bool NeedsBands(int width, int height) => CaptureSurface.PreferMapping(width, height) || Math.Max(width, height) > 16384;

    private int _progress = -1;
    public int Progress => Volatile.Read(ref _progress);
    private void Report(int value) => Volatile.Write(ref _progress, value);

    public void WritePng(Stream stream, CancellationToken token, SKBitmap? preview = null)
    {
        Report(0);
        PagePng.Write(stream, Size, PaintBand, token, preview, Report);
    }

    private void PaintBand(SKCanvas canvas, int top, int count)
    {
        var crop = scene.Crop;
        var margin = (Size.Width - crop.Width) / 2;
        var start = Math.Max(0, top - margin);
        var end = Math.Min(crop.Height, top + count - margin);
        canvas.Translate(0, -top);
        canvas.ClipRect(SKRect.Create(0, top, Size.Width, count));
        style.Compose(canvas, crop.Width, crop.Height, _ =>
        {
            if (end <= start) return;
            var portion = new Box(crop.X, crop.Y + start, crop.Width, end - start);
            using var band = Slice(portion);
            canvas.DrawImage(band, margin, start + margin, Pixels.Sharp);
        });
    }

    private SKImage Slice(Box portion)
    {
        if (scene.Marks.IsEmpty) return source.Subset(portion.Pixels) ?? throw new InvalidDataException("Invalid source region.");
        // Vector rasterization at the edge of a surface can clip an antialiased
        // stroke. Include nearby endpoints, within a bounded working set.
        var pad = Math.Min(4096, 2 * 1024 * 1024 / portion.Width);
        var start = Math.Max(scene.Crop.Y, portion.Y - pad);
        var end = (int)Math.Min(scene.Crop.Bottom, (long)portion.Bottom + pad);
        var expanded = new Box(portion.X, start, portion.Width, end - start);
        using var part = source.Subset(expanded.Pixels) ?? throw new InvalidDataException("Invalid source region.");
        using var pixels = CaptureSurface.Create(expanded.Width, expanded.Height);
        using (var target = new SKCanvas(pixels))
        {
            target.Clear(SKColors.Transparent);
            target.DrawImage(part, 0, 0, Pixels.Sharp);
            target.Translate(-expanded.X, -expanded.Y);
            Renderer.Paint(target, source, scene);
        }
        pixels.SetImmutable();
        using var image = SKImage.FromBitmap(pixels);
        return image.Subset(new(0, portion.Y - start, portion.Width, portion.Bottom - start)) ?? throw new InvalidDataException("Invalid output region.");
    }

    public SKBitmap Rasterize(CancellationToken token)
    {
        var result = CaptureSurface.Create(Size.Width, Size.Height);
        try
        {
            ForEachBand((top, count) =>
            {
                using var tile = CaptureSurface.Rows(result, top, count);
                using var canvas = new SKCanvas(tile);
                canvas.Clear(SKColors.Transparent);
                PaintBand(canvas, top, count);
            }, token);
            result.SetImmutable();
            return result;
        }
        catch { result.Dispose(); throw; }
    }

    public SKBitmap Preview(int maxSide, CancellationToken token)
    {
        var scale = Math.Min(1, maxSide / (double)Math.Max(Size.Width, Size.Height));
        var width = Math.Max(1, (int)Math.Round(Size.Width * scale));
        var height = Math.Max(1, (int)Math.Round(Size.Height * scale));
        var result = CaptureSurface.Create(width, height);
        try
        {
            using (var canvas = new SKCanvas(result))
            {
                canvas.Clear(SKColors.Transparent);
                ForEachBand((top, count) =>
                {
                    using var tile = CaptureSurface.Create(Size.Width, count);
                    using (var target = new SKCanvas(tile))
                    {
                        target.Clear(SKColors.Transparent);
                        PaintBand(target, top, count);
                    }
                    var y = (float)((double)top * height / Size.Height);
                    var bottom = (float)((double)(top + count) * height / Size.Height);
                    canvas.DrawBitmap(tile, new SKRect(0, y, width, bottom), Pixels.Smooth);
                }, token);
            }
            result.SetImmutable();
            return result;
        }
        catch { result.Dispose(); throw; }
    }

    private void ForEachBand(Action<int, int> action, CancellationToken token)
    {
        Report(0);
        var rows = CaptureSurface.BandHeight(Size.Width);
        for (var y = 0; y < Size.Height;)
        {
            token.ThrowIfCancellationRequested();
            var count = Math.Min(rows, Size.Height - y);
            action(y, count);
            y += count;
            Report((int)(y * 100L / Size.Height));
        }
    }
}
