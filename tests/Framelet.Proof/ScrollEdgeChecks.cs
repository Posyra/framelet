using Posyra.Framelet.Core;
using SkiaSharp;
using static Posyra.Framelet.Proof.ScrollLayoutChecks;

namespace Posyra.Framelet.Proof;

/// <summary>Adversarial overlaps with small but identifiable landmarks and unrelated animation.</summary>
internal static class ScrollEdgeChecks
{
    public static void Run(Action<bool, string> check)
    {
        var list = new Layout(958, 660, 238, 194, 62, 86);
        using var source = Rows(list.ContentWidth, 1760, 24);
        Series(list, source, [0, 1, 206, 260, 298, 513, 821], "nearly identical rows with 7 × 7 identifiers", check);
        Series(list, source, [750, 635, 402, 189, 80, 0], "reverse through visually identical cards", check);
        Series(list, source, [0, 24, 96, 264, 600, 624], "exact multiples of an otherwise repeating row", check);
        Series(list with { Width = list.ContentWidth, Left = 0, Right = 0 }, source, [0, 24, 96, 264, 600, 624],
            "a borderless repeating list scrolled by whole rows", check);
        Series(list, source, [0, 387, 802, 1214], "three fast scrolls with only four common rows", check);
        using (var interrupted = new ScrollJoiner(Frame(list, source, 0, 0)))
        using (var jumped = Frame(list, source, 1068, 1))
            check(interrupted.Append(jumped) == JoinState.Uncertain && interrupted.Height == list.Height,
                "a skipped page in the same repeated template cannot create a false match");
        var shortPane = list with { Height = 387, Top = 76, Bottom = 56 };
        Series(shortPane, source, [0, 112, 269, 315, 321], "short repeated list dominated by fixed UI", check);
        EdgeDetail(check);
        IdleMotion(check);
        Animated(check);
        MovingChrome(check);
        SubtleChanges(check);
    }

    private static SKBitmap Rows(int width, int height, int pitch)
    {
        var result = Pixels.New(width, height);
        using var canvas = new SKCanvas(result);
        canvas.Clear(SKColors.White);
        using var pen = new SKPaint { IsAntialias = false };
        for (var row = 0; row * pitch < height; row++)
        {
            var y = row * pitch;
            pen.Color = new(220, 229, 230);
            canvas.DrawRect(0, y, width, 1, pen);
            pen.Color = new((byte)(7 + row * 51), (byte)(40 + row * 83), (byte)(175 + row * 11));
            canvas.DrawRect(19, y + 7, 7, 7, pen);
            for (var x = 51; x < width - 10; x += 99)
            {
                pen.Color = new(97, 105, 126);
                for (var n = 0; n < 9; n++) canvas.DrawRect(x + n * 8, y + 6 + n % 4, 3 + n % 3, 10 - n % 5, pen);
            }
        }
        return result;
    }

    private static void Series(Layout p, SKBitmap content, int[] positions, string label, Action<bool, string> check)
    {
        using var join = new ScrollJoiner(Frame(p, content, positions[0], 0));
        for (var i = 1; i < positions.Length; i++)
        {
            using var frame = Frame(p, content, positions[i], i);
            var expected = positions[i] - positions[i - 1];
            var state = join.Append(frame);
            if (state != JoinState.Added || join.LastShift != expected)
            {
                check(false, $"{label} at step {i}: expected {expected}, got {state}, last {join.LastShift}");
                return;
            }
        }
        using var actual = join.Finish();
        using var whole = Frame(p with { Height = p.Height + positions.Max() - positions.Min() }, content, positions.Min(), 0);
        check(actual.GetPixelSpan().SequenceEqual(whole.GetPixelSpan()), $"every identifier survives {label}");
    }

    private static void EdgeDetail(Action<bool, string> check)
    {
        var p = new Layout(932, 474, 221, 251, 52, 62);
        using var content = Pixels.New(p.ContentWidth, 989);
        using var card = PixelChecks.Pattern(content.Width - 28, content.Height);
        using (var canvas = new SKCanvas(content))
        using (var ink = new SKPaint { Color = SKColors.DarkSlateGray })
        {
            canvas.Clear(SKColors.AliceBlue);
            canvas.DrawBitmap(card, 14, 0, Pixels.Sharp);
            // A pair of very thin nested indicators appear only at opposite ends of
            // the content. Neither should be mistaken for a stationary outer rail.
            canvas.DrawRect(4, 812, 1, 166, ink);
            canvas.DrawRect(content.Width - 6, 2, 2, 124, ink);
        }
        Series(p, content, [0, 1, 3, 22, 68, 171, 274, 377, 480, 583, 629], "a thin leading rule emerging outside the card edge", check);
        Series(p, content, [629, 583, 480, 377, 274, 171, 68, 22, 3, 1, 0], "a nested indicator emerging during upward scrolling", check);
    }

