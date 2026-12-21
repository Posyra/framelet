using System.Buffers.Binary;
using System.IO.Compression;
using SkiaSharp;

namespace Posyra.Framelet.Core;

internal static partial class PagePng
{
    // A strict reader for the streaming encoder above. Unsolicited clipboard
    // images and ordinary file formats continue through the bounded decoder.
    public static bool ReadHeader(ReadOnlySpan<byte> bytes, out SKSizeI size)
    {
        size = default;
        if (bytes.Length < 33 || !bytes.StartsWith(Signature) ||
            BinaryPrimitives.ReadInt32BigEndian(bytes[8..]) != 13 || !bytes.Slice(12, 4).SequenceEqual("IHDR"u8) ||
            !bytes.Slice(24, 5).SequenceEqual(new byte[] { 8, 6, 0, 0, 0 }) ||
            BinaryPrimitives.ReadUInt32BigEndian(bytes[29..]) != Checksum("IHDR"u8, bytes.Slice(16, 13))) return false;
        size = new(BinaryPrimitives.ReadInt32BigEndian(bytes[16..]), BinaryPrimitives.ReadInt32BigEndian(bytes[20..]));
        return size.Width > 0 && size.Height > 0;
    }

    public static SKBitmap Open(byte[] bytes, SKSizeI expected, CancellationToken token = default, bool previewOnly = false)
    {
        using var input = new MemoryStream(bytes, false);
        return Open(input, expected, token, previewOnly);
    }

