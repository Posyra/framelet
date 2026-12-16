using System.Runtime.InteropServices;
using Posyra.Framelet.Core;
using SkiaSharp;

namespace Posyra.Framelet.Proof;

/// <summary>Entirely synthetic chat, code, table and fixed controls. Check the pixels, not just the final height.</summary>
internal static class ChatScrollChecks
{
    private const int Width = 782, Height = 802;

    public static void Run(Action<bool, string> check)
    {
        using var page = RenderPage();
        // At 2x the CSS viewport is 1564 x 1604. Two frames 1244 pixels apart
        // share only a narrow slice of unobscured body above the floating arrow.
        Series(page, [0, 622], 2, true, "Retina chat with a floating jump button above a white composer", check);
        Series(page, [0, 24, 197, 539, 826, 977, 1517, 1860], 1, false, "mixed CJK, code cards, table rules and gaps", check);
        Series(page, [1860, 1743, 1535, 1012, 711, 344, 0], 1, false, "the same document scrolling upward", check);
        Series(page, [0, 416, 890, 1439, 1860], 1, true, "changing jump affordance and a fixed entry field", check);
        Series(page, [0, 622], 1, true, "an explicitly corrected shift must still choose a clean seam", check, manual: true);
        // The last seam can be corrected and undone even after the earlier strips were finalized.
        using var join = new ScrollJoiner(View(page, 0, Height, 1, true));
        using var last = View(page, 622, Height, 1, false);
        var applied = join.Append(last, manualShift: 620);
        var corrected = join.CorrectLast(622);
        using var correctedPage = join.Finish();
        using var expected = View(page, 0, Height + 622, 1, false);
        check(applied == JoinState.Added && corrected == JoinState.Added && Same(expected, correctedPage) && join.Undo() && join.Height == Height,
            "adjusting an offset uses clean source rows beside floating chrome and stays reversible");
        Fractional(page, check);
        NoOverlap(page, check);
        Baselines(page, check);
        RepeatedScanLines(check);
        MarkerFree(check);
        UnrelatedCodeBlocks(check);
        GlyphGaps(page, check);
        ScaledRows(page, check);
        Boundaries(check);
    }

    private static void Series(SKBitmap page, int[] stops, int density, bool disappearing, string label,
        Action<bool, string> check, bool manual = false)
    {
        var total = stops.Max() - stops.Min();
        var positions = new List<int>();
        using var join = new ScrollJoiner(View(page, stops[0], Height, density, !disappearing || stops[0] != stops.Max()));
        var valid = true;
        for (var n = 1; n < stops.Length; n++)
        {
            using var next = View(page, stops[n], Height, density, !disappearing || stops[n] != stops.Max());
            var target = density * (stops[n] - stops[n - 1]);
            var status = join.Append(next, manualShift: manual ? target : null);
            if (status != JoinState.Added || join.LastShift != target)
            {
                valid = false;
                Console.WriteLine($"      step {n} expected {target}, got {status} / {join.LastShift} ({join.Confidence}%)");
                break;
            }
            positions.Add(join.LastShift);
        }
        using var reference = View(page, stops.Min(), Height + total, density, !disappearing);
        using var assembled = join.Finish();
        check(valid && Same(reference, assembled), $"{label} · no missing rows or interior controls ({positions.Count} joins)");
    }

    private static void ScaledRows(SKBitmap page, Action<bool, string> check)
    {
        using var join = new ScrollJoiner(View(page, 0, Height, 2, true));
        foreach (var stop in new[] { 348, 658, 995, 1439, 1860 })
        {
            using var next = View(page, stop, Height, 2, stop != 1860);
            if (join.Append(next) != JoinState.Added) { check(false, $"lost row before 30% check at {stop}"); return; }
        }
        using var expected = View(page, 0, Height + 1860, 2, false);
        using var stitched = join.Finish();
        using var image = SKImage.FromBitmap(stitched);
        var render = new PageRender(image, new Scene(new(0, 0, stitched.Width, stitched.Height), []), default);
        var maxSide = (int)Math.Round(expected.Height * .30);
        using var navigation = join.Thumbnail(476, maxSide);
        using var scaled = render.Preview(maxSide, default);
        using var stream = new MemoryStream();
        using var exported = CaptureSurface.Create(scaled.Width, scaled.Height);
        render.WritePng(stream, default, exported);
        using var decoded = Pixels.Decode(stream.ToArray());
        check(Same(expected, decoded), "a decoded long PNG matches every pixel of the continuous Retina chat document");
        foreach (var (bitmap, name) in new[] { (navigation, "live"), (scaled, "preview"), (exported, "PNG navigator") })
            CheckScale(expected, bitmap, "30% " + name, check);
    }

