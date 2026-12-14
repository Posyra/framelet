using System.Diagnostics;
using Posyra.Framelet.Core;
using SkiaSharp;

namespace Posyra.Framelet.Proof;

internal static class ScrollingFixtures
{
    private readonly record struct Page(int Width, int Height, int Top, int Bottom, int Fade = 0, int Rail = 0, bool Text = false);

    public static void Test(Action<bool, string> check)
    {
        CheckSeries(new(380, 480, 153, 131), [0, 59, 110, 151, 245], "fixed panels occupy most of the viewport", check);
        CheckSeries(new(381, 503, 62, 82, 90), [0, 145, 193, 328, 403], "blurred gradient over a sticky footer", check);
        CheckSeries(new(351, 512, 76, 82, 64, 121), [300, 229, 204, 61, 0], "upward motion in the narrow middle column with static side rails", check);
        CheckSeries(new(190, 364, 22, 30), [0, 1, 4, 5, 8, 17, 217, 218], "single-pixel steps and changing overlap", check);
        CheckSeries(new(52, 81, 15, 21), [0, 12, 30, 33], "small desktop selection", check);
        CheckSeries(new(680, 611, 51, 162, 37, 65, true), [0, 76, 215, 373, 410], "sparse text and whitespace inside a scrolling pane", check);
        CheckSeries(new(422, 510, 0, 0), [0, 392, 812, 1182], "fast scrolling with limited overlap", check);
        // A 31px text pitch used to make a 101px movement look like an 8px scroll.
        CheckSeries(new(549, 321, 104, 0, 39, 159, true), [0, 25, 31, 48, 145, 246], "short text pane with repeated baselines", check);
        CheckSeries(new(464, 601, 181, 191, 74, 53, true), [307, 222, 161, 88, 76, 0], "upward text behind a frosted footer", check);
        CheckSeries(new(706, 586, 183, 208, 0, 80, true), [313, 208, 106, 17, 13, 0], "a solid header taller than the overlap", check);
        CheckSeries(new(542, 636, 73, 134, 0, 177, true), [0, 223, 272, 509, 686, 913], "a narrow text column and large steps", check);
        CheckBands(check);
        var random = new Random(2793);
        for (var i = 0; i < 12; i++)
        {
            var h = random.Next(110, 520);
            var w = random.Next(180, 432);
            var variable = new Page(w, h, random.Next(h / 3), random.Next(h / 3), 0, random.Next(w / 3));
            var advance = h - variable.Top - variable.Bottom;
            var positions = new List<int> { 0 };
            for (var j = 0; j < 6; j++) positions.Add(positions[^1] + random.Next(1, Math.Max(3, advance * 2 / 3)));
            if (i % 2 == 0) positions.Reverse();
            CheckSeries(variable, positions.ToArray(), $"variable {w}×{h} viewport {i + 1}/12", check);
        }
        var page = new Page(340, 385, 72, 80);
        using var source = ScrollContent(page, 600);
        using var join = new ScrollJoiner(View(source, page, 120), 7);
        using var next = View(source, page, 214);
        using var back = View(source, page, 170);
        using var first = View(source, page, 120);
        check(join.Append(next) == JoinState.Added && join.Append(back) == JoinState.Reversed && join.Height == 479,
            "scrolling back cannot duplicate rows or change the forward frontier");
        check(join.CanUndo && join.Undo() && !join.CanUndo && join.Height == 385 && join.Direction == 0,
            "undo releases the last seam and restores the previous reference frame");
        using var undone = join.Finish();
        check(undone.GetPixelSpan().SequenceEqual(first.GetPixelSpan()), "undo restores all leading and trailing pixels");
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        try { join.Append(next, cancel.Token); check(false, "cancellation must stop matching"); }
        catch (OperationCanceledException) { check(join.Count == 1, "canceled matching has no side effects"); }
        using var noisy = View(source, page, 175);
        using (var canvas = new SKCanvas(noisy))
        using (var paint = new SKPaint { Color = SKColors.Blue }) canvas.DrawRect(60, 105, 78, 82, paint);
        check(join.Append(noisy) == JoinState.Added && join.LastShift == 55 && join.Confidence > 60,
            "a local animation does not control the displacement estimate");
        using var manual = new ScrollJoiner(View(source, page, 120), 4);
        check(manual.Append(next, manualShift: 94) == JoinState.Added && manual.Confidence == 0 && manual.Height == 479,
            "a manual correction uses the same seam and memory budget");
        using var actual = manual.Finish();
        using var expected = View(source, page with { Height = 479 }, 120);
        check(actual.GetPixelSpan().SequenceEqual(expected.GetPixelSpan()), "manual displacement preserves ordinary sticky bars");
        using var blank = Pixels.New(128, 290);
        blank.Erase(SKColors.White);
        using var alternate = blank.Copy();
        alternate.Erase(SKColors.Black);
        using var ambiguous = new ScrollJoiner(blank.Copy(), 3);
        check(ambiguous.Append(alternate) == JoinState.Uncertain && ambiguous.Count == 1,
            "uniform color changes require review rather than guessing a page offset");
        using var repetition = Pixels.New(240, 420);
        using (var unit = PixelChecks.Pattern(240, 14))
        using (var canvas = new SKCanvas(repetition))
            for (var y = 0; y < repetition.Height; y += 14) canvas.DrawBitmap(unit, 0, y, Pixels.Sharp);
        var periodic = new Page(240, 320, 0, 0);
        using var table = new ScrollJoiner(View(repetition, periodic, 0), 4);
        using var shifted = View(repetition, periodic, 19);
        check(table.Append(shifted) == JoinState.Uncertain && table.Height == 320,
            "identical repeating rows are ambiguous and never silently appended");
        var large = new Page(1920, 1080, 98, 154, 114, 278);
        using var longPage = ScrollContent(large, 850);
        using var a = View(longPage, large, 0);
        using var b = View(longPage, large, 369);
        var watch = Stopwatch.StartNew();
        var alignment = ScrollAlignment.Measure(a, b, default);
        watch.Stop();
        check(alignment is { Shift: 369, Seam: > 98 and < 448 }, $"1080p seam is clear of the frosted dock ({watch.Elapsed.TotalMilliseconds:F1}ms)");
    }

