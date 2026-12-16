using System.Runtime.InteropServices;
using SkiaSharp;
using static Posyra.Framelet.Core.ScrollField;

namespace Posyra.Framelet.Core;

/// <summary>A signed translation, with the seam expressed in the incoming frame's coordinate space.</summary>
internal readonly record struct ScrollMatch(int Shift, int Seam, int Confidence, ScrollField Field = default);

/// <summary>
/// Vote with textured, moving patches in independent parts of the viewport. Verify promising translations
/// against the moving pixels only. A seam through a shared interior keeps sticky and translucent UI at the ends.
/// </summary>
internal static class ScrollAlignment
{
    private readonly record struct Patch(int X, int Y, int Strength);
    private readonly record struct Evidence(int Shift, double Score, int Start, int End, int Good, int Tested);
    private const int Columns = 54;

    public static ScrollMatch? Measure(SKBitmap previous, SKBitmap next, CancellationToken token)
    {
        var width = previous.Width;
        var height = previous.Height;
        var a = MemoryMarshal.Cast<byte, uint>(previous.GetPixelSpan());
        var b = MemoryMarshal.Cast<byte, uint>(next.GetPixelSpan());
        var stride = previous.RowBytes / 4;
        if (a.SequenceEqual(b)) return new(0, 0, 100);
        if (width < 12 || height < 18) return null;
        var field = ScrollField.Scan(previous, next, token);
        if (field.Width == 0) return new(0, 0, 100);
        var patches = FindPatches(a, b, width, height, stride, field, token, out var motion);
        if (motion < 3) return new(0, 0, 100);
        if (patches.Count < 4) return null;
        var minimum = Math.Clamp(field.Height / 14, 10, 76);
        var radius = height - minimum;
        var votes = new double[2 * radius + 1];
        var horizontalDetail = 0;
        // Each anchor can support more than one offset (tables, equal icons, line spacing).
        // Keep competing peaks until the independent verification pass.
        foreach (var p in patches)
        {
            token.ThrowIfCancellationRequested();
            var low = Math.Max(2, p.Y - radius);
            var high = Math.Min(height - 3, p.Y + radius);
            var j = p.Y * stride + p.X;
            if (Difference(b[j], b[j - 2]) + Difference(b[j], b[j + 2]) >= 9) horizontalDetail++;
            for (var y = low; y <= high; y++)
            {
                var shift = y - p.Y;
                if (shift == 0) continue;
                var i = y * stride + p.X;
                var error = Difference(a[i], b[j]);
                if (error > 96) continue;
                error += Difference(a[i - 2 * stride], b[j - 2 * stride]) + Difference(a[i + 2 * stride], b[j + 2 * stride]);
                if (error > 204) continue;
                error += Difference(a[i - 2], b[j - 2]) + Difference(a[i + 2], b[j + 2]);
                if (error <= Math.Min(285, p.Strength / 2))
                    votes[shift + radius] += 1.0 / (1 + error * .04);
            }
        }
        Span<int> candidates = stackalloc int[14];
        Span<double> scores = stackalloc double[candidates.Length];
        scores.Clear();
        var count = 0;
        for (var i = 0; i < votes.Length; i++)
        {
            var score = votes[i];
            if (score < 2 || i > 0 && score < votes[i - 1] || i + 1 < votes.Length && score < votes[i + 1]) continue;
            var slot = Math.Min(count, candidates.Length - 1);
            if (count == candidates.Length && score <= scores[slot]) continue;
            while (slot > 0 && scores[slot - 1] < score)
            {
                scores[slot] = scores[slot - 1];
                candidates[slot] = candidates[slot - 1];
                slot--;
            }
            scores[slot] = score;
            candidates[slot] = i - radius;
            count = Math.Min(candidates.Length, count + 1);
        }
        Evidence best = default;
        Evidence alternate = default;
        foreach (var shift in candidates[..count])
        {
            token.ThrowIfCancellationRequested();
            var entry = Verify(a, b, width, height, stride, field, shift, horizontalDetail < 4, token);
            if (entry.Good < 4 || entry.End - entry.Start < Math.Max(6, minimum / 2)) continue;
            // Broad blurred regions can agree on an approximate step for many rows.
            // Require support from the independent high-detail landmark vote as well.
            entry = entry with { Score = entry.Score * (.6 + .4 * Math.Sqrt(votes[shift + radius] / scores[0])) };
            if (entry.Score > best.Score)
            {
                if (Math.Abs(shift - best.Shift) > 1) alternate = best;
                best = entry;
            }
            else if (entry.Score > alternate.Score && Math.Abs(shift - best.Shift) > 1) alternate = entry;
        }
        var ambiguous = best.Score < 4 || best.Good < best.Tested * .53 || alternate.Score > best.Score * .93;
        var partial = best.Good < best.Tested * .88;
        if (ambiguous || partial || alternate.Score > best.Score * .48)
        {
            var words = ScrollRegistration.Resolve(a, b, height, stride, field, radius, token);
            if (words != 0)
            {
                var clear = Verify(a, b, width, height, stride, field, words, horizontalDetail < 4, token);
                if (clear.Good >= 5 && clear.Good >= clear.Tested * .75 && clear.Score >= 5 && clear.End - clear.Start >= 6 &&
                    !ConflictingInk(a, b, width, stride, field, clear, token))
                    return new(words, ScrollSeam.Select(previous, next, clear.Shift, field, clear.Start, clear.End, token),
                        Math.Clamp((int)Math.Round(97d * clear.Good / clear.Tested), 1, 100), field);
            }
            // A full-line displacement may lose the first vote to an alias. Search
            // beyond the shortlist, then still demand broad agreement from the page.
            var shift = ScrollLandmarks.Resolve(a, b, width, height, stride, field, radius, token);
            if (shift != 0)
            {
                var unique = Verify(a, b, width, height, stride, field, shift, horizontalDetail < 4, token);
                if (unique.Good >= 4 && unique.Good >= unique.Tested * .82 && unique.Score >= 4 &&
                    unique.End - unique.Start >= Math.Max(6, minimum / 2) &&
                    !ConflictingInk(a, b, width, stride, field, unique, token))
                    return new(shift, ScrollSeam.Select(previous, next, unique.Shift, field, unique.Start, unique.End, token),
                        Math.Clamp((int)Math.Round(93d * unique.Good / unique.Tested), 1, 100), field);
            }
            if (ambiguous || partial && alternate.Score > best.Score * .34 ||
                ConflictingInk(a, b, width, stride, field, best, token)) return null;
        }
        var seam = ScrollSeam.Select(previous, next, best.Shift, field, best.Start, best.End, token);
        var confidence = (int)Math.Round(100 * (best.Good / (double)best.Tested) * (1 - .28 * alternate.Score / best.Score));
        return new(best.Shift, seam, Math.Clamp(confidence, 1, 100), field);
    }

