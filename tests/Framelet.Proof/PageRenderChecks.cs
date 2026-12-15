using System.Buffers.Binary;
using System.IO.Compression;
using Posyra.Framelet.Core;
using Posyra.Framelet.Services;
using SkiaSharp;

namespace Posyra.Framelet.Proof;

internal static class PageRenderChecks
{
    public static void Run(Action<bool, string> check)
    {
        using var original = PixelChecks.Pattern(340, 6243);
        using var image = SKImage.FromBitmap(original);
        var ink = new Ink(SKColors.Aqua, 9, 16, 17);
        var scene = new Scene(new(6, 13, 329, 6188),
        [
            new(Tool.Blur, new(20, 455), new(126, 4904), ink),
            new(Tool.Mosaic, new(130, 99), new(305, 5384), ink),
            new(Tool.Arrow, new(208, 1512), new(28, 4213), ink),
            new(Tool.Cover, new(100, 1700), new(180, 5133), ink),
            new(Tool.Step, new(243, 2046), new(243, 2046), ink, "1")
        ]);
        var style = FrameStyle.ForCapture(new FrameletSettings());
        using var full = Renderer.Flatten(image, scene);
        foreach (var frame in new[] { default, style, style with { Shadow = 0 }, style with { Radius = 0 }, style with { Backdrop = Backdrop.Lagoon } })
        {
            var output = new PageRender(image, scene, frame);
            using var assembled = output.Rasterize(default);
            using var reference = frame.Render(full);
            var worst = 0;
            var a = assembled.GetPixelSpan();
            var b = reference.GetPixelSpan();
            for (var n = 0; n < a.Length; n++) worst = Math.Max(worst, Math.Abs(a[n] - b[n]));
            check(worst <= 1, $"banded and single-surface results agree including both filters (frame {frame.Enabled}, {frame.Backdrop}, radius {frame.Radius}, shadow {frame.Shadow}, worst channel error {worst})");
            using var encoded = new MemoryStream();
            output.WritePng(encoded, default);
            using var png = Pixels.Decode(encoded.ToArray());
            var pad = (png.Width - scene.Crop.Width) / 2;
            check(png.Width == reference.Width && png.Height == reference.Height &&
                new[] { 2047, 2048, 4095, 4096 }.All(y => png.GetPixel(115 + pad, y) == new SKColor(19, 27, 36) &&
                    png.GetPixel(244 + pad, y) == assembled.GetPixel(244 + pad, y)) &&
                png.GetPixel(205 + pad, png.Height - pad - 1) == original.GetPixel(211, scene.Crop.Bottom - 1),
                "a standard decoder reads every IDAT and the mark, pristine last row and cover survive PNG export");
        }
        var page = new PageRender(image, scene, style);
        using (var spool = CaptureSurface.Temporary())
        {
            var save = new SaveImage(page, 1);
            save.Write(spool, SaveFormat.Png, 90, default);
            check(save.Recent is null && spool.Position == spool.Length && spool.Length > 1,
                "a tiny history budget leaves the whole saved PNG and no partial entry");
            var length = spool.Length;
            spool.SetLength(0);
            save = new SaveImage(page, length);
            save.Write(spool, SaveFormat.Png, 90, default);
            check(save.Recent is null && spool.Length == length, "PNG history accounting also includes the preview bytes");
            spool.SetLength(0);
            save = new SaveImage(page);
            save.Write(spool, SaveFormat.Png, 90, default);
            check(save.Recent is null && spool.Length == length, "disabled history does not retain the exported page");
        }
        using var cts = new CancellationTokenSource();
        using var partial = new MemoryStream();
        try
        {
            PagePng.Write(partial, new(74, 9501), (_, _, _) => cts.Cancel(), cts.Token);
            check(false, "canceled stream failed to stop");
        }
        catch (OperationCanceledException) { check(partial.Length < 12 || !partial.ToArray().AsSpan((int)partial.Length - 8, 4).SequenceEqual("IEND"u8), "stream cancellation exits within the current band"); }
        Tall(check);
        Wide(check);
    }

    private static void Tall(Action<bool, string> check)
    {
        const int height = 1_100_019;
        using var strip = CaptureSurface.Create(3, height);
        strip.Erase(SKColors.Aquamarine);
        strip.Erase(SKColors.Blue, new(0, height - 1, 3, height));
        strip.SetImmutable();
        using var source = SKImage.FromBitmap(strip);
        var output = new PageRender(source, new(new(0, 0, 3, height), []), default);
        using var encoded = new MemoryStream();
        output.WritePng(encoded, default);
        var bytes = encoded.ToArray();
        using var compressed = new MemoryStream();
        for (var p = 8; p < bytes.Length;)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(p));
            if (bytes.AsSpan(p + 4, 4).SequenceEqual("IDAT"u8)) compressed.Write(bytes, p + 8, length);
            p += length + 12;
        }
        compressed.Position = 0;
        using var raw = new ZLibStream(compressed, CompressionMode.Decompress);
        var data = new byte[height * 13];
        raw.ReadExactly(data);
        check(BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20)) == height && raw.ReadByte() == -1 &&
            data.AsSpan(0, 5).SequenceEqual(new byte[] { 1, 127, 255, 212, 255 }) &&
            data.AsSpan(data.Length - 13, 5).SequenceEqual(new byte[] { 1, 0, 0, 255, 255 }),
            "a 1100019-row PNG above libpng's default limit contains every scanline and the final blue stripe");
    }

    private static void Wide(Action<bool, string> check)
    {
        const int height = 131075;
        using var strip = CaptureSurface.Create(13, height);
        strip.Erase(SKColors.Aquamarine);
        foreach (var row in new[] { 0, 1, 2, 3, 1023, 1024, 65538, 65539, height - 1 })
            strip.Erase(new SKColor((byte)row, (byte)(row / 256), 191), new(3, row, 13, row + 1));
        strip.SetImmutable();
        foreach (var turns in new[] { 1, 3 })
        {
            using var sideways = Pixels.Transform(strip, turns, false, true);
            var clip = Clip.Picture(sideways);
            using var reopened = clip.Open(22);
            using var restored = Pixels.Transform(reopened, turns, false, true);
            check(reopened.Width == height && reopened.Height == 13 && strip.GetPixelSpan().SequenceEqual(restored.GetPixelSpan()),
                $"rotated and mirrored ultra-wide PNG spans multiple horizontal decode strips ({turns} turns)");
        }
    }
}
