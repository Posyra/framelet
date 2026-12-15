using SkiaSharp;

namespace Posyra.Framelet.Core;

/// <summary>The editor and every destination share a single coordinate space and compositing order.</summary>
internal static class Renderer
{
    public static SKBitmap Flatten(SKImage source, Scene scene, float radius = 0)
    {
        var crop = scene.Crop.Intersect(new(0, 0, source.Width, source.Height));
        if (!crop.HasArea) throw new InvalidOperationException("Select a region before exporting.");
        var output = Pixels.New(crop.Width, crop.Height);
        try
        {
            using (var canvas = new SKCanvas(output))
            {
                canvas.Clear(SKColors.Transparent);
                canvas.Translate(-crop.X, -crop.Y);
                canvas.DrawImage(source, crop.Rect, crop.Rect, Pixels.Sharp);
                Paint(canvas, source, scene with { Crop = crop });
                if (radius > 0)
                {
                    // Clip the final composition once, including all annotations. Do not
                    // allocate another full-sized surface for very tall captures.
                    using var rounded = new SKRoundRect(crop.Rect, radius);
                    canvas.ClipRoundRect(rounded, SKClipOperation.Difference, true);
                    using var clear = new SKPaint { BlendMode = SKBlendMode.Clear };
                    canvas.DrawRect(crop.Rect, clear);
                }
            }
            output.SetImmutable();
            return output;
        }
        catch
        {
            output.Dispose();
            throw;
        }
    }

    public static void Paint(SKCanvas canvas, SKImage image, Scene scene)
    {
        if (scene.Marks.IsEmpty || !scene.Crop.HasArea) return;
        using var saved = new SKAutoCanvasRestore(canvas);
        canvas.ClipRect(scene.Crop.Rect);
        using var cover = new SKPaint { Color = new SKColor(19, 27, 36), IsAntialias = false, BlendMode = SKBlendMode.Src };
        foreach (var mark in scene.Marks)
            if (mark.Tool is Tool.Blur or Tool.Mosaic) Filter(canvas, image, mark, scene, cover);
        if (scene.Marks.Any(m => m.Tool == Tool.Spotlight))
        {
            using var shadow = new SKPaint { Color = new SKColor(5, 14, 25, 150) };
            using var layer = new SKAutoCanvasRestore(canvas);
            foreach (var spot in scene.Marks)
                if (spot.Tool == Tool.Spotlight) canvas.ClipRect(spot.Area.Rect, SKClipOperation.Difference);
            canvas.DrawRect(scene.Crop.Rect, shadow);
        }
        foreach (var mark in scene.Marks)
        {
            if (mark.Tool is Tool.Blur or Tool.Mosaic or Tool.Cover || !mark.IsDrawable) continue;
            Draw(canvas, mark);
        }
        // Irrespective of layer order, cover is a final opaque, integer-aligned replacement.
        // Neither nearby text nor a later image filter may reveal the source underneath it.
        PaintCovers(canvas, scene, cover);
    }

    private static void PaintCovers(SKCanvas canvas, Scene scene, SKPaint cover)
    {
        foreach (var mark in scene.Marks)
            if (mark.Tool == Tool.Cover) canvas.DrawRect(mark.Area.Rect, cover);
    }

    // An opaque final pass alone is insufficient: a filter's sampling kernel could carry
    // private pixel values into its visible neighbors. Only copy overlapping filter tiles.
    private static SKImage FilterSource(SKImage image, Box area, Scene scene, SKPaint cover)
    {
        foreach (var mask in scene.Marks)
        {
            if (mask.Tool != Tool.Cover || !mask.Area.Intersect(area).HasArea) continue;
            using var tile = CaptureSurface.Create(area.Width, area.Height);
            using var source = image.Subset(area.Pixels) ?? throw new InvalidDataException("Invalid filter region.");
            using (var target = new SKCanvas(tile))
            {
                target.Clear(SKColors.Transparent);
                target.DrawImage(source, 0, 0, Pixels.Sharp);
                target.Translate(-area.X, -area.Y);
                PaintCovers(target, scene, cover);
            }
            tile.SetImmutable();
            return SKImage.FromBitmap(tile);
        }
        return image.Subset(area.Pixels) ?? throw new InvalidDataException("Invalid filter rectangle.");
    }