    // Repeated code and table layouts may vote for a whole-line alias. Their
    // common labels can dominate a sparse row score even when identifiers and
    // values disagree. Check the moving strokes inside the matched interval.
    // Ignore isolated changes (a caret, spinner or badge) and blank paper.
    private static bool ConflictingInk(ReadOnlySpan<uint> a, ReadOnlySpan<uint> b, int width, int stride,
        ScrollField field, Evidence candidate, CancellationToken token)
    {
        var left = Math.Max(2, field.Left);
        var right = Math.Min(width - 2, field.Right);
        var dx = Math.Max(1, (right - left) / 512);
        var dy = Math.Max(1, (candidate.End - candidate.Start) / 512);
        int disputed = 0, textured = 0, first = -1, last = -1;
        for (var y = candidate.Start; y < candidate.End; y += dy)
        {
            token.ThrowIfCancellationRequested();
            int observed = 0, inconsistent = 0;
            for (var x = left + y % dx; x < right; x += dx)
            {
                var j = y * stride + x;
                var i = j + candidate.Shift * stride;
                if (Difference(a[j], b[j]) < 12 && Difference(a[i], b[i]) < 12) continue;
                var edge = Difference(a[i], a[i - 2]) + Difference(a[i], a[i + 2]) +
                           Difference(b[j], b[j - 2]) + Difference(b[j], b[j + 2]);
                if (edge < 96) continue;
                observed++;
                if (Difference(a[i], b[j]) <= 96) continue;
                // A scrolling viewport may snap one text lane to an adjacent
                // pixel. Accept the same stroke one pixel either way only if
                // its neighbours also agree, not merely the paper behind it.
                if (!SameStroke(a, i - 1, b, j) && !SameStroke(a, i + 1, b, j)) inconsistent++;
            }
            if (observed < 4) continue;
            textured++;
            if (inconsistent < 3 || inconsistent * 8 < observed) continue;
            if (first < 0) first = y;
            last = y;
            disputed++;
        }
        return disputed >= 6 && disputed * 4 > textured && last - first >= 28;

        static bool SameStroke(ReadOnlySpan<uint> a, int i, ReadOnlySpan<uint> b, int j) =>
            Difference(a[i], b[j]) <= 12 && Difference(a[i - 1], b[j - 1]) <= 12 && Difference(a[i + 1], b[j + 1]) <= 12;
    }

