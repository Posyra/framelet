using SkiaSharp;

namespace Posyra.Framelet.Core;

internal readonly record struct MarkHandle(Grip Grip, SKPoint Point);

/// <summary>Shared by hit testing, on-screen handles, live previews, and keyboard editing. Coordinates are source pixels.</summary>
internal static class MarkEditing
{
    public const int MaxHandles = 8;
    private const Grip TL = Grip.Top | Grip.Left, TR = Grip.Top | Grip.Right;
    private const Grip BL = Grip.Bottom | Grip.Left, BR = Grip.Bottom | Grip.Right;

    public static int Handles(Mark mark, Viewport view, Span<MarkHandle> handles)
    {
        if (mark.IsLine)
        {
            handles[0] = new(Grip.Start, mark.A);
            handles[1] = new(Grip.End, mark.B);
            return 2;
        }
        var r = mark.Bounds;
        if (mark.IsStroke && (r.Width < 2 || r.Height < 2) && SKPoint.Distance(mark.A, mark.Path[^1]) > 2)
        {
            handles[0] = new(Grip.Start, mark.A);
            handles[1] = new(Grip.End, mark.Path[^1]);
            return 2;
        }
        var rect = Frame(mark, r);
        handles[0] = new(TL, new(rect.X, rect.Y));
        handles[1] = new(BR, new(rect.Right, rect.Bottom));
        var count = 2;
        if (rect.Width * view.Scale >= 16 && rect.Height * view.ScaleY >= 16)
        {
            handles[count++] = new(TR, new(rect.Right, rect.Y));
            handles[count++] = new(BL, new(rect.X, rect.Bottom));
        }
        if (mark.Tool is Tool.Text or Tool.Step || mark.IsStroke && mark.Path.Length == 1) return count;
        if (rect.Width * view.Scale >= 36)
        {
            handles[count++] = new(Grip.Top, new(rect.Center.X, rect.Y));
            handles[count++] = new(Grip.Bottom, new(rect.Center.X, rect.Bottom));
        }
        if (rect.Height * view.ScaleY >= 36)
        {
            handles[count++] = new(Grip.Left, new(rect.X, rect.Center.Y));
            handles[count++] = new(Grip.Right, new(rect.Right, rect.Center.Y));
        }
        return count;
    }

    public static Box Frame(Mark mark, Box bounds)
    {
        if (!mark.IsStroke || bounds.HasArea) return bounds;
        var margin = Math.Max(3, (int)Math.Ceiling(mark.Ink.Width * (mark.Tool == Tool.Marker ? 2.5f : .5f)));
        return new(bounds.X - margin, bounds.Y - margin, bounds.Width + 2 * margin, bounds.Height + 2 * margin);
    }

    public static Grip Hit(Mark mark, SKPoint point, Viewport view)
    {
        Span<MarkHandle> handles = stackalloc MarkHandle[MaxHandles];
        var count = Handles(mark, view, handles);
        var best = 8.5f;
        var grip = Grip.None;
        foreach (var handle in handles[..count])
        {
            var distance = SKPoint.Distance(view.ToView(handle.Point), view.ToView(point));
            if (distance >= best) continue;
            best = distance;
            grip = handle.Grip;
        }
        return grip;
    }

