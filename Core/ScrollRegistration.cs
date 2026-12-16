using System.Numerics;
using static Posyra.Framelet.Core.ScrollField;

namespace Posyra.Framelet.Core;

/// <summary>
/// Resolve repeated page layouts using strips wide enough to contain a whole word or
/// number. An identical prefix, horizontal rule or repeated icon is not a landmark.
/// Each strip must be unique in both views. Only the strongest translation survives.
/// </summary>
internal static class ScrollRegistration
{
    // Nearest-neighbour backing scales can repeat every text scan line two
    // or three times. Treat an adjacent identical run as one landmark. The
    // same fingerprint elsewhere in either viewport still disqualifies it.
    private readonly record struct Rows(int A, int B = 0, int HeightA = 1, int HeightB = 0)
    {
        public Rows NextA(int y) => A > 0 && y == A + HeightA ? this with { HeightA = HeightA + 1 } : default;
        public Rows NextB(int y) => B == 0 ? this with { B = y, HeightB = 1 } :
            y == B + HeightB ? this with { HeightB = HeightB + 1 } : default;
    }
    private struct Vote
    {
        private int _top, _bottom, _count;
        private ulong _bands;
        public void Add(int y, int band)
        {
            if (_count++ == 0) _top = y;
            _top = Math.Min(_top, y);
            _bottom = Math.Max(_bottom, y);
            _bands |= 1UL << band;
        }
        public readonly int Score => _count < 6 || _bottom - _top < 5 ||
            BitOperations.PopCount(_bands) < 2 && _bottom - _top < 18 ? 0 : _count;
    }

    public static int Resolve(ReadOnlySpan<uint> a, ReadOnlySpan<uint> b, int height, int stride,
        ScrollField field, int radius, CancellationToken token)
    {
        var width = Math.Min(field.Width, Math.Clamp(field.Width / 10, 32, 128));
        if (width < 12) return 0;
        var step = Math.Max(1, Math.Max(width / 2, field.Width / 58));
        var rows = new Dictionary<ulong, Rows>(height);
        var votes = new Vote[2 * radius + 1];
        var band = 0;
        for (var x = field.Left; x <= field.Right - width; x += step, band++)
        {
            token.ThrowIfCancellationRequested();
            rows.Clear();
            for (var y = 0; y < height; y++)
            {
                if ((y & 1023) == 0) token.ThrowIfCancellationRequested();
                var key = Fingerprint(a.Slice(y * stride + x, width));
                if (key != 0 && !rows.TryAdd(key, new(y + 1))) rows[key] = rows[key].NextA(y + 1);
            }
            for (var y = 0; y < height; y++)
            {
                if ((y & 1023) == 0) token.ThrowIfCancellationRequested();
                var key = Fingerprint(b.Slice(y * stride + x, width));
                if (key == 0 || !rows.TryGetValue(key, out var hit) || hit.A == 0) continue;
                rows[key] = hit.NextB(y + 1);
            }
            foreach (var hit in rows.Values)
            {
                if (hit.B == 0 || hit.HeightA != hit.HeightB) continue;
                var shift = hit.A - hit.B;
                if (shift == 0 || Math.Abs(shift) > radius) continue;
                votes[shift + radius].Add(hit.B - 1, band);
            }
        }
        int winner = 0, best = 0, alternate = 0;
        for (var n = 0; n < votes.Length; n++)
        {
            var score = votes[n].Score;
            if (score > best) { alternate = best; best = score; winner = n - radius; }
            else alternate = Math.Max(alternate, score);
        }
        return best > alternate * 2 ? winner : 0;
    }

    private static ulong Fingerprint(ReadOnlySpan<uint> strip)
    {
        // The hash only nominates a candidate. Always verify on unquantized pixels.
        if (strip.IndexOfAnyExcept(strip[0]) < 0) return 0;
        ulong hash = 14695981039346656037UL;
        var edges = 0;
        var last = strip[0];
        for (var i = 0; i < strip.Length; i++)
        {
            var color = strip[i];
            if (last != color && Difference(last, color) >= 12) edges++;
            last = color;
            hash = unchecked((hash ^ (color & 0x00FEFEFE)) * 1099511628211UL);
        }
        return edges < 4 ? 0 : hash;
    }
}
