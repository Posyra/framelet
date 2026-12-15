using Posyra.Framelet.Core;
using Posyra.Framelet.Services;
using SkiaSharp;

namespace Posyra.Framelet.Proof;

internal static class LongPageChecks
{
    public static async Task LargeFileAsync(string folder, Action<bool, string> check)
    {
        const int width = 3840, height = 15008;
        var rng = new Random(4526);
        using var original = CaptureSurface.Create(width, height);
        var bytes = original.GetPixelSpan();
        rng.NextBytes(bytes);
        for (var i = 3; i < bytes.Length; i += 4) bytes[i] = 255;
        original.SetImmutable();
        using var source = SKImage.FromBitmap(original);
        var scene = new Scene(new(0, 0, width, height), []);
        using (var capture = new ScrollJoiner(CaptureSurface.Sample(source, scene.Crop, default), false))
        {
            using var copy = capture.Finish();
            check(copy.GetPixelSpan().SequenceEqual(original.GetPixelSpan()), "a first viewport over 48 megapixels reaches the long editor without a PNG round trip");
        }
        var page = new PageRender(source, scene, default);
        var settings = new FrameletSettings { SaveDirectory = folder, FilePattern = "noise-{width}x{height}" };
        var save = new SaveImage(page, settings.HistoryMegabytes * 1024L * 1024L);
        var path = await Files.QuickSaveAsync(save, settings, default);
        check(save.Recent is null, "an export larger than the configured history budget does not retain a second copy");
        try
        {
            await using var input = File.OpenRead(path);
            using var read = await Files.OpenAsync(input, default);
            check(input.Length > Pixels.MaxBytes && original.GetPixelSpan().SequenceEqual(read.GetPixelSpan()),
                $"a {width} × {height} full-color page saved as {input.Length:N0} bytes reopens pixel-exactly above both former budgets");
        }
        finally { File.Delete(path); }
    }

    public static void Storage(Action<bool, string> check, bool giant = false)
    {
        const int width = 1536, rows = 1024;
        var pages = giant ? 345 : 33;
        var height = pages * rows;
        static SKColor Stripe(int index) => new((byte)index, (byte)(index >> 8), (byte)(index * 37));
        static SKBitmap Sample(int index)
        {
            var page = Pixels.New(width, rows);
            page.Erase(Stripe(index));
            page.Erase(SKColors.Lime, new(0, rows - 1, width, rows));
            page.SetImmutable();
            return page;
        }
        using var join = new ScrollJoiner(Sample(0), false);
        for (var n = 1; n < pages; n++)
        {
            using var page = Sample(n);
            if (join.Append(page, manualShift: rows) != JoinState.Added) break;
            if (n % 13 == 0)
            {
                using var sample = join.Preview();
                if (sample.Overview.Height != 512 || sample.Detail?.GetPixel(0, sample.Detail.Height - 6) != Stripe(n)) break;
            }
        }
        check(join.Height == height && join.CorrectLast(rows - 2) == JoinState.Added && join.Height == height - 2 &&
            join.CorrectLast(rows) == JoinState.Added, $"{width} × {height} ({(long)width * height * 4:N0} raw bytes) retains live preview and the adjustable last seam");
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        try { using var canceled = join.Finish(stop.Token); check(false, "canceled assembly"); }
        catch (OperationCanceledException) { check(join.Height == height, "canceling final assembly does not destroy the page"); }
        if (!giant)
        {
            using var partial = new CancellationTokenSource();
            try
            {
                using var half = join.Finish(partial.Token, p => { if (p >= 30) partial.Cancel(); });
                check(false, "interrupted assembly");
            }
            catch (OperationCanceledException) { check(join.CanUndo && join.Height == height, "canceling mid-assembly keeps the strips and adjustable seam"); }
            try
            {
                using var failed = join.Finish(default, p => { if (p >= 15) throw new IOException("Synthetic write failure"); });
                check(false, "failed assembly");
            }
            catch (IOException) { check(join.Height == height, "a partial I/O failure leaves the captured page available for retry"); }
        }
        var progress = new List<int>();
        using var result = join.Finish(default, progress.Add);
        check(progress is [.., 100] && progress.SequenceEqual(progress.Order()), "assembly progress reaches 100 monotonically after retry");
        using var image = SKImage.FromBitmap(result);
        result.Dispose();
        join.Dispose();
        var intact = image.Height == height;
        using var pair = Pixels.New(width, 2);
        for (var n = 0; intact && n < pages; n++)
        {
            intact &= image.ReadPixels(pair.Info, pair.GetPixels(), pair.RowBytes, 0, (n + 1) * rows - 2) &&
                pair.GetPixel(width - 1, 0) == Stripe(n) && pair.GetPixel(0, 1) == SKColors.Lime;
        }
        check(intact, "an immutable compositor reference retains every seam and the final row after the joiner and bitmap close");
        if (!giant) return;
        var pageOutput = new PageRender(image, new(new(0, 0, width, height), []), default);
        using var file = CaptureSurface.Temporary();
        pageOutput.WritePng(file, default);
        file.Position = 0;
        using var standard = SKCodec.Create(file);
        check(standard is not null && standard.Info.Width == width && standard.Info.Height == height,
            "a standard PNG reader accepts the streamed page beyond 2 GiB of raw pixels");
        using var encoded = new MemoryStream();
        pageOutput.WritePng(encoded, default);
        using var decoded = PagePng.Open(encoded.ToArray(), pageOutput.Size);
        using var bottom = CaptureSurface.Rows(decoded, height - 2, 2);
        check(bottom.GetPixel(width - 1, 0) == Stripe(pages - 1) && bottom.GetPixel(0, 1) == SKColors.Lime,
            "the last two scanlines survive an export and a complete re-open beyond signed byte offsets");
    }
}