    private static void Filter(SKCanvas canvas, SKImage image, Mark mark, Scene scene, SKPaint cover)
    {
        var area = mark.Area.Intersect(scene.Crop);
        if (!area.HasArea) return;
        var bounds = canvas.LocalClipBounds;
        if (bounds.Bottom <= area.Y || bounds.Top >= area.Bottom || bounds.Right <= area.X || bounds.Left >= area.Right) return;
        var size = Math.Clamp(mark.Ink.BlockSize, 3, 96);
        using var clipped = new SKAutoCanvasRestore(canvas);
        canvas.ClipRect(area.Rect);
        if (mark.Tool == Tool.Blur)
        {
            using var blur = SKImageFilter.CreateBlur(size * .53f, size * .53f, SKShaderTileMode.Clamp);
            using var paint = new SKPaint { ImageFilter = blur };
            // Anchor tiles to the mark. Redraw a halo beyond each boundary so the
            // blur always samples real neighbors, including across export bands.
            var band = Math.Max(256, CaptureSurface.BandHeight(area.Width));
            var halo = 2 * size + 8;
            var start = area.Y + Math.Max(0, ((int)bounds.Top - area.Y) / band) * band;
            for (var y = start; y < Math.Min(area.Bottom, bounds.Bottom);)
            {
                var count = Math.Min(band, area.Bottom - y);
                var tile = new Box(area.X, y - halo, area.Width, count + halo * 2).Intersect(area);
                using var region = FilterSource(image, tile, scene, cover);
                using var layer = new SKAutoCanvasRestore(canvas);
                canvas.ClipRect(SKRect.Create(area.X, y, area.Width, count));
                canvas.DrawImage(region, tile.X, tile.Y, Pixels.Sharp, paint);
                y += count;
            }
            return;
        }
        var width = Math.Max(1, area.Width / size);
        // Use whole source-pixel cells. Nearest-neighbor scaling a fractional
        // grid can choose a different row when Skia rebases a later band.
        var rows = Math.Max(size, CaptureSurface.BandHeight(area.Width) / size * size);
        var first = area.Y + Math.Max(0, ((int)bounds.Top - area.Y) / rows) * rows;
        for (var y = first; y < Math.Min(area.Bottom, bounds.Bottom);)
        {
            var count = Math.Min(area.Bottom - y, rows);
            if (count > size) count -= count % size;
            var tile = new Box(area.X, y, area.Width, count);
            using var region = FilterSource(image, tile, scene, cover);
            using var small = Pixels.New(width, Math.Max(1, count / size));
            using (var c = new SKCanvas(small)) c.DrawImage(region, SKRect.Create(small.Width, small.Height), Pixels.Smooth);
            small.SetImmutable();
            canvas.DrawBitmap(small, tile.Rect, Pixels.Sharp);
            y += count;
        }
    }

