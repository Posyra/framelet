using System.Runtime.InteropServices;
using SkiaSharp;

namespace Posyra.Framelet.Core;

internal enum JoinState { Added, Unchanged, Uncertain, Limit, Resized }

/// <summary>
/// Matches a manually scrolled viewport against its last accepted frame. Candidate offsets are ranked by
/// distributed horizontal samples. A second, denser pass rejects ambiguous, animated or unrelated content.
/// Stores the first page plus only newly revealed horizontal strips and a single comparison frame.
/// </summary>
internal sealed class ScrollJoiner : IDisposable
{
    public int Width => _first.Width;
    public int Height { get; private set; }
    public int Count => _strips.Count + 1;

    private readonly SKBitmap _first;
    private readonly List<SKBitmap> _strips = [];
    private readonly int _limit;
    private SKBitmap _previous;
    private int _footer;

    public ScrollJoiner(SKBitmap first, int limit)
    {
        Pixels.Validate(first.Width, first.Height);
        _first = _previous = first;
        _limit = limit;
        Height = first.Height;
    }

    public JoinState Append(SKBitmap next, CancellationToken token = default)
    {
        if (Count >= _limit) return JoinState.Limit;
        if (next.Width != _previous.Width || next.Height != _previous.Height || next.ColorType != SKColorType.Bgra8888 || next.ColorType != _previous.ColorType)
            return JoinState.Resized;
        var height = next.Height;
        var a = MemoryMarshal.Cast<byte, uint>(_previous.GetPixelSpan());
        var b = MemoryMarshal.Cast<byte, uint>(next.GetPixelSpan());
        var stride = next.RowBytes / 4;
        if (_previous.RowBytes != next.RowBytes || height < 48 || Width < 48) return JoinState.Uncertain;
        if (a.SequenceEqual(b)) return JoinState.Unchanged;
        var header = StaticRows(a, b, stride, Width, height, false);
        var footer = _strips.Count == 0 ? StaticRows(a, b, stride, Width, height, true) : _footer;
        var content = height - header - footer;
        var minimumOverlap = Math.Max(22, content / 6);
        var best = double.MaxValue;
        var second = double.MaxValue;
        var shift = -1;
        var evidence = 0;
        for (var offset = 0; offset <= content - minimumOverlap; offset++)
        {
            if ((offset & 31) == 0) token.ThrowIfCancellationRequested();
            var score = Score(a, b, stride, Width, header, content - offset, offset, 24, 20, out var detail);
            if (score < best)
            {
                if (Math.Abs(offset - shift) > 2) second = best;
                best = score;
                shift = offset;
                evidence = detail;
            }
            else if (Math.Abs(offset - shift) > 2 && score < second) second = score;
        }
        if (shift is >= 0 and <= 1 && best < 2.2) return JoinState.Unchanged;
        if (shift < 2 || best > 9 || evidence < 3 || second <= best + .16) return JoinState.Uncertain;
        var dense = Score(a, b, stride, Width, header, content - shift, shift, 95, 55, out var support);
        if (dense > 7 || support < 4) return JoinState.Uncertain;
        if (Height + shift > Pixels.MaxEdge || (long)Width * (Height + shift) > Pixels.MaxPixels) return JoinState.Limit;
        _footer = footer;
        using var snapshot = SKImage.FromBitmap(next);
        var strip = Renderer.Flatten(snapshot, new(new(0, height - footer - shift, Width, shift), []));
        _strips.Add(strip);
        if (_previous != _first) _previous.Dispose();
        _previous = next.Copy();
        _previous.SetImmutable();
        Height += shift;
        return JoinState.Added;
    }

    private static int StaticRows(ReadOnlySpan<uint> a, ReadOnlySpan<uint> b, int stride, int w, int h, bool fromBottom)
    {
        var stable = 0;
        for (; stable < h / 5; stable++)
        {
            var y = fromBottom ? h - 1 - stable : stable;
            var changed = 0;
            for (var j = 1; j <= 48; j++)
            {
                var i = y * stride + j * w / 50;
                if (Difference(a[i], b[i]) > 18) changed++;
            }
            if (changed >= 2) break;
        }
        return stable;
    }

    private static double Score(ReadOnlySpan<uint> a, ReadOnlySpan<uint> b, int stride, int width, int top, int n,
        int offset, int rowCount, int colCount, out int detailed)
    {
        var rows = Math.Min(rowCount, n);
        var total = 0L;
        detailed = 0;
        for (var row = 0; row < rows; row++)
        {
            var y = top + (int)((row + .5) * n / rows);
            var sum = 0;
            var activity = 0;
            var previous = 0u;
            for (var col = 0; col < colCount; col++)
            {
                // Vary x by row so aligned white spaces in a table cannot dominate the result.
                var x = (int)(width * (.034 + .91 * (col + ((row * 13) % 17) / 17d) / colCount));
                var index = y * stride + x;
                var first = a[index + offset * stride];
                sum += Math.Min(210, Difference(first, b[index]));
                if (col > 0 && Difference(first, previous) > 25) activity++;
                previous = first;
            }
            if (activity >= 1) detailed++;
            total += sum;
        }
        return total / (3d * rows * colCount);
    }

    private static int Difference(uint a, uint b) => Math.Abs((int)(a & 255) - (int)(b & 255)) +
        Math.Abs((int)((a >> 8) & 255) - (int)((b >> 8) & 255)) + Math.Abs((int)((a >> 16) & 255) - (int)((b >> 16) & 255));

    public SKBitmap Finish()
    {
        var result = Pixels.New(Width, Height);
        using (var canvas = new SKCanvas(result))
        {
            var y = _first.Height - _footer;
            var page = SKRect.Create(Width, y);
            canvas.DrawBitmap(_first, page, page, Pixels.Sharp);
            foreach (var strip in _strips)
            {
                canvas.DrawBitmap(strip, 0, y, Pixels.Sharp);
                y += strip.Height;
            }
            if (_footer > 0) canvas.DrawBitmap(_previous, SKRect.Create(0, _previous.Height - _footer, Width, _footer),
                SKRect.Create(0, y, Width, _footer), Pixels.Sharp);
        }
        result.SetImmutable();
        return result;
    }

    public void Dispose()
    {
        if (_previous != _first) _previous.Dispose();
        _first.Dispose();
        foreach (var part in _strips) part.Dispose();
        _strips.Clear();
    }
}