    private static void Boundaries(Action<bool, string> check)
    {
        using var source = PixelChecks.Pattern(83, 517);
        // Exercise transparent pixels and full-contrast transitions immediately on
        // either side of a seam. Render each test once as a whole and once per row.
        using (var paint = new SKPaint { BlendMode = SKBlendMode.Src })
        using (var canvas = new SKCanvas(source))
        {
            for (var n = 1; n < source.Height; n += 5)
            {
                paint.Color = SKColors.Transparent;
                canvas.DrawRect(0, n - 1, source.Width, 1, paint);
                paint.Color = SKColors.White;
                canvas.DrawRect(0, n, source.Width, 1, paint);
            }
        }
        foreach (var size in new[] { new SKSizeI(1, 1), new(7, 160), new(25, 155), new(71, 500), new(83, 516), new(83, 517) })
        {
            using var single = CaptureSurface.Create(size.Width, size.Height);
            using var split = CaptureSurface.Create(size.Width, size.Height);
            new PreviewGrid(source.Info.Size, single).Add(source, 0, source.Height);
            var rows = new PreviewGrid(source.Info.Size, split);
            for (var y = 0; y < source.Height; y++) rows.Add(source, y, 1);
            check(Same(single, split), $"the same {size.Width} × {size.Height} preview across 516 single-row transparent seams");
            CheckScale(source, split, "one-row bands", check);
            if (size is { Width: 25, Height: 155 })
            {
                // An off-by-one near a seam must be detectable even with a valid PNG
                // and correct outer dimensions. Corrupt only a disposable preview.
                split.GetPixelSpan(0, 76)[..split.RowBytes].CopyTo(split.GetPixelSpan(0, 77));
                var fault = GridError(source, split);
                check(fault is { Errors: > 0, First: 77, Last: 77 },
                    "a duplicated preview row is detected and localized at a single seam");
            }
        }
    }

    private static void CheckScale(SKBitmap expected, SKBitmap scaled, string name, Action<bool, string> check)
    {
        var (errors, worst, first, last) = GridError(expected, scaled);
        check(errors == 0, $"{name} follows a single continuous pixel grid ({scaled.Width}x{scaled.Height} · {errors} channels · max {worst} · rows {first}…{last})");
    }

    // Skia's scaled blit can use different interpolation precision on x64 and
    // arm64. Independently evaluate the continuous page at destination pixel
    // centres using double precision and a single final rounding per channel.
    private static (int Errors, int Worst, int First, int Last) GridError(SKBitmap original, SKBitmap scaled)
    {
        if (original.ColorType != SKColorType.Bgra8888 || scaled.ColorType != SKColorType.Bgra8888 ||
            original.Width < scaled.Width || original.Height < scaled.Height)
            throw new ArgumentException("The reference comparison requires a downscaled BGRA page.");
        var source = original.GetPixelSpan();
        var actual = scaled.GetPixelSpan();
        int worst = 0, errors = 0, first = -1, last = -1;
        for (var y = 0; y < scaled.Height; y++)
        {
            var v = (y + .5) * original.Height / scaled.Height - .5;
            var top = (int)Math.Floor(v);
            var bottom = Math.Min(top + 1, original.Height - 1);
            var dy = v - top;
            for (var x = 0; x < scaled.Width; x++)
            {
                var u = (x + .5) * original.Width / scaled.Width - .5;
                var left = (int)Math.Floor(u);
                var right = Math.Min(left + 1, original.Width - 1);
                var dx = u - left;
                for (var channel = 0; channel < 4; channel++)
                {
                    var a = left * 4 + channel;
                    var b = right * 4 + channel;
                    var reference = source[top * original.RowBytes + a] * (1 - dx) * (1 - dy)
                                  + source[top * original.RowBytes + b] * dx * (1 - dy)
                                  + source[bottom * original.RowBytes + a] * (1 - dx) * dy
                                  + source[bottom * original.RowBytes + b] * dx * dy;
                    var difference = Math.Abs((int)Math.Round(reference) - actual[y * scaled.RowBytes + x * 4 + channel]);
                    worst = Math.Max(worst, difference);
                    if (difference <= 2) continue;
                    if (first < 0) first = y;
                    last = y;
                    errors++;
                }
            }
        }
        return (errors, worst, first, last);
    }

