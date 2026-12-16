using System.Runtime.InteropServices;
using SkiaSharp;
using static Posyra.Framelet.Core.ScrollField;

namespace Posyra.Framelet.Core;

internal readonly record struct Rail(int Split, int Background, SKRectI[]? Crossing = null);

/// <summary>
/// A side panel has its own layout. Keep one copy of its original controls and extend a
/// quiet background line between them, including any vertical dividers. Do the two sides
/// independently: a left-hand navigation tree and a right-hand inspector rarely line up.
/// </summary>
internal readonly record struct ScrollSides(int Left, int Right, Rail LeftRail, Rail RightRail)
{
    public bool Active => LeftRail.Split > 0 || RightRail.Split > 0;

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
        // A card may span most of the first viewport. Give a continuous outer
        // divider priority over a weaker card edge inside the adjacent gutter.
        var candidate = -1;
        var quality = 0d;
        for (var x = from; x > 0 && x < source.Width; x += sign)
        {
            if ((x & 127) == 0) token.ThrowIfCancellationRequested();
            if (candidate >= 0 && Math.Abs(candidate - x) > 64) break;
            var edges = 0;
            var strength = 0;
            var total = 0;
            for (var y = field.Top; y < field.Bottom; y += step)
            {
                var i = y * stride + x;
                var contrast = Difference(pixels[i - 1], pixels[i]);
                if (contrast >= 12) edges++;
                strength += Math.Min(60, contrast);
                total++;
            }
            if (edges < total * .68) continue;
            var continuity = 0;
            var samplesAcrossHeight = 0;
            for (var y = 0; y < source.Height; y += Math.Max(1, source.Height / 60))
            {
                var index = y * stride + x;
                if (Difference(pixels[index - 1], pixels[index]) >= 12) continuity++;
                samplesAcrossHeight++;
            }
            var score = (edges + strength / 240d) / total + .3 * continuity / samplesAcrossHeight;
            if (score >= 1.545) return x;
            if (score <= quality) continue;
            candidate = x;
            quality = score;
        }
        if (candidate >= 0) return candidate;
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

    private static Rail Seam(SKBitmap bitmap, int left, int right, ScrollField field, CancellationToken token)
    {
        if (right - left < 4) return default;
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
        if (reference == 0) return default;
        // In a short pane the largest blank gap can lie below the last button.
        // Anchor a broad, distinct bottom control at the end, preserving its inset.
        var band = 0;
        var margin = Math.Min(108, bitmap.Height / 5);
        for (var y = bitmap.Height - 1; y > bitmap.Height * .62; y--)
        {
            if ((y & 63) == 0) token.ThrowIfCancellationRequested();
            var changed = 0;
            for (var x = left; x < right; x += step)
                if (Difference(pixels[y * stride + x], pixels[reference * stride + x]) >= 16) changed++;
            if (changed * step >= (right - left) * .62) { band++; continue; }
            if (band >= 6 && band < bitmap.Height / 4)
                return new(y + 1, reference, FindCrossings(pixels, stride, left, right, y + 1, reference, band));
            if (bitmap.Height - y > margin) break;
            band = 0;
        }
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
        return new(row, row);
    }

    // A small pane can leave no empty row between a caret or a thin rule and a
    // bottom button. Keep the stroke connected to the upper content. Only separate
    // it where the same solid footer colour is visible on both sides and below.
    private static SKRectI[]? FindCrossings(ReadOnlySpan<uint> pixels, int stride, int left, int right,
        int split, int reference, int band)
    {
        List<SKRectI>? parts = null;
        var row = split * stride;
        for (var x = left + 1; x < right - 1; x++)
        {
            var value = pixels[row + x];
            if (value != pixels[row - stride + x] || value == pixels[reference * stride + x] ||
                value == pixels[row + x - 1]) continue;
            var end = x + 1;
            while (end < right && pixels[row + end] == value && pixels[row - stride + end] == value) end++;
            if (end == right || end - x > 6) continue;
            var fill = pixels[row + x - 1];
            if (fill != pixels[row + end] || fill == value || fill == pixels[row - stride + x - 1] ||
                pixels[row - stride + x - 1] != pixels[reference * stride + x - 1] ||
                pixels[row - stride + end] != pixels[reference * stride + end]) continue;
            var depth = 0;
            var stable = true;
            while (depth < Math.Min(16, band) && stable)
            {
                var at = row + depth * stride;
                if (pixels[at + x - 1] != fill || pixels[at + end] != fill) { stable = false; break; }
                var finished = pixels[at + x] == fill;
                for (var i = x; i < end; i++) stable &= pixels[at + i] == (finished ? fill : value);
                if (finished) break;
                depth++;
            }
            if (stable && depth > 0 && depth < Math.Min(16, band))
                (parts ??= []).Add(new(x, split, end, split + depth));
            x = end - 1;
        }
        return parts?.ToArray();
    }

    public void Paint(SKCanvas canvas, SKBitmap source, int added, bool reduced = false)
    {
        if (added <= 0) return;
        var sampling = reduced ? Pixels.Smooth : Pixels.Sharp;
        if (LeftRail.Split > 0) Extend(0, Left, LeftRail);
        if (RightRail.Split > 0) Extend(Right, source.Width - Right, RightRail);

        void Extend(int x, int width, Rail rail)
        {
            var split = rail.Split;
            // Source mode keeps transparent pixels transparent even for manually picked frames.
            using var paint = new SKPaint { BlendMode = SKBlendMode.Src };
            Blit(0, split, 0, split);
            Blit(rail.Background, 1, split, added);
            Blit(split, source.Height - split, split + added, source.Height - split);
            if (rail.Crossing is { } parts)
            {
                foreach (var area in parts)
                {
                    var original = SKRect.Create(area.Left, area.Top, area.Width, area.Height);
                    var footer = SKRect.Create(area.Left, area.Top + added, area.Width, area.Height);
                    canvas.DrawBitmap(source, SKRect.Create(area.Left, area.Bottom, area.Width, 1), footer, sampling, paint);
                    canvas.DrawBitmap(source, original, original, sampling, paint);
                }
            }
            void Blit(int y, int sourceHeight, int to, int height) => canvas.DrawBitmap(source,
                SKRect.Create(x, y, width, sourceHeight), SKRect.Create(x, to, width, height), sampling, paint);
        }
    }
}