    private static List<Patch> FindPatches(ReadOnlySpan<uint> a, ReadOnlySpan<uint> b, int w, int h, int stride,
        ScrollField field, CancellationToken token, out int motion)
    {
        // Distribute the strongest points across rows and columns. A moving caret,
        // clock, animated avatar or scrollbar cannot collect all the votes.
        var start = Math.Max(2, field.Top);
        var end = Math.Min(h - 2, field.Bottom);
        var left = Math.Max(2, field.Left);
        var right = Math.Min(w - 2, field.Right);
        var bands = Math.Clamp(end - start, 0, 88);
        var result = new List<Patch>(bands * 4);
        motion = 0;
        if (right <= left) return result;
        Span<Patch> row = stackalloc Patch[4];
        for (var band = 0; band < bands; band++)
        {
            token.ThrowIfCancellationRequested();
            row.Clear();
            var top = start + band * (end - start) / bands;
            var bottom = start + (band + 1) * (end - start) / bands;
            var step = Math.Max(1, (bottom - top) / 12);
            for (var y = top; y < bottom; y += step)
            {
                for (var col = 0; col < 56; col++)
                {
                    var x = left + (int)((col + (y * 17 + col * 11) % 23 / 23d) * (right - left) / 56);
                    var i = y * stride + x;
                    var change = Difference(a[i], b[i]);
                    if (change < 6) continue;
                    motion++;
                    var contrast = Difference(b[i], b[i - 2 * stride]) + Difference(b[i], b[i + 2 * stride]) +
                        Difference(b[i], b[i - 2]) + Difference(b[i], b[i + 2]);
                    if (contrast < 9) continue;
                    var strength = Math.Min(400, contrast) + Math.Min(180, change);
                    ref var cell = ref row[col / 14];
                    if (cell.Strength < strength) cell = new(x, y, strength);
                }
            }
            foreach (var p in row) if (p.Strength > 0) result.Add(p);
        }
        return result;
    }

