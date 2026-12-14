using System.Numerics;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace Posyra.Framelet.Core;

/// <summary>
/// Changed support in viewport coordinates, excluding isolated blinks, badges and scroll thumbs.
/// Separate a narrow scrolling pane before sampling anchors. A fixed 54-column grid over a whole
/// display can miss a perfectly readable little inspector or a dropdown almost completely.
/// </summary>
internal readonly record struct ScrollField(int Left, int Right, int Top, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;

    public ScrollField Include(ScrollField other) => Width <= 0 ? other : other.Width <= 0 ? this :
        new(Math.Min(Left, other.Left), Math.Max(Right, other.Right), Math.Min(Top, other.Top), Math.Max(Bottom, other.Bottom));

    private struct Column
    {
        public int First, Last, Count;
        public ulong Rows;
        public void Add(int row, int height)
        {
            if (Count++ == 0) First = row;
            Last = row;
            Rows |= 1UL << (row * 64 / height);
        }
    }

    internal static int Difference(uint a, uint b) => Math.Abs((int)(a & 255) - (int)(b & 255)) +
        Math.Abs((int)((a >> 8) & 255) - (int)((b >> 8) & 255)) + Math.Abs((int)((a >> 16) & 255) - (int)((b >> 16) & 255));

    // Thin rules, nested scroll indicators and code guides cannot establish motion
    // by themselves. After the page has proved its shift, protect narrow details that
    // actually share it, including ones that were absent from the first viewport.
    public ScrollField IncludeAlignedEdges(SKBitmap previous, SKBitmap current, int shift, CancellationToken token)
    {
        if (Width == 0 || Left == 0 && Right == previous.Width) return this;
        var a = MemoryMarshal.Cast<byte, uint>(previous.GetPixelSpan());
        var b = MemoryMarshal.Cast<byte, uint>(current.GetPixelSpan());
        var stride = current.RowBytes / 4;
        var start = 1 + Math.Max(0, -shift);
        var end = current.Height - 1 - Math.Max(0, shift);
        var left = Extend(a, b, stride, shift, start, end, Left, Math.Max(0, Left - 160), -1, token);
        var right = Extend(a, b, stride, shift, start, end, Right, Math.Min(current.Width, Right + 160), 1, token);
        return this with { Left = left, Right = right };
    }

    private static int Extend(ReadOnlySpan<uint> a, ReadOnlySpan<uint> b, int stride, int shift,
        int start, int end, int from, int to, int direction, CancellationToken token)
    {
        var boundary = from;
        var span = 0;
        for (var edge = from; edge != to; edge += direction)
        {
            if ((edge & 31) == 0) token.ThrowIfCancellationRequested();
            var x = direction < 0 ? edge - 1 : edge;
            var moving = false;
            for (var y = start; y < end; y++)
            {
                var j = y * stride + x;
                var i = j + shift * stride;
                if (a[j] == b[j] && a[i] == b[i]) continue;
                if (Difference(a[i], b[j]) > 3 || Math.Max(Difference(a[j], b[j]), Difference(a[i], b[i])) < 6) continue;
                if (Difference(b[j], b[j - stride]) + Difference(b[j], b[j + stride]) < 6) continue;
                if (Difference(a[i - stride], b[j - stride]) + Difference(a[i + stride], b[j + stride]) > 6) continue;
                moving = true;
                break;
            }
            if (moving) { span++; continue; }
            // An unrelated animated icon can momentarily travel at the same speed.
            // Wide motion was already handled by Scan; only restore thin accents here.
            if (span is > 0 and <= 6) boundary = edge;
            span = 0;
        }
        return span is > 0 and <= 6 ? to : boundary;
    }

    public static ScrollField Scan(SKBitmap previous, SKBitmap current, CancellationToken token)
    {
        var width = current.Width;
        var height = current.Height;
        var a = MemoryMarshal.Cast<byte, uint>(previous.GetPixelSpan());
        var b = MemoryMarshal.Cast<byte, uint>(current.GetPixelSpan());
        var stride = current.RowBytes / 4;
        var columns = new Column[width];
        var changed = new bool[width];
        var step = Math.Max(1, height / 1300);
        for (var y = 0; y < height; y += step)
        {
            if (y % (step * 64) == 0) token.ThrowIfCancellationRequested();
            var index = y * stride;
            for (var x = 0; x < width; x++, index++)
            {
                if (a[index] == b[index]) continue;
                changed[x] = true;
                if (Difference(a[index], b[index]) >= 6) columns[x].Add(y, height);
            }
        }
        var field = default(ScrollField);
        var gap = Math.Clamp(width / 200, 4, 12);
        var icon = Math.Clamp(Math.Min(width, height) / 3, 9, 66);
        for (var x = 0; x < width;)
        {
            if (columns[x].Count == 0) { x++; continue; }
            var left = x;
            var right = x;
            var top = height;
            var bottom = 0;
            var populated = 0;
            ulong rows = 0;
            for (; x < width && x <= right + gap; x++)
            {
                ref var c = ref columns[x];
                if (c.Count == 0) continue;
                top = Math.Min(top, c.First);
                bottom = Math.Max(bottom, Math.Min(height, c.Last + step));
                rows |= c.Rows;
                right = x + 1;
                populated++;
            }
            // A blinking cursor, spinner, clock or translating scrollbar can have very
            // strong edges. Do not accept its displacement on behalf of a whole page.
            var activeRows = BitOperations.PopCount(rows);
            var clusters = BitOperations.PopCount(rows & ~(rows << 1));
            var occupied = activeRows * height / 64;
            // The leading and trailing halves of a dragged thumb may be far apart.
            // Distinguish them from small row identifiers distributed through a list.
            if (populated <= 3 || right - left <= Math.Min(14, width / 24) && clusters <= 2) continue;
            if (right - left < icon && (bottom - top < icon || activeRows < 3 ||
                clusters == 2 && occupied <= icon * 3 / 2)) continue;
            field = field.Include(new(left, right, top, bottom));
        }
        if (field.Width == 0) return field;
        // Do not cut a shadow at the motion threshold. Include the last low-alpha
        // pixels adjacent to a confident edge, but not unrelated distant animation.
        var l = field.Left;
        var r = field.Right;
        while (l > 0 && field.Left - l < 12 && changed[l - 1]) l--;
        while (r < width && r - field.Right < 12 && changed[r]) r++;
        return field with { Left = l, Right = r };
    }
}
