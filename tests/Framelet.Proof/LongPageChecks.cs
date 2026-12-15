using Posyra.Framelet.Core;
using SkiaSharp;

namespace Posyra.Framelet.Proof;

internal static class LongPageChecks
{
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
        using var result = join.Finish();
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
    }
}
