using SkiaSharp;

namespace Posyra.Framelet.Core;

/// <summary>A committed band and a small proxy for the live navigator.</summary>
internal sealed class ScrollStrip : IDisposable
{
    public int Height { get; }
    private readonly int _width;
    private SKBitmap? _proxy;
    private SKBitmap? _resident;
    private FileStream? _archive;
    private long _offset;

    public ScrollStrip(SKBitmap pixels)
    {
        _width = pixels.Width;
        Height = pixels.Height;
        pixels.SetImmutable();
        _resident = pixels;
    }

    public void Archive(FileStream file, int pageHeight)
    {
        if (_resident is not { } pixels) return;
        // At most two navigator pixels per displayed row. As the page grows,
        // distant bands cost progressively less, even for a very narrow feed.
        var scale = Math.Min(1, Math.Min(476d / _width, 1024d / pageHeight));
        var size = new SKSizeI(Math.Max(1, (int)Math.Ceiling(_width * scale)), Math.Max(1, (int)Math.Ceiling(Height * scale)));
        _proxy = pixels.Resize(size, Pixels.Smooth);
        _offset = file.Position;
        file.Write(pixels.GetPixelSpan());
        _archive = file;
        _resident = null;
        pixels.Dispose();
    }

    public void CopyTo(Span<byte> target)
    {
        if (_resident is { } pixels) { pixels.GetPixelSpan().CopyTo(target); return; }
        var file = _archive ?? throw new ObjectDisposedException(nameof(ScrollStrip));
        var offset = _offset;
        target = target[..checked(_width * Height * 4)];
        while (!target.IsEmpty)
        {
            var read = RandomAccess.Read(file.SafeFileHandle, target, offset);
            if (read == 0) throw new EndOfStreamException();
            offset += read;
            target = target[read..];
        }
    }

    public void Sample(PreviewGrid grid, int origin, int start, int end)
    {
        var first = Math.Max(origin, start);
        if (origin < end && first < origin + Height)
            grid.Add(_resident ?? throw new InvalidOperationException(), first - origin, Math.Min(end, origin + Height) - first);
    }

    public void Paint(SKCanvas canvas, int top, bool overview)
    {
        // Use a single resample at the final page scale while source pixels are
        // resident. Only archived strips need reduced proxies for the navigator.
        var stored = _resident ?? (overview ? _proxy : null);
        using var read = stored is null ? CaptureSurface.Create(_width, Height) : null;
        if (read is not null) { CopyTo(read.GetPixelSpan()); stored = read; }
        if (stored is not null) canvas.DrawBitmap(stored, SKRect.Create(0, top, _width, Height), Pixels.Smooth);
    }

    public void Dispose() { _proxy?.Dispose(); _resident?.Dispose(); _resident = null; _archive = null; }
}
