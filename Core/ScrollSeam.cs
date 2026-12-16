using System.Runtime.InteropServices;
using SkiaSharp;
using static Posyra.Framelet.Core.ScrollField;

namespace Posyra.Framelet.Core;

/// <summary>
/// Pick a source-row boundary inside the registered overlap. Costing a single pair of rows
/// can cut the middle of a glyph or accept a gap below a floating button. Inspect a band
/// on both sides and account for which side of the cut will retain each fixed control.
/// The output is always made of original pixels, without feathering or resampling text.
/// </summary>
internal static class ScrollSeam
{
    private readonly record struct Line(double Difference, double Detail, double Upper, double Lower);

    public static int Select(SKBitmap previous, SKBitmap current, int shift, ScrollField field,
        int start, int end, CancellationToken token)
    {
        var h = previous.Height;
        var delta = Math.Abs(shift);
        var common = h - delta;
        if (common < 4 || field.Width == 0) return (h - shift) / 2;
        // Work in reading order regardless of the direction in which the user scrolls.
        var from = shift > 0 ? previous : current;
        var to = shift > 0 ? current : previous;
        var top = MemoryMarshal.Cast<byte, uint>(from.GetPixelSpan());
        var bottom = MemoryMarshal.Cast<byte, uint>(to.GetPixelSpan());
        var origin = shift > 0 ? 0 : delta;
        start = Math.Clamp(start - origin, 0, common - 1);
        end = Math.Clamp(end - origin, start + 1, common);
        var span = end - start;
        var middle = (start + end) / 2;
        var stride = from.RowBytes / 4;
        var guard = Math.Clamp(common / 36, 2, 7);
        // A central patch of byte-identical rows can be committed verbatim. Do not
        // drift out toward a flat but unrelated toolbar in search of lower texture.
        if (span > guard * 3 && delta * 2L < h && Agree(top, bottom, stride, field, middle, guard, delta))
        {
            // A vertical stem or a block glyph may contain several identical scan
            // lines. Prefer nearby paper before using a byte-identical busy row.
            var radius = Math.Min(90, span / 3);
            for (var step = 0; step <= radius; step++)
            {
                var before = middle - step;
                var after = middle + step;
                if (Gutter(top, bottom, stride, field, before, delta)) return before + origin;
                if (step != 0 && Gutter(top, bottom, stride, field, after, delta)) return after + origin;
            }
            return middle + origin;
        }
        // Permit an adjacent blank gutter only for a very narrow, obstructed overlap.
        // Otherwise the endpoints verified by the matcher are hard limits.
        var margin = Math.Max(1, span / 6);
        var tight = delta * 2L > h && span <= Math.Max(32, h / 9);
        var pad = tight ? Math.Clamp(h / 16, 8, 96) : 0;
        // Large photographic overlaps do not need a full-resolution scan over their
        // entire height. Include adjacent gutters on sparse and very short overlaps.
        var low = Math.Max(0, Math.Max(start - pad, middle - 320));
        var high = Math.Min(common, Math.Min(end + pad, middle + 320));
        var lines = new Line[high - low];
        var lower = 0d;
        for (var y = low; y < high; y++)
        {
            if ((y & 31) == 0) token.ThrowIfCancellationRequested();
            var line = Inspect(top, bottom, field, stride, h, y, delta);
            lines[y - low] = line;
            lower += line.Lower;
        }

        var upper = 0d;
        var best = double.MaxValue;
        var bestY = middle;
        for (var y = low + 1; y < high; y++)
        {
            var n = y - low;
            upper += lines[n - 1].Upper;
            lower -= lines[n - 1].Lower;
            if (!tight && (y < start + margin || y >= end - margin)) continue;
            var local = 0d;
            for (var r = -guard; r < guard; r++)
            {
                var line = lines[Math.Clamp(n + r, 0, lines.Length - 1)];
                var weight = 1 - Math.Abs(r + .5) / guard;
                local += (line.Difference * 5 + line.Detail) * weight;
            }
            var distance = Math.Abs(y - middle) / (double)Math.Max(16, span);
            var outside = Math.Max(0, Math.Max(start - y, y - end));
            var cost = local / guard + .65 * distance + .04 * outside + 2 * (upper + lower);
            if (cost >= best) continue;
            best = cost;
            bestY = y;
        }
        return bestY + origin;
    }

    private static bool Gutter(ReadOnlySpan<uint> top, ReadOnlySpan<uint> bottom, int stride, ScrollField field,
        int y, int delta)
    {
        var from = field.Left;
        var to = field.Right;
        // Leave room for a few continuous vertical dividers and code block edges.
        for (var row = y - 1; row <= y; row++)
        {
            var source = row * stride;
            var last = bottom[source + from];
            var edges = 0;
            for (var x = from + 1; x < to; x++)
            {
                var current = bottom[source + x];
                if (current != last && Difference(current, last) >= 32 && ++edges > 4) return false;
                last = current;
            }
        }
        return Agree(top, bottom, stride, field, y, 2, delta);
    }

    private static bool Agree(ReadOnlySpan<uint> top, ReadOnlySpan<uint> bottom, int stride, ScrollField field,
        int y, int guard, int delta)
    {
        for (var r = y - guard; r < y + guard; r++)
        {
            var j = r * stride + field.Left;
            if (!top.Slice(j + delta * stride, field.Width).SequenceEqual(bottom.Slice(j, field.Width))) return false;
        }
        return true;
    }

    private static Line Inspect(ReadOnlySpan<uint> a, ReadOnlySpan<uint> b, ScrollField field, int stride, int h, int row, int delta)
    {
        var topY = row + delta;
        var step = Math.Max(1, field.Width / 1024);
        var error = 0d;
        var ink = 0d;
        int upper = 0, lower = 0;
        var begin = Math.Max(1, field.Left);
        var end = Math.Min(stride - 1, field.Right);
        for (var x = begin; x < end; x += step)
        {
            var j = row * stride + x;
            var i = j + delta * stride;
            var u = a[i];
            var v = b[j];
            var mismatch = Difference(u, v);
            var edgeA = Difference(u, a[i - 1]) + Difference(u, a[i + 1]);
            var edgeB = Difference(v, b[j - 1]) + Difference(v, b[j + 1]);
            var change = Difference(u, a[i - stride]) + (row > 0 ? Difference(v, b[j - stride]) : 0);
            ink += Math.Min(1d, (edgeA + edgeB + change) / 130d);
            if (mismatch <= 3) continue;
            error += Math.Min(1d, mismatch / 48d);
            // A matching viewport-space edge is attached to the window. A disappearing
            // control may occupy just a narrow lane, leaving the adjacent text aligned.
            if (mismatch < 18) continue;
            if (topY > h * .55 && edgeA >= 28 && (Difference(u, b[i]) <= 3 || topY > h * .74 && edgeB <= 3)) upper++;
            if (row < h * .45 && edgeB >= 28 && (Difference(v, a[j]) <= 3 || row < h * .26 && edgeA <= 3)) lower++;
        }
        // Limit any one row's influence. Horizontal rules and narrow fixed carets
        // cannot outweigh a clean word band simply by stretching across the window.
        var scale = Math.Max(1d, (end - begin) / (double)step / 180);
        return new(Math.Min(48, error / scale), Math.Min(16, ink / scale),
            Math.Min(1, upper / 4d), Math.Min(1, lower / 4d));
    }
}
