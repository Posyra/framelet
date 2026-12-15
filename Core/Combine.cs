using SkiaSharp;

namespace Posyra.Framelet.Core;

internal static class Combine
{
    /// <summary>Join manually chosen images at native resolution, preserving selection order and padding the shorter edge.</summary>
    public static SKBitmap Join(IReadOnlyList<Clip> clips, bool horizontal, int gap, SKColor background, CancellationToken token)
    {
        if (clips.Count < 2 || clips.Any(c => c.Png is null)) throw new InvalidDataException("Select at least two images.");
        var spacing = Math.Clamp(gap, 0, 160);
        var spaces = checked(spacing * (clips.Count - 1));
        var width = horizontal ? checked(clips.Sum(c => c.Width) + spaces) : clips.Max(c => c.Width);
        var height = horizontal ? clips.Max(c => c.Height) : checked(clips.Sum(c => c.Height) + spaces);
        token.ThrowIfCancellationRequested();
        var result = CaptureSurface.Create(width, height);
        try
        {
            var band = CaptureSurface.BandHeight(width);
            for (var y = 0; y < height;)
            {
                token.ThrowIfCancellationRequested();
                var count = Math.Min(band, height - y);
                using var tile = CaptureSurface.Rows(result, y, count);
                tile.Erase(background);
                y += count;
            }
            var offset = 0;
            foreach (var entry in clips)
            {
                using var pixels = entry.Open(22, token);
                var left = horizontal ? offset : (width - pixels.Width) / 2;
                var top = horizontal ? (height - pixels.Height) / 2 : offset;
                for (var row = 0; row < pixels.Height;)
                {
                    token.ThrowIfCancellationRequested();
                    var count = Math.Min(band, pixels.Height - row);
                    using var tile = CaptureSurface.Rows(result, top + row, count);
                    using var source = CaptureSurface.Rows(pixels, row, count);
                    using var canvas = new SKCanvas(tile);
                    canvas.DrawBitmap(source, left, 0, Pixels.Sharp);
                    row += count;
                }
                offset += (horizontal ? pixels.Width : pixels.Height) + spacing;
            }
            result.SetImmutable();
            return result;
        }
        catch { result.Dispose(); throw; }
    }
}
