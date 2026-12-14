using System.Numerics;
using static Posyra.Framelet.Core.ScrollField;

namespace Posyra.Framelet.Core;

/// <summary>
/// Break ties between repeating rows using only patches that occur once in both
/// viewports at the same horizontal position. A small coloured ID can carry more
/// information than hundreds of identical dividers, checkboxes or menu labels.
/// </summary>
internal static class ScrollLandmarks
{
    private readonly record struct Detail(uint Center, uint Left, uint Right, uint Above, uint Below);
    private readonly record struct Position(int First, int Second);
    private struct Support
    {
        public int Count, Start, End;
        public ulong Columns, Rows;
        public void Add(int column, int row, int height)
        {
            if (Count++ == 0) Start = row;
            Start = Math.Min(Start, row);
            End = Math.Max(End, row);
            Columns |= 1UL << (column % 64);
            Rows |= 1UL << (row * 64 / height);
        }

        public readonly int Score => Count < 5 || End - Start < 18 || BitOperations.PopCount(Columns) < 2 ||
            BitOperations.PopCount(Rows) < 3 ? 0 : Count;
    }

    public static int Resolve(ReadOnlySpan<uint> a, ReadOnlySpan<uint> b, int width, int height, int stride,
        ScrollField field, int radius, CancellationToken token)
    {
        var top = Math.Max(2, field.Top - 2);
        var bottom = Math.Min(height - 2, field.Bottom + 2);
        var left = Math.Max(2, field.Left);
        var right = Math.Min(width - 2, field.Right);
        if (bottom <= top || right <= left) return 0;
        // Reuse one column of storage. Work is bounded by the number of scan lines,
        // independent of the number of proposed shifts or the stitched document size.
        var lookup = new Dictionary<Detail, Position>(bottom - top);
        var support = new Support[2 * radius + 1];
        var step = Math.Max(1, (right - left) / 200);
        for (var x = left; x < right; x += step)
        {
            token.ThrowIfCancellationRequested();
            lookup.Clear();
            for (var y = top; y < bottom; y++)
            {
                var i = y * stride + x;
                var key = new Detail(a[i], a[i - 2], a[i + 2], a[i - stride], a[i + stride]);
                if (Solid(key)) continue;
                if (!lookup.TryAdd(key, new(y, 0))) lookup[key] = default;
            }
            for (var y = top; y < bottom; y++)
            {
                var i = y * stride + x;
                var key = new Detail(b[i], b[i - 2], b[i + 2], b[i - stride], b[i + stride]);
                if (Solid(key) || !lookup.TryGetValue(key, out var hit) || hit.First == 0) continue;
                lookup[key] = hit.Second == 0 ? hit with { Second = y } : default;
            }
            foreach (var hit in lookup.Values)
            {
                if (hit.Second == 0) continue;
                var shift = hit.First - hit.Second;
                if (shift == 0 || Math.Abs(shift) > radius) continue;
                var i = hit.First * stride + x;
                var j = hit.Second * stride + x;
                if (Difference(a[i], b[i]) < 6 && Difference(a[j], b[j]) < 6) continue;
                support[shift + radius].Add((x - left) / step, hit.Second, height);
            }
        }
        int winner = 0, best = 0, alternative = 0;
        for (var i = 0; i < support.Length; i++)
        {
            var score = support[i].Score;
            if (score > best) { alternative = best; best = score; winner = i - radius; }
            else if (score > alternative) alternative = score;
        }
        return best > 2 * alternative ? winner : 0;
    }

    private static bool Solid(Detail patch) => patch.Center == patch.Left && patch.Center == patch.Right &&
        patch.Center == patch.Above && patch.Center == patch.Below;
}