    private static void CheckBands(Action<bool, string> check)
    {
        using var source = Pixels.New(256, 580);
        using (var canvas = new SKCanvas(source))
        using (var paint = new SKPaint())
        {
            var random = new Random(571);
            for (var y = 0; y < source.Height; y += 4)
            {
                paint.Color = new SKColor((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256));
                canvas.DrawRect(0, y, source.Width, 4, paint);
            }
        }
        var page = new Page(256, 344, 41, 70);
        using var scroll = new ScrollJoiner(View(source, page, 0), 4);
        using var next = View(source, page, 121);
        var result = scroll.Append(next);
        using var combined = scroll.Finish();
        using var expected = View(source, page with { Height = 465 }, 0);
        check(result == JoinState.Added && combined.GetPixelSpan().SequenceEqual(expected.GetPixelSpan()),
            "horizontal chart bands can still align without any left-to-right contrast");
    }

    // Optional larger deterministic corpus. Compare complete output pixels as well as offsets.
    public static void Stress(Action<bool, string> check)
    {
        foreach (var (seed, count) in new[] { (63853, 160), (96182, 512) })
        {
            var random = new Random(seed);
            for (var i = 0; i < count; i++)
            {
                var h = random.Next(290, 800);
                var w = random.Next(260, 890);
                var top = random.Next(0, h * 2 / 5);
                var bottom = random.Next(0, h * 2 / 5);
                var fade = i % 3 == 0 ? 0 : random.Next(14, Math.Max(16, (h - top - bottom) / 3));
                var page = new Page(w, h, top, bottom, fade, random.Next(0, w / 3), i % 2 != 0);
                var visible = h - top - bottom - fade;
                if (visible < 125 && page.Text) { i--; continue; }
                var offsets = new int[6];
                for (var j = 1; j < offsets.Length; j++) offsets[j] = offsets[j - 1] + random.Next(1, Math.Max(3, visible * 3 / 5));
                if (i % 4 > 1) Array.Reverse(offsets);
                CheckSeries(page, offsets, $"seed {seed} case {i} {page} steps {string.Join('-', offsets)}", check);
            }
        }
    }