    public static Mark Change(Mark original, Grip grip, SKPoint delta, Box crop, bool constrain = false)
    {
        if (grip == Grip.None || delta == default) return original;
        if (grip == Grip.Move) return Move(original, delta, crop);
        if (grip is Grip.Start or Grip.End) return Endpoint(original, grip, delta, crop, constrain);
        var r = Frame(original, original.Bounds);
        if (!r.HasArea) return original;
        var left = (grip & Grip.Left) != 0;
        var top = (grip & Grip.Top) != 0;
        var x = (grip & (Grip.Left | Grip.Right)) != 0;
        var y = (grip & (Grip.Top | Grip.Bottom)) != 0;
        var anchor = new SKPoint(left ? r.Right : r.X, top ? r.Bottom : r.Y);
        var width = x ? Math.Max(1, r.Width + (left ? -delta.X : delta.X)) : r.Width;
        var height = y ? Math.Max(1, r.Height + (top ? -delta.Y : delta.Y)) : r.Height;
        var capX = Math.Max(r.Width, left ? anchor.X - crop.X : crop.Right - anchor.X);
        var capY = Math.Max(r.Height, top ? anchor.Y - crop.Y : crop.Bottom - anchor.Y);
        var uniform = original.Tool is Tool.Text or Tool.Step || original.IsStroke && original.Path.Length == 1;
        if (uniform || constrain && x && y)
        {
            var ratio = (width * r.Width + height * r.Height) / ((float)r.Width * r.Width + (float)r.Height * r.Height);
            ratio = Math.Min(ratio, Math.Min(capX / r.Width, capY / r.Height));
            if (uniform)
            {
                var ink = original.Ink;
                var changed = original with { Ink = original.IsStroke
                    ? ink with { Width = Math.Clamp(ink.Width * ratio, 1, 30) }
                    : ink with { TextSize = Math.Clamp(MathF.Round(ink.TextSize * ratio, 1), 10, 120) } };
                var scaled = Frame(changed, changed.Bounds);
                return Move(changed, new(left ? r.Right - scaled.Right : r.X - scaled.X,
                    top ? r.Bottom - scaled.Bottom : r.Y - scaled.Y), crop);
            }
            width = Math.Max(1, ratio * r.Width);
            height = Math.Max(1, ratio * r.Height);
        }
        var sx = Math.Min(width, capX) / r.Width;
        var sy = Math.Min(height, capY) / r.Height;
        SKPoint Map(SKPoint point) => new(anchor.X + (point.X - anchor.X) * sx, anchor.Y + (point.Y - anchor.Y) * sy);
        return Transform(original, Map);
    }

    private static Mark Move(Mark mark, SKPoint delta, Box limit)
    {
        var box = mark.Bounds;
        // Keep fully visible objects inside the crop. Partially clipped labels can be brought back into view.
        var x = Math.Clamp(delta.X, Math.Min(0, limit.X - box.X), Math.Max(0, limit.Right - box.Right));
        var y = Math.Clamp(delta.Y, Math.Min(0, limit.Y - box.Y), Math.Max(0, limit.Bottom - box.Bottom));
        return x == 0 && y == 0 ? mark : mark.Translate(x, y);
    }

    private static Mark Endpoint(Mark mark, Grip grip, SKPoint delta, Box limit, bool constrain)
    {
        var last = mark.IsLine ? mark.B : mark.Path[^1];
        var (fixedEnd, movingEnd) = grip == Grip.Start ? (last, mark.A) : (mark.A, last);
        var target = limit.Clamp(movingEnd + delta);
        if (constrain) target = Document.Constrain(Tool.Line, fixedEnd, target, limit);
        if (SKPoint.Distance(target, fixedEnd) < 1) return mark;
        if (mark.IsLine) return grip == Grip.Start ? mark with { A = target } : mark with { B = target };
        // A straight pen stroke may have zero width or height. Rotate and scale around the fixed end.
        var u = movingEnd - fixedEnd;
        var v = target - fixedEnd;
        var norm = u.X * u.X + u.Y * u.Y;
        if (norm < 1) return mark;
        var dot = (u.X * v.X + u.Y * v.Y) / norm;
        var cross = (u.X * v.Y - u.Y * v.X) / norm;
        return Transform(mark, p =>
        {
            var d = p - fixedEnd;
            return limit.Clamp(fixedEnd + new SKPoint(dot * d.X - cross * d.Y, cross * d.X + dot * d.Y));
        });
    }

    private static Mark Transform(Mark mark, Func<SKPoint, SKPoint> map) => mark with
    {
        A = map(mark.A), B = map(mark.B), Path = mark.IsStroke ? [.. mark.Path.Select(map)] : mark.Path
    };
}
