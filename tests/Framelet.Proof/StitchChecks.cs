using Posyra.Framelet.Core;
using SkiaSharp;

namespace Posyra.Framelet.Proof;

internal static class StitchChecks
{
    public static void Run(Action<bool, string> check)
    {
        ScrollingFixtures.Test(check);
        using var join = new ScrollJoiner(PixelChecks.Pattern(310, 250), 5);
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
        using var sticky = new ScrollJoiner(Page(0, 260), 3);
        using var second = Page(87, 260);
        using var third = Page(171, 260);
        check(sticky.Append(second) == JoinState.Added && sticky.Append(third) == JoinState.Added && sticky.Append(third) == JoinState.Limit,
            "sticky bars are detected and capture honors the frame budget");
        using var joined = sticky.Finish();
        using var whole = Page(0, 431);
        check(joined.GetPixelSpan().SequenceEqual(whole.GetPixelSpan()), "fixed header and footer appear once with no overlapping lines");
        var clips = new[] { Clip.Picture(second), Clip.Picture(resized) };
        var side = Combine.Join(clips, true, 9, SKColors.White, default);
        var stack = Combine.Join(clips, false, 15, SKColors.Transparent, default);
        check(side.Width == 310 + 207 + 9 && side.Height == 260 && stack.Width == 310 && stack.Height == 386,
            "manual horizontal and vertical joins preserve pixels and requested spacing");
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
