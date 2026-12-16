using Avalonia;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Posyra.Framelet.Core;
using Posyra.Framelet.Services;
using SkiaSharp;

namespace Posyra.Framelet.Views;

/// <summary>Snapshot only value colors on the UI thread. Presentation colors never enter a document or export.</summary>
internal readonly record struct CanvasColors(SKColor Accent, SKColor Text, SKColor Paper, SKColor Muted, SKColor OnAccent)
{
    public static CanvasColors From(Ui.Kit kit)
    {
        static SKColor Read(SolidColorBrush brush) => new(brush.Color.R, brush.Color.G, brush.Color.B, brush.Color.A);
        return new(Read(kit.Main.Solid), Read(kit.Ink), Read(kit.Paper), Read(kit.Main.Ink), Read(kit.OnSolid));
    }
}

/// <summary>One immutable frame for Avalonia's compositor. Its SKImage holds the source pixels across window closure.</summary>
internal sealed class CanvasDraw(Rect bounds, SKImage image, PageTiles? tiles, Viewport view, Scene scene, int selected, Box hint,
    SKPoint hover, SKColor? sample, bool hasCrosshair, int dim, CopyColor format, bool isFrozen, bool editingCrop, CanvasColors colors,
    int magnification, float guidesOpacity, float shade, float cornerRadius) : ICustomDrawOperation
{
    public Rect Bounds { get; } = bounds;
    private SKColor Accent => colors.Accent;
    private SKColor Ink => colors.OnAccent;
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
        var rounded = scene.Crop.HasArea && cornerRadius > 0;
        var rx = cornerRadius * view.Scale;
        var ry = cornerRadius * view.ScaleY;
        using (var pixels = new SKAutoCanvasRestore(canvas))
        {
            if (!editingCrop && rounded)
            {
                using var corners = new SKRoundRect(rect, rx, ry);
                canvas.ClipRoundRect(corners, SKClipOperation.Intersect, true);
            }
            canvas.Translate(view.X, view.Y);
            canvas.Scale(view.Scale, view.ScaleY);
            var sampling = view.Scale >= 2 ? Pixels.Sharp : Pixels.Smooth;
            if (tiles is not null) tiles.Paint(canvas, image, sampling);
            else canvas.DrawImage(image, 0, 0, sampling);
            Renderer.Paint(canvas, image, scene);
        }
        using var p = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
        if (editingCrop && (scene.Crop.HasArea || isFrozen))
        {
            using var outside = new SKAutoCanvasRestore(canvas);
            // Keep the mask finite in view coordinates. An inverse rounded clip on
            // a scaled GPU surface can leak far beyond the page at small zooms.
            var page = view.ToView(new Box(0, 0, image.Width, image.Height));
            canvas.ClipRect(page);
            using var mask = new SKPathBuilder { FillType = SKPathFillType.EvenOdd };
            mask.AddRect(page);
            if (rounded) mask.AddRoundRect(rect, rx, ry);
            else if (crop.HasArea) mask.AddRect(rect);
            p.Color = new SKColor(0, 0, 0, (byte)((crop.HasArea ? dim : Math.Min(29, dim)) * shade * 255 / 100));
            using var shape = mask.Detach();
            canvas.DrawPath(shape, p);
        }
        var location = view.ToView(hover);
        if (hasCrosshair)
        {
            p.Color = SKColors.White.WithAlpha(145);
            p.StrokeWidth = .8f;
            canvas.DrawLine(0, location.Y, location.X - 7, location.Y, p);
            canvas.DrawLine(location.X + 7, location.Y, Width, location.Y, p);
            canvas.DrawLine(location.X, 0, location.X, location.Y - 7, p);
            canvas.DrawLine(location.X, location.Y + 7, location.X, Height, p);
            p.Style = SKPaintStyle.Stroke;
            p.Color = Ink;
            p.StrokeWidth = 2.5f;
            canvas.DrawCircle(location, 5, p);
            p.Color = Accent;
            p.StrokeWidth = 1.35f;
            canvas.DrawCircle(location, 5, p);
        }
        if (crop.HasArea)
        {
            if (guidesOpacity > 0 && scene.Crop.HasArea && rect.Width >= 86 && rect.Height >= 72)
            {
                using var guides = new SKAutoCanvasRestore(canvas);
                canvas.ClipRect(rect);
                p.Style = SKPaintStyle.Stroke;
                foreach (var ratio in new[] { 1f / 3, 2f / 3 })
                {
                    var gx = rect.Left + rect.Width * ratio;
                    var gy = rect.Top + rect.Height * ratio;
                    p.StrokeWidth = 1.8f;
                    p.Color = SKColors.Black.WithAlpha((byte)(95 * guidesOpacity));
                    canvas.DrawLine(gx, rect.Top, gx, rect.Bottom, p);
                    canvas.DrawLine(rect.Left, gy, rect.Right, gy, p);
                    p.StrokeWidth = .85f;
                    p.Color = SKColors.White.WithAlpha((byte)(203 * guidesOpacity));
                    canvas.DrawLine(gx, rect.Top, gx, rect.Bottom, p);
                    canvas.DrawLine(rect.Left, gy, rect.Right, gy, p);
                }
            }
        }
        if (editingCrop && crop.HasArea)
        {
            p.Style = SKPaintStyle.Stroke;
            p.Color = colors.OnAccent.WithAlpha(185);
            p.StrokeWidth = 3;
            if (rounded) canvas.DrawRoundRect(rect, rx, ry, p); else canvas.DrawRect(rect, p);
            p.StrokeWidth = 1.6f;
            p.Color = scene.Crop.HasArea ? Accent : SKColors.White;
            if (rounded) canvas.DrawRoundRect(rect, rx, ry, p); else canvas.DrawRect(rect, p);
            if (scene.Crop.HasArea) Handles(canvas, p, rect);
            var title = $"{crop.Width} × {crop.Height}";
            var width = title.Length * 7.5f + 31;
            var x = Math.Clamp(rect.Left, 5, Math.Max(5, Width - width - 5));
            var y = Math.Clamp(rect.Top >= 34 ? rect.Top - 32 : rect.Top + 9, 4, Math.Max(4, Height - 30));
            p.Style = SKPaintStyle.Fill;
            p.Color = colors.Paper;
            canvas.DrawRoundRect(SKRect.Create(x, y, width, 24), 9, 9, p);
            p.Color = Accent;
            canvas.DrawCircle(x + 12, y + 12, 3, p);
            Write(canvas, p, title, x + width / 2 + 6, y + 16, 12, colors.Text);
        }
        if ((uint)selected < (uint)scene.Marks.Length)
        {
            var mark = scene.Marks[selected];
            Span<MarkHandle> grips = stackalloc MarkHandle[MarkEditing.MaxHandles];
            var count = MarkEditing.Handles(mark, view, grips);
            if (!mark.IsLine && grips[0].Grip != Grip.Start)
            {
                var area = view.ToView(MarkEditing.Frame(mark, mark.Bounds));
                using var dash = SKPathEffect.CreateDash([5, 3], 0);
                p.PathEffect = dash;
                p.Style = SKPaintStyle.Stroke;
                p.StrokeWidth = 2.8f;
                p.Color = Ink.WithAlpha(183);
                canvas.DrawRect(area, p);
                p.StrokeWidth = 1.3f;
                p.Color = Accent;
                canvas.DrawRect(area, p);
                p.PathEffect = null;
            }
            p.Style = SKPaintStyle.Fill;
            foreach (var handle in grips[..count])
            {
                var pt = view.ToView(handle.Point);
                var tip = mark.Tool == Tool.Arrow && handle.Grip == Grip.End;
                var radius = SKPoint.Distance(view.ToView(hover), pt) < 8.5 ? 6f : 4.6f;
                p.Color = Ink.WithAlpha(210);
                canvas.DrawCircle(pt, radius + 1.3f, p);
                p.Color = SKColors.White;
                canvas.DrawCircle(pt, radius, p);
                p.Color = tip ? mark.Ink.Color : Accent;
                canvas.DrawCircle(pt, radius - 1.6f, p);
            }
        }
        if (sample is { } color) Magnifier(canvas, p, location, color);
    }

    private void Handles(SKCanvas canvas, SKPaint p, SKRect r)
    {
        p.Style = SKPaintStyle.Fill;
        SKPoint[] points = [new(r.Left, r.Top), new(r.Right, r.Top), new(r.Left, r.Bottom), new(r.Right, r.Bottom),
            new(r.MidX, r.Top), new(r.MidX, r.Bottom), new(r.Left, r.MidY), new(r.Right, r.MidY)];
        foreach (var point in points)
        {
            p.Color = Ink.WithAlpha(204);
            canvas.DrawCircle(point, 5.2f, p);
            p.Color = SKColors.White;
            canvas.DrawCircle(point, 4.1f, p);
            p.Color = Accent;
            canvas.DrawCircle(point, 2.5f, p);
        }
    }

    private void Magnifier(SKCanvas canvas, SKPaint p, SKPoint location, SKColor color)
    {
        const int w = 162, h = 151;
        var unit = magnification;
        var x = Math.Clamp(location.X + w + 31 < Width ? location.X + 21 : location.X - w - 21, 3, Math.Max(3, Width - w - 3));
        var y = Math.Clamp(location.Y + h + 34 < Height ? location.Y + 23 : location.Y - h - 23, 3, Math.Max(3, Height - h - 3));
        var px = Math.Clamp((int)hover.X, 0, image.Width - 1);
        var py = Math.Clamp((int)hover.Y, 0, image.Height - 1);
        p.Style = SKPaintStyle.Fill;
        p.Color = colors.Paper;
        var lens = SKRect.Create(x, y, w, h);
        canvas.DrawRoundRect(lens, 15, 15, p);
        p.Style = SKPaintStyle.Stroke;
        p.Color = colors.Text.WithAlpha(65);
        p.StrokeWidth = 1;
        canvas.DrawRoundRect(lens, 15, 15, p);
        using (var mask = new SKAutoCanvasRestore(canvas))
        {
            using var round = new SKRoundRect(SKRect.Create(x + 5, y + 5, w - 10, 91), 10);
            canvas.ClipRoundRect(round, SKClipOperation.Intersect, true);
            var center = new SKPoint(x + w / 2f, y + 50.5f);
            var reach = w / (2 * unit) + 2;
            var area = new SKRectI(Math.Max(0, px - reach), Math.Max(0, py - reach),
                Math.Min(image.Width, px + reach + 1), Math.Min(image.Height, py + reach + 1));
            using var tile = image.Subset(area);
            if (tile is not null) canvas.DrawImage(tile, SKRect.Create(center.X - (px - area.Left + .5f) * unit,
                center.Y - (py - area.Top + .5f) * unit, area.Width * unit, area.Height * unit), Pixels.Sharp);
            p.Color = SKColors.Black.WithAlpha(58);
            p.StrokeWidth = .8f;
            for (var i = -w / (2 * unit); i <= w / (2 * unit); i++)
            {
                var offset = (i + .5f) * unit;
                canvas.DrawLine(center.X + offset, y, center.X + offset, y + 97, p);
                canvas.DrawLine(x, center.Y + offset, x + w, center.Y + offset, p);
            }
            p.Color = SKColors.Black;
            p.StrokeWidth = 3.5f;
            var focus = SKRect.Create(center.X - unit * .5f, center.Y - unit * .5f, unit, unit);
            canvas.DrawRect(focus, p);
            p.StrokeWidth = 1.5f;
            p.Color = SKColors.White;
            canvas.DrawRect(focus, p);
        }
        p.Style = SKPaintStyle.Fill;
        p.Color = SKColors.White.WithAlpha(216);
        canvas.DrawRoundRect(SKRect.Create(x + 11, y + 106, 31, 32), 8, 8, p);
        p.Color = color;
        canvas.DrawRoundRect(SKRect.Create(x + 12, y + 107, 29, 30), 7, 7, p);
        var hex = format == CopyColor.Hex;
        Write(canvas, p, hex ? Pixels.Hex(color) : Pixels.Rgb(color), x + 100, y + 117, hex ? 13 : 10.5f, colors.Text);
        Write(canvas, p, $"{px}, {py}   ·   C", x + 100, y + 135, 11, colors.Muted);
    }

    private static void Write(SKCanvas canvas, SKPaint paint, string text, float x, float y, float size, SKColor color)
    {
        using var font = new SKFont(SKTypeface.Default, size) { Embolden = true };
        paint.Color = color;
        paint.Style = SKPaintStyle.Fill;
        canvas.DrawText(text, x, y, SKTextAlign.Center, font, paint);
    }
}