    public static SKBitmap Open(Stream input, SKSizeI expected, CancellationToken token, bool previewOnly = false)
    {
        token.ThrowIfCancellationRequested();
        Span<byte> header = stackalloc byte[33];
        input.ReadExactly(header);
        if (!ReadHeader(header, out var size) || size != expected) throw new InvalidDataException("Unexpected page header.");
        using var payload = new ImageData(input);
        using var raw = new ZLibStream(payload, CompressionMode.Decompress);
        if (size.Width > int.MaxValue / 4) throw new InvalidDataException("Row cannot be addressed by Skia.");
        // A rotated page can be much wider than the original display. Decode it
        // in horizontal strips too, without allocating an untrusted, full-width row.
        if (size.Width > 65536)
        {
            var wide = WidePage(raw, payload, size, token);
            if (!previewOnly) return wide;
            using (wide)
            {
                var preview = PreviewGrid.CreateBuffer(size);
                try { new PreviewGrid(size, preview).Add(wide, 0, size.Height); return preview; }
                catch { preview.Dispose(); throw; }
            }
        }
        var stride = checked(size.Width * 4);
        var scan = new byte[checked(stride + 1)];
        var rows = Math.Min(CaptureSurface.BandHeight(size.Width), size.Height);
        using var straight = new SKBitmap(size.Width, rows, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var pixels = straight.PeekPixels();
        // Never reserve a file based on an incoming IHDR. Grow only as validated
        // rows arrive, then transfer ownership to the immutable Skia reference.
        // A favorite needs display pixels at startup. Reduce each band as it arrives instead of
        // expanding the entire scrolling capture into a potentially multi-gigabyte temporary file.
        using var backing = !previewOnly && CaptureSurface.PreferMapping(size.Width, size.Height) ? CaptureSurface.Temporary() : null;
        var result = previewOnly ? PreviewGrid.CreateBuffer(size) : backing is null ? CaptureSurface.Create(size.Width, size.Height) : null;
        try
        {
            var grid = previewOnly && result is not null ? new PreviewGrid(size, result) : null;
            for (var y = 0; y < size.Height;)
            {
                var count = Math.Min(size.Height - y, rows);
                for (var row = 0; row < count; row++)
                {
                    if ((row & 31) == 0) token.ThrowIfCancellationRequested();
                    raw.ReadExactly(scan);
                    if (scan[0] != 1) throw new InvalidDataException("Unexpected row filter.");
                    var line = scan.AsSpan(1);
                    for (var i = 4; i < line.Length; i++) line[i] = unchecked((byte)(line[i] + line[i - 4]));
                    line.CopyTo(straight.GetPixelSpan(0, row));
                }
                using var tile = result is null || previewOnly ? CaptureSurface.Create(size.Width, count) : CaptureSurface.Rows(result, y, count);
                if (!pixels.ReadPixels(tile.Info, tile.GetPixels(), tile.RowBytes)) throw new InvalidDataException("Invalid page rows.");
                grid?.Add(tile, 0, count);
                backing?.Write(tile.GetPixelSpan());
                y += count;
            }
            if (raw.ReadByte() != -1 || !payload.Complete()) throw new InvalidDataException("Incomplete page stream.");
            result ??= CaptureSurface.Map(backing!, size.Width, size.Height);
            result.SetImmutable();
            return result;
        }
        catch { result?.Dispose(); throw; }
    }

    private static SKBitmap WidePage(Stream raw, ImageData payload, SKSizeI size, CancellationToken token)
    {
        const int step = 65536;
        using var file = CaptureSurface.Temporary();
        using var straight = new SKBitmap(step, 1, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var packed = CaptureSurface.Create(step, 1);
        using var pixels = straight.PeekPixels();
        Span<byte> left = stackalloc byte[4];
        for (var y = 0; y < size.Height; y++)
        {
            if (raw.ReadByte() != 1) throw new InvalidDataException("Unexpected row filter.");
            left.Clear();
            for (var x = 0; x < size.Width;)
            {
                token.ThrowIfCancellationRequested();
                var count = Math.Min(step, size.Width - x);
                var strip = straight.GetPixelSpan()[..(count * 4)];
                raw.ReadExactly(strip);
                for (var i = 0; i < 4; i++) strip[i] = unchecked((byte)(strip[i] + left[i]));
                for (var i = 4; i < strip.Length; i++) strip[i] = unchecked((byte)(strip[i] + strip[i - 4]));
                strip[^4..].CopyTo(left);
                if (!pixels.ReadPixels(packed.Info.WithSize(count, 1), packed.GetPixels(), packed.RowBytes))
                    throw new InvalidDataException("Invalid page strip.");
                file.Write(packed.GetPixelSpan()[..strip.Length]);
                x += count;
            }
        }
        if (raw.ReadByte() != -1 || !payload.Complete()) throw new InvalidDataException("Incomplete page stream.");
        var result = CaptureSurface.Map(file, size.Width, size.Height);
        result.SetImmutable();
        return result;
    }

    private sealed class ImageData(Stream input) : Stream
    {
        private readonly byte[] _chunk = new byte[64 * 1024];
        private int _offset, _remaining;
        private bool _ended;
        public bool Complete() => _remaining == 0 && (_ended || !Next()) && input.ReadByte() == -1;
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
            if (buffer.IsEmpty || _ended || _remaining == 0 && !Next()) return 0;
            var take = Math.Min(buffer.Length, _remaining);
            _chunk.AsSpan(_offset, take).CopyTo(buffer);
            _offset += take;
            _remaining -= take;
            return take;
        }

        private bool Next()
        {
            Span<byte> block = stackalloc byte[8];
            input.ReadExactly(block);
            var length = BinaryPrimitives.ReadInt32BigEndian(block);
            var kind = block[4..];
            if (length < 0 || length > _chunk.Length || !(length == 0 ? kind.SequenceEqual("IEND"u8) : kind.SequenceEqual("IDAT"u8)))
                throw new InvalidDataException("Invalid PNG data chunk.");
            var data = _chunk.AsSpan(0, length);
            input.ReadExactly(data);
            input.ReadExactly(block[..4]);
            if (Checksum(kind, data) != BinaryPrimitives.ReadUInt32BigEndian(block)) throw new InvalidDataException("Invalid PNG checksum.");
            _offset = 0;
            _remaining = length;
            _ended = length == 0;
            return !_ended;
        }
    }
}
