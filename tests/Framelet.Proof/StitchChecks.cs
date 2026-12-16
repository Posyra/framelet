using Posyra.Framelet.Core;
using SkiaSharp;

namespace Posyra.Framelet.Proof;

internal static class StitchChecks
{
    public static void Run(Action<bool, string> check)
    {
        ChatScrollChecks.Run(check);
        ScrollingFixtures.Test(check);
        ScrollLayoutChecks.Run(check);
        ContinuousCapture(check);
        LongPageChecks.Storage(check);
        PageRenderChecks.Run(check);
        using var join = new ScrollJoiner(PixelChecks.Pattern(310, 250));
        using var duplicate = PixelChecks.Pattern(310, 250);
        check(join.Append(duplicate) == JoinState.Unchanged && join.Height == 250, "scrolling ignores repeated frames");
        foreach (var offset in new[] { 21, 148, 207 })
        {
            using var next = PixelChecks.Pattern(310, 250, offset);
            check(join.Append(next) == JoinState.Added && join.Height == 250 + offset, $"vertical shift detected at {offset} source pixels");
        }
        using var result = join.Finish();
        using var expected = PixelChecks.Pattern(310, 457);
        check(result.GetPixelSpan().SequenceEqual(expected.GetPixelSpan()), "the entire stitched raster matches a single long reference");
        using var unrelated = PixelChecks.Pattern(310, 250, 1350);
        check(join.Append(unrelated) == JoinState.Uncertain && join.Height == 457, "unrelated content cannot corrupt a valid capture");
        using var resized = PixelChecks.Pattern(207, 111);
        check(join.Append(resized) == JoinState.Resized && join.Count == 4, "display changes never silently alter a scroll region");
        using var sticky = new ScrollJoiner(Page(0, 260));
        using var second = Page(87, 260);
        using var third = Page(171, 260);
        check(sticky.Append(second) == JoinState.Added && sticky.Append(third) == JoinState.Added && sticky.Append(third) == JoinState.Unchanged,
            "sticky bars survive an extra duplicate sample");
        using var joined = sticky.Finish();
        using var whole = Page(0, 431);
        check(joined.GetPixelSpan().SequenceEqual(whole.GetPixelSpan()), "fixed header and footer appear once with no overlapping lines");
        check(sticky.CorrectLast(-30) == JoinState.Reversed && sticky.CorrectLast(261) == JoinState.Uncertain && sticky.Height == 431,
            "a correction cannot cross the original direction, exceed a frame or alter the accepted image on error");
        check(sticky.CorrectLast(80) == JoinState.Added && sticky.Height == 427 && sticky.Count == 3 && sticky.LastShift == 80,
            "review may replace the final seam without advancing");
        check(sticky.CorrectLast(84) == JoinState.Added && sticky.CanUndo && sticky.Height == 431,
            "successive adjustments do not advance the frame counter");
        using var fixedUp = sticky.Finish();
        check(fixedUp.GetPixelSpan().SequenceEqual(whole.GetPixelSpan()) && sticky.Undo() && sticky.Height == 347 && sticky.Count == 2,
            "a corrected sticky page is pixel-exact and undo still restores the previous viewport");
        using var reverse = new ScrollJoiner(Page(87, 260));
        using var top = Page(0, 260);
        check(reverse.Append(top, manualShift: 87) == JoinState.Added && reverse.CorrectLast(-87) == JoinState.Added &&
            reverse.OriginalOffset == 87 && reverse.Direction == -1, "the first seam can still change direction before the next sample");
        using var fixedReverse = reverse.Finish();
        using var correctReverse = Page(0, 347);
        check(fixedReverse.GetPixelSpan().SequenceEqual(correctReverse.GetPixelSpan()), "an upward correction preserves first-frame placement and both edges");
        var clips = new[] { Clip.Picture(second), Clip.Picture(resized) };
        using var side = Combine.Join(clips, true, 9, SKColors.White, default);
        using var stack = Combine.Join(clips, false, 15, SKColors.Transparent, default);
        check(side.Width == 310 + 207 + 9 && side.Height == 260 && stack.Width == 310 && stack.Height == 386,
            "manual horizontal and vertical joins preserve pixels and requested spacing");
        var pages = Enumerable.Range(0, 21).Select(i =>
        {
            using var p = PixelChecks.Pattern(19 + i % 4, 1787, i);
            return Clip.Picture(p);
        }).ToArray();
        using var tall = Combine.Join(pages, false, 3, SKColors.Aquamarine, default);
        using var last = pages[^1].Open(22);
        check(tall.Height == 21 * 1787 + 60 && tall.GetPixel(9, 1787) == SKColors.Aquamarine &&
            tall.GetPixel(1, tall.Height - 1) == last.GetPixel(0, last.Height - 1),
            "a native-resolution manual stack of 21 pictures crosses the former limit with the final row and spacing intact");
    }

