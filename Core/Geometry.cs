using SkiaSharp;

namespace Posyra.Framelet.Core;

[Flags]
internal enum Grip { None = 0, Left = 1, Top = 2, Right = 4, Bottom = 8, Move = 16, Start = 32, End = 64 }

/// <summary>Half-open source pixel rectangle. Rounding is only applied at the pixel boundary.</summary>
internal readonly record struct Box(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
    public bool HasArea => Width > 0 && Height > 0;
    public SKRect Rect => new(X, Y, Right, Bottom);
    public SKRectI Pixels => new(X, Y, Right, Bottom);
    public SKPoint Center => new(X + Width * .5f, Y + Height * .5f);
    public bool Contains(SKPoint p) => p.X >= X && p.Y >= Y && p.X < Right && p.Y < Bottom;
    public SKPoint Clamp(SKPoint p) => new(Math.Clamp(p.X, X, Right), Math.Clamp(p.Y, Y, Bottom));

    public Box Intersect(Box other)
    {
        var x = Math.Max(X, other.X);
        var y = Math.Max(Y, other.Y);
        return new(x, y, Math.Max(0, Math.Min(Right, other.Right) - x), Math.Max(0, Math.Min(Bottom, other.Bottom) - y));
    }

    public static Box Between(SKPoint first, SKPoint second)
    {
        var left = (int)MathF.Floor(Math.Min(first.X, second.X));
        var top = (int)MathF.Floor(Math.Min(first.Y, second.Y));
        return new(left, top, (int)MathF.Ceiling(Math.Max(first.X, second.X)) - left, (int)MathF.Ceiling(Math.Max(first.Y, second.Y)) - top);
    }

    public Grip Hit(SKPoint p, float radius)
    {
        if (!HasArea || p.X < X - radius || p.X > Right + radius || p.Y < Y - radius || p.Y > Bottom + radius) return Grip.None;
        var left = Math.Abs(p.X - X);
        var right = Math.Abs(p.X - Right);
        var top = Math.Abs(p.Y - Y);
        var bottom = Math.Abs(p.Y - Bottom);
        var edges = Grip.None;
        if (Math.Min(left, right) <= radius) edges |= left <= right ? Grip.Left : Grip.Right;
        if (Math.Min(top, bottom) <= radius) edges |= top <= bottom ? Grip.Top : Grip.Bottom;
        return edges == Grip.None ? Grip.Move : edges;
    }

    public Box Change(Grip side, int dx, int dy, Box limit)
    {
        if (side == Grip.Move)
            return this with { X = Math.Clamp(X + dx, limit.X, limit.Right - Width), Y = Math.Clamp(Y + dy, limit.Y, limit.Bottom - Height) };
        var left = side.HasFlag(Grip.Left) ? Math.Clamp(X + dx, limit.X, Right - 1) : X;
        var top = side.HasFlag(Grip.Top) ? Math.Clamp(Y + dy, limit.Y, Bottom - 1) : Y;
        var right = side.HasFlag(Grip.Right) ? Math.Clamp(Right + dx, X + 1, limit.Right) : Right;
        var bottom = side.HasFlag(Grip.Bottom) ? Math.Clamp(Bottom + dy, Y + 1, limit.Bottom) : Bottom;
        return new(left, top, right - left, bottom - top);
    }
}

/// <summary>Image-to-view transform. Pan and zoom change presentation, never the recorded source coordinates.</summary>
internal readonly record struct Viewport(float X, float Y, float Scale, float ScaleY)
{
    public SKPoint ToSource(float x, float y) => new((x - X) / Scale, (y - Y) / ScaleY);
    public SKPoint ToView(SKPoint p) => new(X + p.X * Scale, Y + p.Y * ScaleY);
    public SKRect ToView(Box box) => SKRect.Create(X + box.X * Scale, Y + box.Y * ScaleY, box.Width * Scale, box.Height * ScaleY);

    public Viewport ZoomAt(float x, float y, float next)
    {
        var fixedPoint = ToSource(x, y);
        var nextY = next * (ScaleY / Scale);
        return new(x - fixedPoint.X * next, y - fixedPoint.Y * nextY, next, nextY);
    }

    // A frozen desktop has known edge coordinates. A capture provider may have rounded
    // its two pixel dimensions independently when downsampling a high-DPI screen.
    public static Viewport Display(float width, float height, Box image) =>
        new(0, 0, Math.Max(.0001f, width / image.Width), Math.Max(.0001f, height / image.Height));

    public static Viewport Fit(float width, float height, Box image, float margin = 0)
    {
        var scale = Math.Min(Math.Max(1, width - 2 * margin) / image.Width, Math.Max(1, height - 2 * margin) / image.Height);
        return new((width - image.Width * scale) / 2 - image.X * scale, (height - image.Height * scale) / 2 - image.Y * scale, scale, scale);
    }
}