    private static void Draw(SKCanvas canvas, Mark mark)
    {
        var ink = mark.Ink;
        var a = mark.A;
        var b = mark.B;
        using var pen = new SKPaint
        {
            Color = ink.Color, StrokeWidth = ink.Width, StrokeCap = SKStrokeCap.Round,
            StrokeJoin = SKStrokeJoin.Round, IsAntialias = true, Style = SKPaintStyle.Stroke
        };
        switch (mark.Tool)
        {
            case Tool.Rectangle:
            case Tool.Spotlight:
            case Tool.Ellipse:
                if (ink.IsFilled && mark.Tool != Tool.Spotlight) pen.Style = SKPaintStyle.Fill;
                if (mark.Tool == Tool.Ellipse) canvas.DrawOval(mark.Area.Rect, pen);
                else canvas.DrawRoundRect(mark.Area.Rect, ink.Width * 1.4f, ink.Width * 1.4f, pen);
                break;
            case Tool.Line:
                canvas.DrawLine(a, b, pen);
                break;
            case Tool.Arrow:
                Arrow(canvas, a, b, pen);
                break;
            case Tool.Ruler:
                Ruler(canvas, a, b, pen, ink.TextSize);
                break;
            case Tool.Marker:
            case Tool.Pen:
                if (mark.Tool == Tool.Marker)
                {
                    pen.Color = ink.Color.WithAlpha(96);
                    pen.StrokeCap = SKStrokeCap.Square;
                    pen.StrokeWidth *= 5;
                }
                if (mark.Path.Length == 1)
                {
                    pen.Style = SKPaintStyle.Fill;
                    canvas.DrawCircle(a, pen.StrokeWidth / 2, pen);
                    break;
                }
                using (var path = new SKPathBuilder())
                {
                    path.MoveTo(mark.Path[0]);
                    for (var i = 1; i < mark.Path.Length - 1; i++)
                    {
                        var p = mark.Path[i];
                        var next = mark.Path[i + 1];
                        path.QuadTo(p, new((p.X + next.X) * .5f, (p.Y + next.Y) * .5f));
                    }
                    path.LineTo(mark.Path[^1]);
                    using var stroke = path.Detach();
                    canvas.DrawPath(stroke, pen);
                }
                break;
            case Tool.Text:
                LabelLayout.Layout(mark.Text, ink.TextSize, canvas, a, ink.Color, ink.HasOutline);
                break;
            case Tool.Step:
                var radius = Math.Max(10, ink.TextSize * .81f);
                pen.Style = SKPaintStyle.Fill;
                pen.Color = SKColors.White;
                canvas.DrawCircle(a, radius + Math.Max(1.5f, radius * .1f), pen);
                pen.Color = ink.Color;
                canvas.DrawCircle(a, radius, pen);
                CenterText(canvas, mark.Text, a, radius * (mark.Text.Length > 2 ? .79f : 1.04f), LabelLayout.Contrast(ink.Color));
                break;
        }
    }

    private static void Arrow(SKCanvas canvas, SKPoint a, SKPoint b, SKPaint paint)
    {
        var length = SKPoint.Distance(a, b);
        var dx = (b.X - a.X) / length;
        var dy = (b.Y - a.Y) / length;
        var head = Math.Min(length * .62f, Math.Max(12, paint.StrokeWidth * 5.8f));
        var basePoint = new SKPoint(b.X - dx * head, b.Y - dy * head);
        var perpendicular = new SKPoint(-dy * head * .41f, dx * head * .41f);
        var tail = new SKPoint(b.X - dx * head * .68f, b.Y - dy * head * .68f);
        canvas.DrawLine(a, tail, paint);
        using var builder = new SKPathBuilder();
        builder.MoveTo(b);
        builder.LineTo(basePoint + perpendicular);
        builder.LineTo(tail);
        builder.LineTo(basePoint - perpendicular);
        builder.Close();
        using var path = builder.Detach();
        paint.Style = SKPaintStyle.Fill;
        canvas.DrawPath(path, paint);
    }

    private static void Ruler(SKCanvas canvas, SKPoint a, SKPoint b, SKPaint paint, float textSize)
    {
        var length = SKPoint.Distance(a, b);
        var tick = Math.Max(5, paint.StrokeWidth * 2);
        var d = new SKPoint((b.Y - a.Y) / length * tick, -(b.X - a.X) / length * tick);
        canvas.DrawLine(a, b, paint);
        canvas.DrawLine(a - d, a + d, paint);
        canvas.DrawLine(b - d, b + d, paint);
        var label = $"{length:0} px";
        var middle = new SKPoint((a.X + b.X) / 2, (a.Y + b.Y) / 2);
        var w = label.Length * textSize * .32f + 7;
        paint.Style = SKPaintStyle.Fill;
        canvas.DrawRoundRect(SKRect.Create(middle.X - w, middle.Y - textSize * .7f, 2 * w, textSize * 1.4f), 6, 6, paint);
        CenterText(canvas, label, middle, textSize * .83f, LabelLayout.Contrast(paint.Color));
    }

    private static void CenterText(SKCanvas canvas, string value, SKPoint center, float size, SKColor color)
    {
        using var font = new SKFont(SKTypeface.Default, size) { Embolden = true };
        using var paint = new SKPaint { Color = color, IsAntialias = true };
        font.MeasureText(value, out var bounds);
        canvas.DrawText(value, center.X, center.Y - bounds.MidY, SKTextAlign.Center, font, paint);
    }
}