    private static bool Same(SKBitmap expected, SKBitmap actual)
    {
        if (expected.Height != actual.Height || expected.Width != actual.Width) return false;
        if (actual.GetPixelSpan().SequenceEqual(expected.GetPixelSpan())) return true;
        var rows = Enumerable.Range(0, expected.Height).Where(y =>
            !expected.GetPixelSpan(0, y)[..expected.RowBytes].SequenceEqual(actual.GetPixelSpan(0, y)[..actual.RowBytes])).ToArray();
        Console.WriteLine($"      {rows.Length} pixel rows differ, first {rows[0]}, last {rows[^1]}");
        return false;
    }

    private static void Fractional(SKBitmap page, Action<bool, string> check)
    {
        using var previous = View(page, 0, Height, 1, false);
        var safe = 0;
        const int cases = 42;
        for (var n = 0; n < cases; n++)
        {
            var dy = 47 + n * 12;
            using var next = View(page, dy, Height, 1, false);
            // Retain the same displacement but vary antialiasing and a fraction of
            // the horizontal subpixel phase, as on Chromium text while in motion.
            var raster = next.GetPixelSpan();
            for (var y = 1; y < next.Height - 130; y++)
            for (var x = 1; x < next.Width - 2; x++)
            {
                var index = y * next.RowBytes + x * 4;
                for (var i = index; i < index + 3; i++) raster[i] = (byte)((raster[i] * 7 + raster[i + 4] + 4) / 8);
            }
            var match = ScrollAlignment.Measure(previous, next, default);
            if (match is not { } accepted || accepted.Shift != dy) continue;
            var cut = accepted.Seam + dy;
            // Baselines 14px tall have many quiet gutters. A single row through a
            // glyph is visible even when the displacement and final height are correct.
            var throughInk = false;
            for (var y = cut - 1; y <= cut && !throughInk; y++)
            for (var x = 12; x < page.Width - 12; x++)
                if (page.GetPixel(x, y).Red < 165) { throughInk = true; break; }
            if (!throughInk) safe++;
        }
        check(safe == cases, $"near-identical subpixel text always cuts in a gutter ({safe}/{cases})");
    }

    private static void GlyphGaps(SKBitmap page, Action<bool, string> check)
    {
        // A page with long vertical stems contains pairs of perfectly identical
        // scan lines in the middle of letters, and genuine gutters between lines.
        using var original = View(page, 0, Height, 1, false);
        using var paint = new SKPaint { Color = new SKColor(29, 32, 35) };
        using (var canvas = new SKCanvas(original))
            for (var y = 0; y < 595; y += 27)
                for (var x = 518; x < 676; x += 9)
                    canvas.DrawRect(x, y, 3, 13, paint);
        var safe = 0;
        for (var n = 0; n < 25; n++)
        {
            var offset = 38 + n * 13;
            using var moved = View(page, offset, Height, 1, false);
            using (var canvas = new SKCanvas(moved))
                for (var y = 0; y < 595; y += 27)
                    for (var x = 518; x < 676; x += 9)
                        canvas.DrawRect(x, y - offset, 3, 13, paint);
            var match = ScrollAlignment.Measure(original, moved, default);
            if (match is not { } m || m.Shift != offset) continue;
            var y0 = offset + m.Seam;
            var clear = true;
            for (var x = 12; x < Width - 12 && clear; x++)
                if (original.GetPixel(x, y0 - 1).Red < 165 && original.GetPixel(x, y0).Red < 165) clear = false;
            if (clear) safe++;
        }
        check(safe == 25, $"seam selection protects tall vertical strokes even where two consecutive rows repeat ({safe}/25)");
    }

    private static void RepeatedScanLines(Action<bool, string> check)
    {
        // No font dependencies. A row repeated by pixel density is one feature,
        // while a second block containing the same text makes it ambiguous.
        const int width = 192, rows = 52, offset = 23;
        using var pattern = PixelChecks.Pattern(width, rows + offset);
        static uint[] Expand(SKBitmap source, int start, int repeat, int period = int.MaxValue)
        {
            var result = new uint[width * rows * repeat];
            for (var y = 0; y < rows * repeat; ++y)
            {
                var line = (start + y / repeat) % period;
                MemoryMarshal.Cast<byte, uint>(source.GetPixelSpan(0, line))[..width]
                    .CopyTo(result.AsSpan(y * width, width));
            }
            return result;
        }
        foreach (var scale in new[] { 1, 2, 3 })
        {
            var field = new ScrollField(0, width, 0, rows * scale);
            int Find(uint[] a, uint[] b) => ScrollRegistration.Resolve(a, b, field.Height, width, field, field.Height - 2, default);
            var above = Expand(pattern, 0, scale);
            var below = Expand(pattern, offset, scale);
            check(Find(above, below) == offset * scale && Find(below, above) == -offset * scale,
                $"adjacent identical scan lines retain a bidirectional registration at {scale}x");
            var repeated = Expand(pattern, 0, scale, 13);
            var shifted = Expand(pattern, offset, scale, 13);
            check(Find(repeated, shifted) == 0 && Find(above, shifted) == 0 && Find(repeated, below) == 0,
                $"non-adjacent duplicates in either viewport remain ambiguous at {scale}x");
        }
    }

