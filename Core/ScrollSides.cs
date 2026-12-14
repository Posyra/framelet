using System.Runtime.InteropServices;
using SkiaSharp;
using static Posyra.Framelet.Core.ScrollField;

namespace Posyra.Framelet.Core;

/// <summary>
/// A side panel has its own layout. Keep one copy of its original controls and extend a
/// quiet background line between them, including any vertical dividers. Do the two sides
/// independently: a left-hand navigation tree and a right-hand inspector rarely line up.
/// </summary>
internal readonly record struct ScrollSides(int Left, int Right, int LeftRow, int RightRow)
{
    public bool Active => LeftRow > 0 || RightRow > 0;

    public static ScrollSides Detect(SKBitmap first, ScrollField field, int advance, CancellationToken token)
    {
        if (field.Width < 1 || field.Height < 3) return default;
        var a = Boundary(first, field, field.Left, -1, advance, token);
        var b = Boundary(first, field, field.Right, 1, advance, token);
        return new(a, b, Seam(first, 0, a, field, token), Seam(first, b, first.Width, field, token));
    }

    private static int Boundary(SKBitmap source, ScrollField field, int from, int sign, int advance, CancellationToken token)
    {
        // Text and cards have indents. Snap outwards to the actual gutter so that
        // low-contrast shadows and the blurred edge of a footer stay with the page.
        var pixels = MemoryMarshal.Cast<byte, uint>(source.GetPixelSpan());
        var stride = source.RowBytes / 4;
        var step = Math.Max(1, field.Height / 90);
        // An exactly row-aligned scroll can change only a badge on the far side of
        // a wide table. Preserve all the identical cells up to the real pane divider.
        for (var x = from; x > 0 && x < source.Width; x += sign)
        {
            if ((x & 127) == 0) token.ThrowIfCancellationRequested();
            var edges = 0;
            var total = 0;
            for (var y = field.Top; y < field.Bottom; y += step)
            {
                var i = y * stride + x;
                if (Difference(pixels[i - 1], pixels[i]) >= 12) edges++;
                total++;
            }
            if (edges >= total * .68) return x;
        }
        // With borderless lists a whole-row displacement leaves the repeated labels
        // unchanged. Look for the same vertical edges one measured step apart before
        // deciding to extend this area as a fixed panel.
        var edge = sign < 0 ? 0 : source.Width;
        var left = Math.Min(from, edge);
        var right = Math.Max(from, edge);
        var matched = 0;
        var samples = 0;
        var rowStep = Math.Max(1, (field.Height - advance) / 320);
        var columnStep = Math.Max(1, (right - left) / 128);
        for (var y = field.Top; y + advance + 1 < field.Bottom; y += rowStep)
        {
            token.ThrowIfCancellationRequested();
            for (var x = left; x < right; x += columnStep)
            {
                var i = y * stride + x;
                if (Difference(pixels[i], pixels[i + stride]) < 15) continue;
                var j = i + advance * stride;
                samples++;
                if (Difference(pixels[i], pixels[j]) + Difference(pixels[i + stride], pixels[j + stride]) <= 6) matched++;
            }
        }
        return samples >= 8 && matched >= samples * .93 ? edge : from;
    }

    private static int Seam(SKBitmap bitmap, int left, int right, ScrollField field, CancellationToken token)
    {
        if (right - left < 4) return 0;
        var pixels = MemoryMarshal.Cast<byte, uint>(bitmap.GetPixelSpan());
        var stride = bitmap.RowBytes / 4;
        var step = Math.Max(1, (right - left) / 480);
        var top = Math.Max(1, field.Top);
        var bottom = Math.Min(bitmap.Height - 1, field.Bottom);
        var best = double.MaxValue;
        var reference = 0;
        var energy = new double[bitmap.Height];
        for (var y = 1; y < bitmap.Height - 1; y++)
        {
            if ((y & 63) == 0) token.ThrowIfCancellationRequested();
            long along = 0, across = 0;
            for (var x = left; x < right; x += step)
            {
                var i = y * stride + x;
                across += Difference(pixels[i], pixels[i - stride]) + Difference(pixels[i], pixels[i + stride]);
                if (x != left) along += Difference(pixels[i], pixels[i - step]);
            }
            energy[y] = (along + 5d * across) * step / (right - left);
            var cost = energy[y] + Math.Abs(y - (top + bottom) * .5) / Math.Max(1, bottom - top);
            if (y < top || y >= bottom || cost >= best) continue;
            best = cost;
            reference = y;
        }
        if (reference == 0) return 0;
        // The quietest row in a single text line can still run through the middle of
        // a menu. Seek a longer gap matching the same background, even if the middle
        // viewport stops earlier. Never extend a full-width header or footer instead.
        var row = reference;
        var quiet = 0;
        best = double.MaxValue;
        for (var y = 1; y < bitmap.Height - 1; y++)
        {
            if (energy[y] > energy[reference] + .5) { quiet = 0; continue; }
            long difference = 0;
            for (var x = left; x < right; x += step)
                difference += Difference(pixels[y * stride + x], pixels[reference * stride + x]);
            var delta = (double)difference * step / (right - left);
            if (delta > 2) { quiet = 0; continue; }
            quiet = Math.Min(quiet + 1, 48);
            var cost = energy[y] + delta * 2 - quiet * .4 + Math.Abs(y / (double)bitmap.Height - .78) * 3;
            if (cost >= best) continue;
            best = cost;
            row = y;
        }
        return row;
    }

    public void Paint(SKCanvas canvas, SKBitmap source, int added)
    {
        if (added <= 0) return;
        if (LeftRow > 0) Extend(0, Left, LeftRow);
        if (RightRow > 0) Extend(Right, source.Width - Right, RightRow);

        void Extend(int x, int width, int split)
        {
            // Source mode keeps transparent pixels transparent even for manually picked frames.
            using var paint = new SKPaint { BlendMode = SKBlendMode.Src };
            Blit(0, split, 0, split);
            Blit(split, 1, split, added);
            Blit(split, source.Height - split, split + added, source.Height - split);
            void Blit(int y, int sourceHeight, int to, int height) => canvas.DrawBitmap(source,
                SKRect.Create(x, y, width, sourceHeight), SKRect.Create(x, to, width, height), Pixels.Sharp, paint);
        }
    }
}
