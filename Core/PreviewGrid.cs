using System.Runtime.InteropServices;
using SkiaSharp;

namespace Posyra.Framelet.Core;

/// <summary>
/// One bilinear grid for a downscaled BGRA page, regardless of how it was cut.
/// At a band boundary the destination row doubles as the saved first sample.
/// Only output pixels are read, without keeping a second full page or band.
/// </summary>
internal sealed class PreviewGrid
{
    private readonly SKBitmap _output;
    private readonly SKSizeI _size;
    private readonly Sample[] _columns;
    private int _read, _written;

    public static SKBitmap CreateBuffer(SKSizeI size)
    {
        var ratio = Math.Min(1, Math.Min(4096d / Math.Max(size.Width, size.Height), Math.Sqrt(4194304d / size.Width / size.Height)));
        return Pixels.New(Math.Max(1, (int)Math.Round(size.Width * ratio)), Math.Max(1, (int)Math.Round(size.Height * ratio)));
    }

    public PreviewGrid(SKSizeI size, SKBitmap output)
    {
        if (output.Width > size.Width || output.Height > size.Height || output.ColorType != SKColorType.Bgra8888)
            throw new ArgumentException("Expected a reduced BGRA preview.", nameof(output));
        _size = size;
        _output = output;
        _columns = new Sample[output.Width];
        for (var x = 0; x < _columns.Length; x++) _columns[x] = At(x, size.Width, output.Width);
    }

    private readonly record struct Sample(int Left, int Right, uint Weight);

    // Pixel centres in full document coordinates. An integer numerator keeps the
    // same sampling phase even at the far end of a multi-million-row page.
    private static Sample At(int index, int source, int target)
    {
        var offset = (2L * index + 1) * source - target;
        var step = 2L * target;
        var first = (int)(offset / step);
        var amount = (uint)((offset % step * 256 + target) / step);
        return new(first, amount == 0 ? first : first + 1, amount);
    }

    private static uint Mix(uint a, uint b, uint weight)
    {
        const uint mask = 0x00ff00ff;
        var rest = 256 - weight;
        var low = (a & mask) * rest + (b & mask) * weight + 0x00800080;
        var high = ((a >> 8) & mask) * rest + ((b >> 8) & mask) * weight + 0x00800080;
        return ((low >> 8) & mask) | (high & 0xff00ff00);
    }

    private static Span<uint> Row(SKBitmap pixels, int y) =>
        MemoryMarshal.Cast<byte, uint>(pixels.GetPixelSpan(0, y)[..(pixels.Width * 4)]);

    public void Add(SKBitmap source, int start, int count)
    {
        if (count < 1) return;
        if (source.Width != _size.Width || source.ColorType != SKColorType.Bgra8888 || start < 0 || start > source.Height - count)
            throw new ArgumentException("Invalid preview band.", nameof(source));
        var end = checked(_read + count);
        if (end > _size.Height) throw new ArgumentOutOfRangeException(nameof(count));
        if (_size.Width == _output.Width && _size.Height == _output.Height)
        {
            for (var n = 0; n < count; n++) Row(source, start + n).CopyTo(Row(_output, _written++));
        }
        else while (_written < _output.Height)
        {
            var y = At(_written, _size.Height, _output.Height);
            if (y.Left >= end) break;
            var target = Row(_output, _written);
            // A fractional sample can straddle exactly two successive bands.
            var carry = y.Left < _read;
            var first = carry ? target : Row(source, start + (y.Left - _read));
            var pending = y.Right >= end;
            var last = pending ? first : Row(source, start + (y.Right - _read));
            for (var i = 0; i < _columns.Length; i++)
            {
                var x = _columns[i];
                var a = carry ? first[i] : Mix(first[x.Left], first[x.Right], x.Weight);
                target[i] = pending || y.Weight == 0 ? a : Mix(a, Mix(last[x.Left], last[x.Right], x.Weight), y.Weight);
            }
            if (pending) break;
            _written++;
        }
        _read = end;
        if (end == _size.Height) _output.NotifyPixelsChanged();
    }
}