    private static void MarkerFree(Action<bool, string> check)
    {
        using var page = RenderPage(mark: false);
        using var reference = View(page, 0, Height, 2, true);
        using var join = new ScrollJoiner(reference.Copy());
        using var end = View(page, 622, Height, 2, false);
        var state = join.Append(end);
        using var actual = join.Finish();
        using var expected = View(page, 0, Height + 622, 2, false);
        var safe = state switch
        {
            JoinState.Added => join.LastShift == 1244 && Same(expected, actual),
            JoinState.Uncertain => join.Count == 1 && Same(reference, actual),
            _ => false
        };
        check(safe, $"a featureless overlap must not accept an alias from repeated text ({state}, {join.LastShift})");
    }

    private static void UnrelatedCodeBlocks(Action<bool, string> check)
    {
        // Remove all of the distinguishing values in the shared area. Remaining
        // blocks use the same syntax at the same pitch with different arguments.
        using var page = RenderPage(mark: false);
        using (var canvas = new SKCanvas(page))
        using (var paper = new SKPaint { Color = SKColors.White })
            for (var y = 12; y < page.Height; y += 338)
                canvas.DrawRect(15, y + 190, 737, 107, paper);
        using var first = View(page, 0, Height, 2, true);
        using var skipped = View(page, 622, Height, 2, false);
        using var join = new ScrollJoiner(first.Copy());
        var state = join.Append(skipped);
        using var untouched = join.Finish();
        check(state == JoinState.Uncertain && join.Count == 1 && Same(first, untouched),
            $"matching code prefixes with conflicting arguments cannot manufacture a reverse scroll ({state}, {join.LastShift})");
        using var bridge = View(page, 253, Height, 2, true);
        var recovered = join.Append(bridge) == JoinState.Added && join.LastShift == 506 &&
                        join.Append(skipped) == JoinState.Added && join.LastShift == 738;
        using var result = join.Finish();
        using var expected = View(page, 0, Height + 622, 2, false);
        check(recovered && Same(expected, result), "returning to the missing section reconnects both sides of the rejected jump pixel for pixel");
    }

    private static void Baselines(SKBitmap page, Action<bool, string> check)
    {
        // One narrow lane changes by a pixel while the main text is already settled.
        // Slicing through that lane leaves one glyph offset or a broken baseline.
        using var first = View(page, 0, Height, 1, false);
        int passed = 0, total = 0;
        foreach (var sign in new[] { -1, 1 })
        for (var offset = 49; offset < 500; offset += 11)
        {
            using var moved = View(page, offset, Height, 1, false);
            for (var y = 1; y < Height - 150; y++)
            {
                var span = moved.GetPixelSpan(80, y);
                span[..(68 * 4)].CopyTo(span[(1 * 4)..]);
            }
            var match = sign > 0 ? ScrollAlignment.Measure(first, moved, default) : ScrollAlignment.Measure(moved, first, default);
            total++;
            if (match is not { } m || m.Shift != sign * offset) continue;
            var cut = sign > 0 ? m.Seam + offset : m.Seam;
            var clear = true;
            for (var x = 81; x <= 148; x++)
            {
                var a = first.GetPixel(x, cut - 1);
                var b = first.GetPixel(x, cut);
                if (a.Red < 165 && b.Red < 165 || first.GetPixel(x, cut) != moved.GetPixel(x, cut - offset)) clear = false;
            }
            if (clear) passed++;
        }
        check(passed == total, $"one-pixel horizontal phase changes never split a character in either direction ({passed}/{total})");
    }