    private static void IdleMotion(Action<bool, string> check)
    {
        using var page = PixelChecks.Pattern(940, 716);
        using var icon = PixelChecks.Pattern(24, 24, 5);
        SKBitmap Blink(int dy)
        {
            var image = page.Copy();
            using var canvas = new SKCanvas(image);
            foreach (var y in new[] { 84, 424 }) canvas.DrawBitmap(icon, 180, y + dy, Pixels.Sharp);
            return image;
        }
        using var join = new ScrollJoiner(Blink(0));
        using var next = Blink(7);
        var state = join.Append(next);
        check(state == JoinState.Unchanged && join.Height == page.Height,
            $"two independently located animated icons cannot drag the whole viewport ({state}, {join.LastShift})");
        SKBitmap Thumb(int dy)
        {
            var image = page.Copy();
            using var canvas = new SKCanvas(image);
            using var ink = new SKPaint { Color = SKColors.MistyRose };
            canvas.DrawRect(921, 0, 19, 716, ink);
            ink.Color = SKColors.DeepPink;
            canvas.DrawRoundRect(924, 52 + dy, 12, 386, 6, 6, ink);
            return image;
        }
        using var bar = new ScrollJoiner(Thumb(0));
        using var dragged = Thumb(174);
        state = bar.Append(dragged);
        check(state != JoinState.Added && bar.Count == 1, $"a large scrollbar thumb alone cannot create a long screenshot ({state})");
    }

    private static void Animated(Action<bool, string> check)
    {
        var p = new Layout(962, 605, 311, 245, 43, 59);
        using var source = PixelChecks.Pattern(p.ContentWidth, 1800);
        SKBitmap Sample(int offset, int tick)
        {
            var frame = Frame(p, source, offset, tick);
            using var canvas = new SKCanvas(frame);
            using var ad = PixelChecks.Pattern(126, 90, 2 + 4 * tick);
            canvas.DrawBitmap(ad, p.Left + 124, p.Top + 170, Pixels.Sharp);
            using var ink = new SKPaint { Color = tick % 2 == 0 ? SKColors.Orange : SKColors.DarkCyan };
            canvas.DrawCircle(p.Left + 59, 200 + tick % 6, 19, ink);
            canvas.DrawRect(p.Width - p.Right - 9, p.Top + tick * 6, 8, 108, ink);
            return frame;
        }
        using var join = new ScrollJoiner(Sample(0, 0));
        int[] offsets = [0, 1, 7, 113, 359, 431, 793];
        for (var n = 1; n < offsets.Length; n++)
        {
            using var next = Sample(offsets[n], n);
            if (join.Append(next) != JoinState.Added || join.LastShift != offsets[n] - offsets[n - 1]) break;
        }
        check(join.Height == p.Height + offsets[^1] && join.HasFixedSides,
            $"a moving media tile, time badge and scrollbar inside the moving pane keep true travel ({join.Height - p.Height})");
    }

    private static void MovingChrome(Action<bool, string> check)
    {
        using var page = PixelChecks.Pattern(600, 1560);
        SKBitmap Overlay(int offset, int top, int bottom, int height = 564)
        {
            var result = Pixels.New(page.Width, height);
            using var canvas = new SKCanvas(result);
            canvas.DrawBitmap(page, 0, -offset, Pixels.Sharp);
            using var paint = new SKPaint { Color = SKColors.LightBlue };
            canvas.DrawRect(0, 0, page.Width, top, paint);
            paint.Color = SKColors.Turquoise;
            canvas.DrawRect(0, height - bottom, page.Width, bottom, paint);
            for (var n = 0; n < 53; n++)
            {
                paint.Color = SKColors.White.WithAlpha((byte)(n * 4));
                canvas.DrawRect(0, height - bottom - 53 + n, page.Width, 1, paint);
            }
            return result;
        }
        using var join = new ScrollJoiner(Overlay(0, 126, 62));
        using var second = Overlay(92, 40, 84);
        using var third = Overlay(277, 41, 35);
        using var fourth = Overlay(419, 96, 91);
        var ok = join.Append(second) == JoinState.Added && join.Append(third) == JoinState.Added && join.Append(fourth) == JoinState.Added;
        using var expected = Overlay(0, 126, 91, 564 + 419);
        using var actual = join.Finish();
        check(ok && actual.GetPixelSpan().SequenceEqual(expected.GetPixelSpan()),
            "a collapsing app bar, a growing composer and a changing fade leave only the leading and trailing chrome");
    }

    private static void SubtleChanges(Action<bool, string> check)
    {
        using var join = new ScrollJoiner(PixelChecks.Pattern(700, 533));
        using var sample = PixelChecks.Pattern(700, 533, 223);
        using var changed = sample.Copy();
        var pixels = changed.GetPixelSpan();
        for (var i = 0; i < pixels.Length; i += 4)
            for (var j = 0; j < 3; j++) pixels[i + j] ^= 1;
        check(join.Append(changed) == JoinState.Added && join.LastShift == 223,
            "small colour differences across every moving pixel still permit precise registration");
    }
}
