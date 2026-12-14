using SkiaSharp;

namespace Posyra.Framelet.Core;

internal static class Combine
{
    /// <summary>Join manually chosen images at native resolution, preserving selection order and padding the shorter edge.</summary>
    public static Clip Join(IReadOnlyList<Clip> clips, bool horizontal, int gap, SKColor background, CancellationToken token)
    {
        if (clips.Count is < 2 or > 20 || clips.Any(c => c.Png is null)) throw new InvalidDataException("Select two to twenty images.");
        var spacing = Math.Clamp(gap, 0, 160);
        var width = horizontal ? clips.Sum(c => c.Width) + spacing * (clips.Count - 1) : clips.Max(c => c.Width);
        var height = horizontal ? clips.Max(c => c.Height) : clips.Sum(c => c.Height) + spacing * (clips.Count - 1);
        using var result = Pixels.New(width, height);
        using (var canvas = new SKCanvas(result))
        {
            canvas.Clear(background);
            var offset = 0;
            foreach (var entry in clips)
            {
                token.ThrowIfCancellationRequested();
                using var pixels = entry.Open(22);
                canvas.DrawBitmap(pixels, horizontal ? offset : (width - entry.Width) / 2, horizontal ? (height - entry.Height) / 2 : offset, Pixels.Sharp);
                offset += (horizontal ? entry.Width : entry.Height) + spacing;
            }
        }
        return Clip.Picture(result);
    }
}