    private static void NoOverlap(SKBitmap page, Action<bool, string> check)
    {
        using var reference = View(page, 0, Height, 1, true);
        using var join = new ScrollJoiner(reference.Copy());
        using var skipped = View(page, 1380, Height, 1, false);
        var result = join.Append(skipped);
        using var retained = join.Finish();
        check(result != JoinState.Added && join.Count == 1 && Same(reference, retained), "a jump to a similar code block cannot silently replace missing lines");
        using var back = View(page, 203, Height, 1, true);
        check(join.Append(back) == JoinState.Added && join.LastShift == 203, "scrolling back reconnects to the last trusted frame");
    }

    private static SKBitmap View(SKBitmap page, int offset, int height, int density, bool jump)
    {
        var result = Pixels.New(Width * density, height * density);
        using var g = new SKCanvas(result);
        g.Scale(density);
        g.DrawBitmap(page, 0, -offset, Pixels.Sharp);
        using var ink = new SKPaint { IsAntialias = true };
        var top = height - 114;
        for (var row = 0; row < 29; row++)
        {
            ink.Color = SKColors.White.WithAlpha((byte)(row * 8));
            g.DrawRect(0, top - 29 + row, Width, 1, ink);
        }
        ink.Color = SKColors.White;
        g.DrawRect(0, top, Width, 114, ink);
        ink.Color = new SKColor(224, 226, 231);
        g.DrawRoundRect(25, top, Width - 50, 99, 19, 19, ink);
        ink.Color = SKColors.White;
        g.DrawRoundRect(26, top + 1, Width - 52, 97, 18, 18, ink);
        ink.Color = SKColors.LightGray;
        g.DrawRoundRect(40, top + 17, 150, 8, 4, 4, ink);
        ink.Color = SKColors.Gray;
        g.DrawCircle(Width - 56, top + 74, 15, ink);
        if (!jump) return result;
        var cy = top - 39;
        var cx = Width / 2f;
        ink.Color = SKColors.LightGray;
        g.DrawCircle(cx, cy, 16, ink);
        ink.Color = SKColors.White;
        g.DrawCircle(cx, cy, 15, ink);
        ink.StrokeWidth = 1.5f;
        ink.Color = SKColors.Black;
        g.DrawLine(cx, cy - 7, cx, cy + 6, ink);
        g.DrawLine(cx - 7, cy, cx, cy + 7, ink);
        g.DrawLine(cx + 7, cy, cx, cy + 7, ink);
        return result;
    }

    private static SKBitmap RenderPage(bool mark = true)
    {
        var page = Pixels.New(Width, 3350);
        using var canvas = new SKCanvas(page);
        canvas.Clear(SKColors.White);
        using var face = SKTypeface.FromFamilyName(OperatingSystem.IsMacOS() ? "PingFang SC" : "sans-serif");
        using var text = new SKFont(face, 15);
        using var mono = new SKFont(SKTypeface.Default, 14);
        using var p = new SKPaint { IsAntialias = true };
        var random = new Random(30059);
        for (var y = 12; y < page.Height; y += 338)
        {
            p.Color = new SKColor(32, 36, 42);
            canvas.DrawText($"旅程 {y:D4}   Route {random.Next(10000)} ·  等候北岸的下一班渡轮", 25, y + 16, SKTextAlign.Left, text, p);
            p.Color = new SKColor(243, 243, 244);
            canvas.DrawRoundRect(25, y + 37, 730, 140, 15, 15, p);
            p.Color = new SKColor(32, 36, 42);
            for (var index = 0; index < 5; index++)
                canvas.DrawText($"[{y + index:D4}] route.next({random.Next(12)}, {random.Next(100000)});  // checkpoint : {random.Next(127)}", 44, y + 60 + index * 24, SKTextAlign.Left, mono, p);
            for (var n = 0; n < 3; n++)
            {
                var line = y + 216 + n * 38;
                p.Color = new SKColor(222, 222, 222);
                canvas.DrawRect(26, line + 10, 725, 1, p);
                p.Color = new SKColor(32, 36, 42);
                canvas.DrawText($"北岸灯塔 {random.Next(20)}   Harbor {random.Next(100000):D5}", 28, line, SKTextAlign.Left, text, p);
                canvas.DrawText($"{random.Next(55)}:{random.Next(60):D2}", 469, line, SKTextAlign.Left, mono, p);
                canvas.DrawText($"{random.Next(90)}%", 693, line, SKTextAlign.Left, mono, p);
            }
        }
        // A short distinctive row shared by the first two views. The arrow
        // covers only the blank middle of this row, then disappears at the bottom.
        p.Color = SKColors.Black;
        if (mark) canvas.DrawText("Gate 58 · 17:43   West Quay   港口 07", 28, 655, SKTextAlign.Left, text, p);
        return page;
    }
}