    private static void CheckSeries(Page page, int[] positions, string name, Action<bool, string> check)
    {
        using var source = ScrollContent(page, positions.Max());
        using var join = new ScrollJoiner(View(source, page, positions[0]), 40);
        var registered = true;
        for (var i = 1; i < positions.Length; i++)
        {
            using var next = View(source, page, positions[i]);
            var status = join.Append(next);
            if (status == JoinState.Added && join.LastShift == positions[i] - positions[i - 1]) continue;
            registered = false;
            Console.WriteLine($"      {name} expected {positions[i] - positions[i - 1]}, got {status}, {join.LastShift}, {join.Confidence}%");
            break;
        }
        var total = positions.Max() - positions.Min();
        using var actual = join.Finish();
        using var expected = View(source, page with { Height = page.Height + total }, positions.Min());
        if (actual.Height == expected.Height && !actual.GetPixelSpan().SequenceEqual(expected.GetPixelSpan()))
        {
            var wrong = Enumerable.Range(0, actual.Height).Where(y => !actual.GetPixelSpan(0, y).Slice(0, actual.RowBytes).SequenceEqual(
                expected.GetPixelSpan(0, y).Slice(0, expected.RowBytes))).ToList();
            Console.WriteLine($"      {name}: {wrong.Count} rows differ from {wrong[0]} through {wrong[^1]} (height {actual.Height}, fade {page.Fade} at {actual.Height-page.Bottom-page.Fade})");
        }
        check(registered && join.OriginalOffset == positions[0] - positions.Min() &&
            actual.GetPixelSpan().SequenceEqual(expected.GetPixelSpan()), $"pixel-exact stitching with {name}");
    }

    private static SKBitmap ScrollContent(Page page, int extra)
    {
        var height = page.Height - page.Top - page.Bottom + extra;
        if (!page.Text) return PixelChecks.Pattern(page.Width, height);
        var bitmap = Pixels.New(page.Width, height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        using var font = new SKFont(SKTypeface.Default, 15);
        using var paint = new SKPaint { Color = SKColors.DarkSlateGray, IsAntialias = true };
        var rng = new Random(772);
        for (var y = 27; y < height; y += 31)
        {
            var line = $"{rng.NextInt64():x}  {rng.NextInt64():x}  {rng.NextInt64():x}";
            canvas.DrawText(line, page.Rail + 14, y, SKTextAlign.Left, font, paint);
        }
        return bitmap;
    }

    private static SKBitmap View(SKBitmap source, Page page, int y)
    {
        var bitmap = Pixels.New(page.Width, page.Height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Beige);
        using var paint = new SKPaint { Color = SKColors.Coral };
        canvas.DrawRect(0, 0, page.Width, page.Top, paint);
        paint.Color = SKColors.AliceBlue;
        canvas.DrawRect(0, page.Height - page.Bottom, page.Width, page.Bottom, paint);
        var clip = SKRect.Create(page.Rail, page.Top, page.Width - 2 * page.Rail, page.Height - page.Top - page.Bottom);
        canvas.ClipRect(clip);
        canvas.DrawBitmap(source, 0, page.Top - y, Pixels.Sharp);
        if (page.Fade == 0) return bitmap;
        var start = page.Height - page.Bottom - page.Fade;
        canvas.ClipRect(SKRect.Create(0, start, page.Width, page.Fade));
        using var blur = SKImageFilter.CreateBlur(4, 4, SKShaderTileMode.Clamp);
        using var frosted = new SKPaint { ImageFilter = blur };
        canvas.DrawBitmap(source, 0, page.Top - y, Pixels.Sharp, frosted);
        // Rasterize identical alpha values relative to the viewport bottom. A gradient
        // shader can round sub-pixel positions differently on a much taller reference.
        for (var n = 0; n < page.Fade; n++)
        {
            paint.Color = SKColors.White.WithAlpha((byte)(230 * n / page.Fade));
            canvas.DrawRect(0, start + n, page.Width, 1, paint);
        }
        return bitmap;
    }
}