    private static Evidence Verify(ReadOnlySpan<uint> a, ReadOnlySpan<uint> b, int width, int height, int stride,
        ScrollField field, int shift, bool verticalOnly, CancellationToken token)
    {
        // A chart made of full-width horizontal bands may only have vertical edges.
        var guard = verticalOnly ? 2 : 0;
        var start = Math.Max(0, -shift) + guard;
        var limit = height - Math.Max(0, shift) - guard;
        var step = Math.Max(1, (limit - start) / 3000);
        // Maximum-scoring contiguous span. Mismatched edges can be taller than
        // the moving content. Unchanged rows inside sparse text get no vote either way.
        double sum = 0, best = 0;
        var top = start;
        var good = 0;
        var tested = 0;
        var chosen = new Evidence(shift, 0, 0, 0, 0, 0);
        for (var y = start; y < limit; y += step)
        {
            if ((y - start) % (step * 128) == 0) token.ThrowIfCancellationRequested();
            var moved = 0;
            var aligned = 0;
            var accuracy = 0d;
            var sharp = 0;
            var baseIndex = y * stride;
            for (var c = 0; c < Columns; c++)
            {
                var x = field.Left + (int)((c + ((y * 7 + c * 13) % 19 + .5) / 19) * field.Width / Columns);
                var j = baseIndex + x;
                var i = j + shift * stride;
                var movement = Math.Max(Difference(a[j], b[j]), Difference(a[i], b[i]));
                if (movement < 6) continue;
                var left = verticalOnly ? -2 * stride : Math.Max(-x, -2);
                var right = verticalOnly ? 2 * stride : Math.Min(width - 1 - x, 2);
                // Aligned paper in the gaps between two lines is weak evidence. Compare
                // the local ink pattern so an integral line pitch cannot win by matching
                // the white space around completely different glyphs.
                var contrast = Difference(a[i + left], a[i]) + Difference(a[i + right], a[i]) +
                    Difference(b[j + left], b[j]) + Difference(b[j + right], b[j]);
                if (contrast < 9) continue;
                moved++;
                var error = Difference(a[i], b[j]) + Difference(a[i + left], b[j + left]) + Difference(a[i + right], b[j + right]);
                if (error > 156 || error > movement * 2 || movement < 24 && error * 2 >= movement) continue;
                aligned++;
                if (error <= 3 || contrast >= 126) sharp++;
                accuracy += 1.0 / (1 + error * .057);
            }
            if (moved == 0) continue;
            // A solid fixed header has no moving texture. Start the seam search at
            // the first supporting line, not at the top of a blank leading run.
            if (sum == 0) top = y;
            var supported = aligned >= Math.Max(1, moved * .54);
            tested++;
            if (supported) good++;
            var density = Math.Min(1, moved / 6d);
            // A translucent footer can keep a blurred copy of many repeated lines.
            // A short stretch of clear registration should beat a much taller soft echo.
            var precision = sharp / (double)moved;
            sum += supported ? (.18 + accuracy / moved * 1.24 + .72 * precision) * (.58 + .42 * density) : -.48 - .38 * density;
            if (sum <= 0)
            {
                sum = 0;
                tested = good = 0;
            }
            else if (sum > best)
            {
                best = sum;
                chosen = new(shift, best, top, y + 1, good, tested);
            }
        }
        return chosen;
    }

    // Manual adjustment chooses a displacement, not a cut line. When the user
    // corrects the distance, still find the clear interior in the original pixels.
    public static ScrollMatch Manual(SKBitmap previous, SKBitmap next, int shift, CancellationToken token)
    {
        var h = previous.Height;
        var w = previous.Width;
        var field = ScrollField.Scan(previous, next, token);
        if (field.Width == 0 || h - Math.Abs(shift) < 6) return new(shift, (h - shift) / 2, 0, field);
        var a = MemoryMarshal.Cast<byte, uint>(previous.GetPixelSpan());
        var b = MemoryMarshal.Cast<byte, uint>(next.GetPixelSpan());
        var matches = Verify(a, b, w, h, previous.RowBytes / 4, field, shift, false, token);
        var low = matches.Good > 3 ? matches.Start : Math.Max(0, -shift);
        var high = matches.Good > 3 ? matches.End : h - Math.Max(0, shift);
        return new(shift, ScrollSeam.Select(previous, next, shift, field, low, high, token), 0, field);
    }
}
