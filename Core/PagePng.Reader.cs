using System.Buffers.Binary;
using System.IO.Compression;
using SkiaSharp;

namespace Posyra.Framelet.Core;

internal static partial class PagePng
{
    // Read only Framelet's own 8-bit RGBA/Sub encoding. No large dimension or
    // uncompressed allocation is ever taken from an incoming clipboard header.
    public static SKBitmap Open(byte[] bytes, SKSizeI expected)
    {
        if (bytes.Length < 57 || !bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) ||
            BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(8)) != 13 || !bytes.AsSpan(12, 4).SequenceEqual("IHDR"u8) ||
            BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16)) != expected.Width ||
            BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20)) != expected.Height ||
            !bytes.AsSpan(24, 5).SequenceEqual(new byte[] { 8, 6, 0, 0, 0 }) ||
            BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(29)) != Checksum("IHDR"u8, bytes.AsSpan(16, 13)))
            throw new InvalidDataException("Unexpected page header.");
        using var payload = new ImageData(bytes);
        using var raw = new ZLibStream(payload, CompressionMode.Decompress);
        var stride = checked(expected.Width * 4);
        var scan = new byte[stride + 1];
        var rows = Math.Min(CaptureSurface.BandHeight(expected.Width), expected.Height);
        using var straight = new SKBitmap(expected.Width, rows, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var pixels = straight.PeekPixels();
        var result = CaptureSurface.Create(expected.Width, expected.Height);
        try
        {
            for (var y = 0; y < expected.Height;)
            {
                var count = Math.Min(expected.Height - y, rows);
                for (var row = 0; row < count; row++)
                {
                    raw.ReadExactly(scan);
                    if (scan[0] != 1) throw new InvalidDataException("Unexpected row filter.");
                    var line = scan.AsSpan(1);
                    for (var i = 4; i < line.Length; i++) line[i] = unchecked((byte)(line[i] + line[i - 4]));
                    line.CopyTo(straight.GetPixelSpan(0, row));
                }
                using var tile = CaptureSurface.Rows(result, y, count);
                if (!pixels.ReadPixels(tile.Info, tile.GetPixels(), tile.RowBytes)) throw new InvalidDataException("Invalid page rows.");
                y += count;
            }
            if (raw.ReadByte() != -1 || !payload.Complete) throw new InvalidDataException("Incomplete page stream.");
            result.SetImmutable();
            return result;
        }
        catch { result.Dispose(); throw; }
    }

    private sealed class ImageData(byte[] png) : Stream
    {
        private int _offset = 33, _remaining;
        public bool Complete => _remaining == 0 && png.Length - _offset == 12 &&
            png.AsSpan(_offset).SequenceEqual(new byte[] { 0, 0, 0, 0, 73, 69, 78, 68, 174, 66, 96, 130 });
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Flush() { }
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer)
        {
            if (_remaining == 0)
            {
                if (Complete) return 0;
                if (png.Length - _offset < 12) throw new InvalidDataException("Incomplete PNG chunk.");
                var block = png.AsSpan(_offset);
                var length = BinaryPrimitives.ReadInt32BigEndian(block);
                if (length <= 0 || length > block.Length - 12 || !block.Slice(4, 4).SequenceEqual("IDAT"u8) ||
                    Checksum("IDAT"u8, block.Slice(8, length)) != BinaryPrimitives.ReadUInt32BigEndian(block[(8 + length)..]))
                    throw new InvalidDataException("Invalid PNG data chunk.");
                _remaining = length;
                _offset += 8;
            }
            var take = Math.Min(buffer.Length, _remaining);
            png.AsSpan(_offset, take).CopyTo(buffer);
            _offset += take;
            _remaining -= take;
            if (_remaining == 0) _offset += 4;
            return take;
        }
    }
}
