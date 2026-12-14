using Avalonia;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Posyra.Framelet.Core;
using Posyra.Framelet.Services;
using SkiaSharp;

namespace Posyra.Framelet.Views;

/// <summary>One immutable frame for Avalonia's compositor. Its SKImage holds the source pixels across window closure.</summary>
internal sealed class CanvasDraw(Rect bounds, SKImage image, Viewport view, Scene scene, int selected, Box hint,
    SKPoint hover, SKColor? sample, bool hasCrosshair, int dim, CopyColor format, bool isFrozen) : ICustomDrawOperation
{
    public Rect Bounds { get; } = bounds;
    private static SKColor Accent => new(83, 246, 207);
    private static SKColor Ink => new(10, 32, 38, 241);
    private float Width => (float)Bounds.Width;
    private float Height => (float)Bounds.Height;

    public bool HitTest(Point point) => Bounds.Contains(point);
    public bool Equals(ICustomDrawOperation? other) => ReferenceEquals(this, other);
    public void Dispose() => image.Dispose();

    public void Render(ImmediateDrawingContext context)
    {
        if (context.TryGetFeature<ISkiaSharpApiLeaseFeature>() is not { } feature) return;
        using var lease = feature.Lease();
        var canvas = lease.SkCanvas;
        using var saved = new SKAutoCanvasRestore(canvas);
        canvas.ClipRect(SKRect.Create(Width, Height));
        var crop = scene.Crop.HasArea ? scene.Crop : hint;
        var rect = view.ToView(crop);
        using (var pixels = new SKAutoCanvasRestore(canvas))
        {
            canvas.Translate(view.X, view.Y);
            canvas.Scale(view.Scale, view.ScaleY);
            canvas.DrawImage(image, 0, 0, view.Scale >= 2 ? Pixels.Sharp : Pixels.Smooth);
            Renderer.Paint(canvas, image, scene);
        }
        using var p = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
        if (scene.Crop.HasArea || isFrozen)
        {
            using var outside = new SKAutoCanvasRestore(canvas);
            if (crop.HasArea) canvas.ClipRect(rect, SKClipOperation.Difference);
            p.Color = new SKColor(4, 12, 22, (byte)((crop.HasArea ? dim : Math.Min(29, dim)) * 255 / 100));
            canvas.DrawRect(SKRect.Create(Width, Height), p);
        }
        var location = view.ToView(hover);
        if (hasCrosshair)
        {
            p.Color = SKColors.White.WithAlpha(165);
            p.StrokeWidth = 1;
            canvas.DrawLine(0, location.Y, Width, location.Y, p);
            canvas.DrawLine(location.X, 0, location.X, Height, p);
        }
        if (crop.HasArea)
        {
            p.Style = SKPaintStyle.Stroke;
            p.Color = SKColors.Black.WithAlpha(120);
            p.StrokeWidth = 3;
            canvas.DrawRect(rect, p);
            p.StrokeWidth = 1.6f;
            p.Color = scene.Crop.HasArea ? Accent : SKColors.White;
            canvas.DrawRect(rect, p);
            if (scene.Crop.HasArea) Handles(canvas, p, rect);
            var title = $"{crop.Width} × {crop.Height}";
            var width = title.Length * 7.5f + 20;
            var x = Math.Clamp(rect.Left, 5, Math.Max(5, Width - width - 5));
            var y = Math.Clamp(rect.Top >= 34 ? rect.Top - 32 : rect.Top + 9, 4, Math.Max(4, Height - 30));
            p.Style = SKPaintStyle.Fill;
            p.Color = Ink;
            canvas.DrawRoundRect(SKRect.Create(x, y, width, 24), 7, 7, p);
            Write(canvas, p, title, x + width / 2, y + 16, 12.5f, SKColors.White);
        }
        if ((uint)selected < (uint)scene.Marks.Length)
        {
            var area = view.ToView(scene.Marks[selected].Bounds);
            area.Inflate(6, 6);
            using var dash = SKPathEffect.CreateDash([5, 3], 0);
            p.PathEffect = dash;
            p.Style = SKPaintStyle.Stroke;
            p.Color = SKColors.White;
            p.StrokeWidth = 1.5f;
            canvas.DrawRect(area, p);
            p.PathEffect = null;
        }
        if (sample is { } color) Magnifier(canvas, p, location, color);
    }

    private static void Handles(SKCanvas canvas, SKPaint p, SKRect r)
    {
        p.Style = SKPaintStyle.Fill;
        SKPoint[] points = [new(r.Left, r.Top), new(r.Right, r.Top), new(r.Left, r.Bottom), new(r.Right, r.Bottom),
            new(r.MidX, r.Top), new(r.MidX, r.Bottom), new(r.Left, r.MidY), new(r.Right, r.MidY)];
        foreach (var point in points)
        {
            p.Color = new SKColor(0, 88, 76);
            canvas.DrawCircle(point, 4.6f, p);
            p.Color = SKColors.White;
            canvas.DrawCircle(point, 3.4f, p);
        }
    }

    private void Magnifier(SKCanvas canvas, SKPaint p, SKPoint location, SKColor color)
    {
        const int w = 150, h = 144, unit = 10;
        var x = Math.Clamp(location.X + w + 32 < Width ? location.X + 23 : location.X - w - 23, 3, Math.Max(3, Width - w - 3));
        var y = Math.Clamp(location.Y + h + 36 < Height ? location.Y + 26 : location.Y - h - 26, 3, Math.Max(3, Height - h - 3));
        var px = Math.Clamp((int)hover.X, 0, image.Width - 1);
        var py = Math.Clamp((int)hover.Y, 0, image.Height - 1);
        p.Style = SKPaintStyle.Fill;
        p.Color = Ink;
        var lens = SKRect.Create(x, y, w, h);
        canvas.DrawRoundRect(lens, 12, 12, p);
        using (var mask = new SKAutoCanvasRestore(canvas))
        {
            using var round = new SKRoundRect(SKRect.Create(x + 5, y + 5, w - 10, 90), 7);
            canvas.ClipRoundRect(round, SKClipOperation.Intersect, true);
            var center = new SKPoint(x + w / 2, y + 50);
            canvas.DrawImage(image, SKRect.Create(center.X - (px + .5f) * unit, center.Y - (py + .5f) * unit,
                image.Width * unit, image.Height * unit), Pixels.Sharp);
            p.Color = SKColors.Black.WithAlpha(55);
            p.StrokeWidth = 1;
            for (var i = 0; i <= w; i += unit) canvas.DrawLine(x + i, y, x + i, y + 95, p);
            for (var i = 5; i <= 95; i += unit) canvas.DrawLine(x, y + i, x + w, y + i, p);
            p.Style = SKPaintStyle.Stroke;
            p.Color = SKColors.Black;
            p.StrokeWidth = 3;
            var focus = SKRect.Create(center.X - 5, center.Y - 5, unit, unit);
            canvas.DrawRect(focus, p);
            p.StrokeWidth = 1.5f;
            p.Color = SKColors.White;
            canvas.DrawRect(focus, p);
        }
        p.Style = SKPaintStyle.Fill;
        p.Color = color;
        canvas.DrawCircle(x + 16, y + 111, 6, p);
        Write(canvas, p, format == CopyColor.Hex ? Pixels.Hex(color) : Pixels.Rgb(color), x + 82, y + 115, 12, SKColors.White);
        Write(canvas, p, $"{px}, {py}    ·    C", x + 75, y + 133, 11, Accent);
    }

    private static void Write(SKCanvas canvas, SKPaint paint, string text, float x, float y, float size, SKColor color)
    {
        using var font = new SKFont(SKTypeface.Default, size) { Embolden = true };
        paint.Color = color;
        paint.Style = SKPaintStyle.Fill;
        canvas.DrawText(text, x, y, SKTextAlign.Center, font, paint);
    }
}