    private static void ContinuousCapture(Action<bool, string> check)
    {
        using var sequence = new ScrollJoiner(PixelChecks.Pattern(80, 96));
        var offset = 0;
        var previous = 0;
        for (var i = 0; i < 512; i++)
        {
            previous = offset;
            offset += 1 + i % 3;
            using var sample = PixelChecks.Pattern(80, 96, offset);
            if (sequence.Append(sample) != JoinState.Added) break;
        }
        using var actual = sequence.Finish();
        using var expected = PixelChecks.Pattern(80, 96 + offset);
        check(sequence.Count == 513 && actual.GetPixelSpan().SequenceEqual(expected.GetPixelSpan()),
            $"continuous one-to-three pixel scrolling remains pixel-exact after 512 appends (height {sequence.Height}, count {sequence.Count})");
        check(sequence.RetainedStrips < 40, $"small steps compact into {sequence.RetainedStrips} immutable strips while preserving the adjustable seam");
        using var detail = sequence.Preview();
        using var newest = PixelChecks.Pattern(80, 120, sequence.Height - 120);
        check(detail.Overview.Width < 40 && detail.Detail is { Width: 80 } end && end.GetPixelSpan().SequenceEqual(newest.GetPixelSpan()),
            "a very tall downward preview shows the bottom edge at source detail, not enlarged overview pixels");
        using var preview = sequence.Thumbnail(110, 230);
        check(preview.Height == 230 && sequence.Undo() && sequence.Height == 96 + previous,
            "live preview and undo keep working after hundreds of small shifts");
        using var backwards = new ScrollJoiner(PixelChecks.Pattern(60, 80, 512));
        for (var y = 510; y >= 0; y -= 2)
        {
            using var sample = PixelChecks.Pattern(60, 80, y);
            if (backwards.Append(sample, manualShift: -2) != JoinState.Added) break;
        }
        var repaired = backwards.CorrectLast(-1) == JoinState.Added && backwards.CorrectLast(-2) == JoinState.Added;
        using var upward = backwards.Finish();
        using var reverseExpected = PixelChecks.Pattern(60, 592);
        using var undoExpected = PixelChecks.Pattern(60, 590, 2);
        using var reverseDetail = backwards.Preview();
        using var earliest = PixelChecks.Pattern(60, 90);
        check(reverseDetail.Detail is { Width: 60 } beginning && beginning.GetPixelSpan().SequenceEqual(earliest.GetPixelSpan()),
            "an upward preview uses unscaled pixels from the leading edge");
        var undone = backwards.Undo();
        using var reversed = backwards.Finish();
        check(repaired && undone && backwards.RetainedStrips < 30 && upward.GetPixelSpan().SequenceEqual(reverseExpected.GetPixelSpan()) &&
            reversed.GetPixelSpan().SequenceEqual(undoExpected.GetPixelSpan()),
            "upward block compaction, two seam adjustments and undo preserve every original pixel");
        using var large = new ScrollJoiner(PixelChecks.Pattern(24, Pixels.MaxEdge - 5));
        using var last = PixelChecks.Pattern(24, Pixels.MaxEdge - 5, 7);
        check(large.Append(last, manualShift: 7) == JoinState.Added && large.Height == Pixels.MaxEdge + 2 &&
            large.CorrectLast(6) == JoinState.Added && large.CorrectLast(7) == JoinState.Added,
            "append and seam correction can cross the former 32768 row limit");
        using var longPage = large.Finish();
        check(longPage.Height == 32770 && longPage.GetPixel(23, 32769) == last.GetPixel(23, last.Height - 1) && large.Undo(),
            "the former edge boundary retains the exact final pixel and undo state");
    }

    private static SKBitmap Page(int offset, int height)
    {
        var page = Pixels.New(310, height);
        using var content = PixelChecks.Pattern(310, height - 43, offset);
        using (var canvas = new SKCanvas(page))
        {
            canvas.Clear(SKColors.White);
            canvas.DrawBitmap(content, 0, 25, Pixels.Sharp);
        }
        page.SetImmutable();
        return page;
    }
}
