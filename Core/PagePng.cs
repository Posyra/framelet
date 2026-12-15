using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using SkiaSharp;

namespace Posyra.Framelet.Core;

/// <summary>
/// Non-interlaced 8-bit RGBA. One zlib stream over all bands avoids per-codec
/// dimension limits and a second contiguous copy of the entire encoded page.
/// </summary>
internal static partial class PagePng
{
    public static void Write(Stream output, SKSizeI size, Action<SKCanvas, int, int> paint, CancellationToken token, SKBitmap? preview = null, Action<int>? progress = null)
    {
        token.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height);
        output.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        Span<byte> header = stackalloc byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, size.Width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], size.Height);
        header[8] = 8;
        header[9] = 6;
        header[10..].Clear();
        Chunk(output, "IHDR"u8, header);
        var rows = Math.Min(size.Height, CaptureSurface.BandHeight(size.Width));
        var stride = checked(size.Width * 4);
        using var band = CaptureSurface.Create(size.Width, rows);
        using var unpacked = new SKBitmap(size.Width, rows, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var target = new SKCanvas(band);
        using var navigator = preview is null ? null : new SKCanvas(preview);
        navigator?.Clear(SKColors.Transparent);
        using var packed = band.PeekPixels();
        using var rgba = unpacked.PeekPixels();
        using var blocks = new DataChunks(output);
        using (var compressed = new ZLibStream(blocks, CompressionLevel.Fastest, true))
        {
            var line = new byte[checked(stride + 1)];
            for (var top = 0; top < size.Height;)
            {
                token.ThrowIfCancellationRequested();
                var count = Math.Min(rows, size.Height - top);
                target.Clear(SKColors.Transparent);
                using (var state = new SKAutoCanvasRestore(target)) paint(target, top, count);
                if (navigator is not null && preview is not null)
                {
                    var y = (float)((double)top * preview.Height / size.Height);
                    var bottom = (float)((double)(top + count) * preview.Height / size.Height);
                    navigator.DrawBitmap(band, SKRect.Create(size.Width, count), new(0, y, preview.Width, bottom), Pixels.Smooth);
                }
                if (!packed.ReadPixels(rgba)) throw new InvalidDataException("Failed to transfer PNG pixels.");
                var data = unpacked.GetPixelSpan();
                for (var row = 0; row < count; row++)
                {
                    if ((row & 31) == 0) token.ThrowIfCancellationRequested();
                    SubtractLeft(data.Slice(row * stride, stride), line);
                    compressed.Write(line);
                }
                top += count;
                progress?.Invoke((int)(top * 100L / size.Height));
            }
        }
        blocks.Flush();
        token.ThrowIfCancellationRequested();
        Chunk(output, "IEND"u8, []);
    }

    private static void SubtractLeft(ReadOnlySpan<byte> raw, Span<byte> row)
    {
        // PNG Sub filter. The previous pixel always comes from the original row.
        row[0] = 1;
        raw[..4].CopyTo(row[1..]);
        var i = 4;
        if (Vector.IsHardwareAccelerated)
        {
            for (; i <= raw.Length - Vector<byte>.Count; i += Vector<byte>.Count)
                (new Vector<byte>(raw[i..]) - new Vector<byte>(raw[(i - 4)..])).CopyTo(row[(i + 1)..]);
        }
        for (; i < raw.Length; i++) row[i + 1] = unchecked((byte)(raw[i] - raw[i - 4]));
    }

    private static readonly uint[] Table = CrcTable();
    private static uint[] CrcTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < table.Length; i++)
        {
            var word = i;
            for (var bit = 0; bit < 8; bit++) word = (word >> 1) ^ ((word & 1) == 0 ? 0 : 0xedb88320u);
            table[i] = word;
        }
        return table;
    }

    private static void Chunk(Stream stream, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> word = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(word, data.Length);
        stream.Write(word);
        stream.Write(type);
        stream.Write(data);
        BinaryPrimitives.WriteUInt32BigEndian(word, Checksum(type, data));
        stream.Write(word);
    }

    private static uint Checksum(ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        var crc = uint.MaxValue;
        foreach (var b in type) crc = Table[(byte)(crc ^ b)] ^ (crc >> 8);
        foreach (var b in data) crc = Table[(byte)(crc ^ b)] ^ (crc >> 8);
        return ~crc;
    }

    private sealed class DataChunks(Stream target) : Stream
    {
        private readonly byte[] _data = new byte[64 * 1024];
        private int _count;
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            while (!buffer.IsEmpty)
            {
                var take = Math.Min(buffer.Length, _data.Length - _count);
                buffer[..take].CopyTo(_data.AsSpan(_count));
                _count += take;
                if (_count == _data.Length) Flush();
                buffer = buffer[take..];
            }
        }
        public override void Flush()
        {
            if (_count > 0) Chunk(target, "IDAT"u8, _data.AsSpan(0, _count));
            _count = 0;
        }
    }
}
