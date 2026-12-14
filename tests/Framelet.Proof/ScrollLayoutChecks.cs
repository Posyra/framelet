using Posyra.Framelet.Core;
using SkiaSharp;

namespace Posyra.Framelet.Proof;

/// <summary>Real pixels in a middle viewport, decorated stationary rails and independent chrome.</summary>
internal static class ScrollLayoutChecks
{
    internal readonly record struct Layout(int Width, int Height, int Left, int Right, int Top, int Bottom)
    {
        public int ContentWidth => Width - Left - Right;
        public int ContentHeight => Height - Top - Bottom;
    }

    public static void Run(Action<bool, string> check)
    {
        ScrollEdgeChecks.Run(check);
        var desktop = new Layout(1100, 610, 247, 321, 65, 86);
        using var content = PixelChecks.Pattern(desktop.ContentWidth, 2400);
        using (var idle = new ScrollJoiner(Frame(desktop, content, 0, 0)))
        {
            var stable = true;
            for (var i = 1; i <= 8; i++)
            {
                using var changed = Frame(desktop, content, 0, i);
                stable &= idle.Append(changed) == JoinState.Unchanged && idle.Count == 1;
            }
            check(stable, "a bouncing icon, blinking caret and changing badge cannot create false progress or failed seams");
            using var moved = Frame(desktop, content, 2, 9);
            check(idle.Append(moved) == JoinState.Added && idle.LastShift == 2,
                "two pixels of scrolling after eight idle animations continue from the original image");
        }
        Series(new(932, 340, 221, 251, 47, 56), [0, 2, 77, 190, 317, 491],
            "a footer with a larger gap below the button than above it", check);
        Series(new(932, 325, 221, 251, 34, 53), [0, 4, 79, 157, 223, 367, 468],
            "a text caret slightly overlapping the footer on a very short side panel", check);
        Series(desktop, [0, 1, 3, 121, 173, 338, 571, 899], "moving center plus two stationary navigation panels", check);
        Series(desktop, [899, 578, 315, 312, 308, 151, 0], "upward reading with independently anchored side panels", check);
        Series(new(1280, 720, 1110, 0, 159, 220), [0, 8, 90, 201, 221, 338], "only the right panel scrolls", check);
        Series(new(948, 382, 0, 821, 46, 148), [0, 1, 55, 104, 249, 275], "only the left panel scrolls", check);
        Series(new(1984, 994, 984, 948, 462, 353), [0, 2, 58, 137, 209, 212], "52px scrolling strip between large fixed panes", check);
        Series(new(950, 490, 220, 460, 100, 120), [0, 86, 89, 144, 220, 286], "low contrast dark-mode lines", check, true);
        Series(new(1056, 623, 245, 289, 78, 104), [0, 171, 308, 480], "recover after a jump beyond all overlap", check, jump: true);
    }

    private static void Series(Layout page, int[] offsets, string name, Action<bool, string> check, bool faint = false, bool jump = false)
    {
        var travel = offsets.Max() - offsets.Min();
        using var content = faint ? Faint(page.ContentWidth, page.ContentHeight + travel) :
            PixelChecks.Pattern(page.ContentWidth, page.ContentHeight + travel + (jump ? 900 : 0));
        using var scroll = new ScrollJoiner(Frame(page, content, offsets[0], 0));
        var ok = true;
        for (var n = 1; n < offsets.Length; n++)
        {
            if (jump && n == 2)
            {
                using var unrelated = Frame(page, content, 1153, 17);
                check(scroll.Append(unrelated) == JoinState.Uncertain && scroll.Count == n,
                    "a lost overlap leaves the last trusted middle frame intact");
            }
            using var next = Frame(page, content, offsets[n], n);
            var result = scroll.Append(next);
            var expected = offsets[n] - offsets[n - 1];
            if (result == JoinState.Added && scroll.LastShift == expected) continue;
            Console.WriteLine($"      {name}: {result}, expected {expected}, got {scroll.LastShift}");
            ok = false;
            break;
        }
        check(ok && scroll.Height == page.Height + travel, $"aligned {name}");
        using var actual = scroll.Finish();
        using var whole = Frame(page with { Height = page.Height + travel }, content, offsets.Min(), 0);
        bool Same(int x, int width) => whole.Height == actual.Height && Enumerable.Range(0, whole.Height).All(y =>
            whole.GetPixelSpan(x, y)[..(width * 4)].SequenceEqual(actual.GetPixelSpan(x, y)[..(width * 4)]));
        check(Same(page.Left, page.ContentWidth), $"all rows and both stationary bars match in {name}");
        check((page.Left == 0 || Same(0, page.Left)) && (page.Right == 0 || Same(page.Width - page.Right, page.Right)),
            $"each side control appears once and the background fills the extension in {name}");
    }

    private static SKBitmap Faint(int width, int height)
    {
        var bitmap = Pixels.New(width, height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(new(26, 29, 34));
        using var paint = new SKPaint { Color = new(30, 33, 38) };
        var random = new Random(421);
        for (var y = 7; y < height; y += 13)
            for (var x = 3; x < width - 6; x += 7)
                if (random.Next(3) > 0) canvas.DrawRect(x, y, random.Next(1, 7), random.Next(2, 9), paint);
        return bitmap;
    }

    internal static SKBitmap Frame(Layout p, SKBitmap source, int offset, int tick)
    {
        var bitmap = Pixels.New(p.Width, p.Height);
        using var canvas = new SKCanvas(bitmap);
        using var ink = new SKPaint { IsAntialias = false };
        void Rect(int x, int y, int width, int height, uint color)
        {
            ink.Color = new(color);
            canvas.DrawRect(x, y, width, height, ink);
        }
        void Rail(int x, int width, bool left)
        {
            if (width == 0) return;
            Rect(x, 0, width, p.Height, left ? 0xFFF1F5FD : 0xFFFFF6EB);
            Rect(left ? x + width - 2 : x, 0, 2, p.Height, 0xFFB9C9CB);
            for (var i = 0; i < 8; i++)
            {
                var y = 22 + i * 31;
                Rect(x + 12, y, 16, 16, (uint)(0xFF286153 + i * 2908));
                Rect(x + 39, y + 2, Math.Min(width - 53, 60 + i * 5), 9, 0xFF304860);
            }
            Rect(x + 16, p.Height - 47, width - 32, 25, 0xFFBEDBDD);
            if (left)
            {
                Rect(x + width - 49, 30 + (tick * 3) % 12, 21, 21, 0xFFFF8801);
                Rect(x + 70 + tick % 3, 262, 2, 18, 0xFF178678);
            }
            else Rect(x + 148, 116, 24, 16, tick % 2 == 0 ? 0xFF2D6DE4 : 0xFFFF667F);
        }
        Rect(0, 0, p.Width, p.Height, 0xFFEACF9C);
        Rect(p.Left, p.Height - p.Bottom, p.ContentWidth, p.Bottom, 0xFFC9F5E3);
        canvas.DrawBitmap(source, SKRect.Create(0, offset, p.ContentWidth, p.ContentHeight),
            SKRect.Create(p.Left, p.Top, p.ContentWidth, p.ContentHeight), Pixels.Sharp);
        Rail(0, p.Left, true);
        Rail(p.Width - p.Right, p.Right, false);
        return bitmap;
    }
}
