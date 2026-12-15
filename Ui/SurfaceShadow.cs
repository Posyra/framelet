using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;

namespace Posyra.Framelet.Ui;

/// <summary>One local-coordinate shadow. Never multiply the compositor's DPI or screen translation a second time.</summary>
internal sealed class SurfaceShadow(double radius, double strength = 1) : Control
{
    public override void Render(DrawingContext context)
    {
        if (Bounds.Width < 1 || Bounds.Height < 1) return;
        context.Custom(new Drawing(new Rect(Bounds.Size), (float)radius, (float)strength));
    }

    private sealed class Drawing(Rect area, float radius, float strength) : ICustomDrawOperation
    {
        public Rect Bounds { get; } = area.Inflate(38 * strength);
        public bool HitTest(Point point) => false;
        public bool Equals(ICustomDrawOperation? other) => ReferenceEquals(this, other);
        public void Dispose() { }

        public void Render(ImmediateDrawingContext context)
        {
            if (context.TryGetFeature<ISkiaSharpApiLeaseFeature>() is not { } feature) return;
            using var lease = feature.Lease();
            var canvas = lease.SkCanvas;
            using var state = new SKAutoCanvasRestore(canvas);
            canvas.ClipRect(new((float)Bounds.Left, (float)Bounds.Top, (float)Bounds.Right, (float)Bounds.Bottom));
            var rect = SKRect.Create((float)area.Width, (float)area.Height);
            var corner = Math.Min(radius, Math.Min(rect.Width, rect.Height) / 2);
            using var outline = new SKRoundRect(rect, corner);
            canvas.ClipRoundRect(outline, SKClipOperation.Difference, true);
            using var paint = new SKPaint { IsAntialias = true };
            Layer(8, 9, 2, 39);
            Layer(2, 2.5f, .5f, 25);

            void Layer(float y, float sigma, float inset, byte alpha)
            {
                var shape = rect;
                shape.Inflate(-inset * strength, -inset * strength);
                shape.Offset(0, y * strength);
                if (shape.IsEmpty) return;
                using var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, sigma * strength);
                paint.MaskFilter = blur;
                paint.Color = new SKColor(27, 46, 73, alpha);
                canvas.DrawRoundRect(shape, corner, corner, paint);
            }
        }
    }
}
