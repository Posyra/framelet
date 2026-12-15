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
        // The overview must not page in every original band whenever a single
        // line is appended. The detail pane always uses native resolution.
        var scale = Math.Min(476d / pixels.Width, 512d / pixels.Height);
        if (scale >= 1) return;
        var size = new SKSizeI(Math.Max(1, (int)Math.Round(pixels.Width * scale)), Math.Max(1, (int)Math.Round(pixels.Height * scale)));
        _proxy = pixels.Resize(size, Pixels.Smooth);
    }

    public void Archive(FileStream file, int pageHeight)
    {
        if (_resident is not { } pixels) return;
        // At most two navigator pixels per displayed row. As the page grows,
        // distant bands cost progressively less, even for a very narrow feed.
        var scale = Math.Min(1, Math.Min(476d / _width, 1024d / pageHeight));
        var size = new SKSizeI(Math.Max(1, (int)Math.Ceiling(_width * scale)), Math.Max(1, (int)Math.Ceiling(Height * scale)));
        if ((_proxy is null || _proxy.Width > size.Width || _proxy.Height > size.Height) && pixels.Resize(size, Pixels.Smooth) is { } proxy)
        {
            _proxy?.Dispose();
            _proxy = proxy;
        }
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

    public void Paint(SKCanvas canvas, int top, bool overview)
    {
        var stored = overview ? _proxy ?? _resident : _resident;
        using var read = stored is null ? CaptureSurface.Create(_width, Height) : null;
        if (read is not null) { CopyTo(read.GetPixelSpan()); stored = read; }
        if (stored is not null) canvas.DrawBitmap(stored, SKRect.Create(0, top, _width, Height), Pixels.Smooth);
    }

    public void Dispose() { _proxy?.Dispose(); _resident?.Dispose(); _resident = null; _archive = null; }
}
