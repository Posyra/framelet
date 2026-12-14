using System.Text;
using SkiaSharp;

namespace Posyra.Framelet.Core;

/// <summary>Resolve missing CJK and symbol glyphs per run, so text measurement and export share the same typefaces.</summary>
internal static class LabelLayout
{
    public static Box Bounds(SKPoint point, string text, float size)
    {
        var extent = Layout(text, size, null, point, default, false);
        return new((int)point.X, (int)point.Y, (int)Math.Ceiling(extent.Width), (int)Math.Ceiling(extent.Height));
    }

    public static SKSize Layout(string text, float size, SKCanvas? canvas, SKPoint origin, SKColor color, bool hasOutline)
    {
        using var font = new SKFont(SKTypeface.Default, size) { Edging = SKFontEdging.Antialias, Subpixel = true };
        using var paint = new SKPaint { Color = color, IsAntialias = true };
        using var halo = new SKPaint
        {
            Color = Contrast(color).WithAlpha(230), Style = SKPaintStyle.Stroke, StrokeJoin = SKStrokeJoin.Round,
            StrokeWidth = Math.Max(2, size * .15f), IsAntialias = true
        };
        var width = 0f;
        var x = 0f;
        var y = size;
        var run = new StringBuilder();
        var current = font;
        var fallbacks = new List<SKFont>();
        try
        {
            foreach (var rune in text.EnumerateRunes())
            {
                if (rune.Value == '\r') continue;
                if (rune.Value == '\n')
                {
                    Flush();
                    y += size * 1.32f;
                    x = 0;
                    continue;
                }
                if (rune.Value == '\t') { run.Append("    "); continue; }
                if (!current.ContainsGlyph(rune.Value))
                {
                    Flush();
                    current = font.ContainsGlyph(rune.Value) ? font : fallbacks.FirstOrDefault(f => f.ContainsGlyph(rune.Value)) ?? Fallback(rune.Value);
                }
                run.Append(rune.ToString());
            }
            Flush();
            return new(width, y + size * .32f);
        }
        finally
        {
            foreach (var fallback in fallbacks) fallback.Dispose();
        }

        SKFont Fallback(int codepoint)
        {
            using var face = SKFontManager.Default.MatchCharacter(codepoint);
            if (face is null) return font;
            var fallback = new SKFont(face, size) { Edging = SKFontEdging.Antialias, Subpixel = true };
            fallbacks.Add(fallback);
            return fallback;
        }

        void Flush()
        {
            if (run.Length == 0) return;
            var value = run.ToString();
            run.Clear();
            if (hasOutline) canvas?.DrawText(value, origin.X + x, origin.Y + y, SKTextAlign.Left, current, halo);
            canvas?.DrawText(value, origin.X + x, origin.Y + y, SKTextAlign.Left, current, paint);
            x += current.MeasureText(value);
            width = Math.Max(width, x);
        }
    }

    public static SKColor Contrast(SKColor color)
    {
        return color.Red * .299 + color.Green * .587 + color.Blue * .114 > 166 ? new SKColor(18, 28, 41) : SKColors.White;
    }
}
