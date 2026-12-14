using Posyra.Framelet.Core;
using SkiaSharp;

namespace Posyra.Framelet.Proof;

internal static class PixelChecks
{
    public static SKBitmap Pattern(int width, int height, int offset = 0)
    {
        var bitmap = Pixels.New(width, height);
        var random = new Random(310);
        var line = new byte[width * 4];
        for (var y = 0; y < height + offset; y++)
        {
            random.NextBytes(line);
            if (y < offset) continue;
            for (var x = 3; x < line.Length; x += 4) line[x] = 255;
            line.CopyTo(bitmap.GetPixelSpan(0, y - offset));
        }
        bitmap.SetImmutable();
        return bitmap;
    }

    public static void Run(Action<bool, string> check)
    {
        var extent = new Box(0, 0, 150, 95);
        var crop = Box.Between(new(133.1f, 88.1f), new(12.8f, 8.4f));
        check(crop == new Box(12, 8, 122, 81), "reversed fractional drags cover outer pixels");
        check(crop.Change(Grip.Move, -80, 100, extent) == new Box(0, 14, 122, 81), "move stays on source at opposite corners");
        check(crop.Change(Grip.Top | Grip.Right, -200, 100, extent) == new Box(12, 88, 1, 1), "corner grips cannot invert or collapse a crop");
        check(crop.Hit(new(134, 89), 3) == (Grip.Bottom | Grip.Right), "all grip coordinates use exclusive far edges");
        var fit = Viewport.Fit(980, 600, extent, 20);
        var point = new SKPoint(76.5f, 15.4f);
        var pixel = fit.ToView(point);
        var zoom = fit.ZoomAt(pixel.X, pixel.Y, 14);
        check(SKPoint.Distance(point, zoom.ToSource(pixel.X, pixel.Y)) < .001, "zoom preserves cursor pixel");
        var downsampled = new Box(0, 0, 4096, 2303);
        var display = Viewport.Display(1536, 864, downsampled);
        var edge = display.ToView(downsampled);
        var cursor = new SKPoint(1113.25f, 641.5f);
        var detail = display.ZoomAt(cursor.X, cursor.Y, 2.1f);
        check(edge.Left == 0 && edge.Top == 0 && Math.Abs(edge.Right - 1536) < .001 && Math.Abs(edge.Bottom - 864) < .001 &&
            SKPoint.Distance(display.ToSource(cursor.X, cursor.Y), detail.ToSource(cursor.X, cursor.Y)) < .001,
            "rounded HiDPI input has no gutters and preserves the same pixel under the pointer");
        var constrained = Document.Constrain(Tool.Line, new(130, 80), new(149, 94), extent);
        check(Math.Abs(constrained.X - 130 - (constrained.Y - 80)) < .01f && constrained.Y <= 95, "45 degree snap respects image bounds");
        var doc = new Document(150, 95, false, 4);
        var ink = new Ink(new SKColor(246, 82, 54), 3, 18, 9);
        var step = new Mark(Tool.Step, new(43, 33), new(43, 33), ink, "7");
        doc.Add(step);
        check(!doc.CanUndo && doc.Current.Marks.IsEmpty, "no edits before selection");
        doc.Select(crop);
        doc.Add(step);
        check(doc.Current.NextStep(2) == 8, "step labels resume from previous number");
        doc.Undo();
        check(doc.CanRedo && doc.Current.NextStep(2) == 2, "undo restores numbering and redo");
        doc.Redo();
        doc.Replace(0, step.Translate(13, 0));
        check(doc.Current.Hit(new(56, 33), 3) == 0 && doc.Current.Marks[0].A.X == 56, "moved marks remain selectable");
        doc.Undo();
        doc.Remove(0);
        check(!doc.CanRedo && doc.Current.Marks.IsEmpty, "a new gesture discards only the redo branch");
        for (var i = 0; i < 7; i++) doc.Add(step with { Text = i.ToString() });
        while (doc.CanUndo) doc.Undo();
        check(doc.Current.Marks.Length == 3, "bounded undo history retains the latest four changes");
        using var source = Pattern(150, 95);
        using var image = SKImage.FromBitmap(source);
        using var result = Renderer.Flatten(image, new(crop, []));
        check(result.Width == crop.Width && result.Height == crop.Height && result.GetPixel(0, 0) == source.GetPixel(crop.X, crop.Y)
            && result.GetPixel(121, 80) == source.GetPixel(133, 88), "the export has exactly the selected pixels");
        var cover = new Mark(Tool.Cover, new(24.8f, 13.4f), new(84.2f, 62.5f), ink);
        var mosaic = new Mark(Tool.Mosaic, new(17, 9), new(123, 79), ink);
        var text = new Mark(Tool.Text, new(16, 17), default, ink, "敏感信息 • hello\nsecond line");
        using var masked = Renderer.Flatten(image, new(crop, [cover, mosaic, text, step]));
        var opaque = new SKColor(19, 27, 36);
        check(Enumerable.Range(13, 50).All(y => Enumerable.Range(24, 61).All(x => masked.GetPixel(x - crop.X, y - crop.Y) == opaque)),
            "solid concealment overwrites every touched pixel after all text and filters");
        check(source.GetPixel(34, 42) != opaque && masked.GetPixel(0, 0) == source.GetPixel(12, 8), "edit leaves original and unrelated pixels unchanged");
        // Adjacent output must be independent of the covered pixels, even when a filter straddles the boundary.
        using (var replacement = Pixels.New(source.Width, source.Height))
        {
            using (var canvas = new SKCanvas(replacement))
            {
                canvas.DrawImage(image, 0, 0, Pixels.Sharp);
                using var paint = new SKPaint { Color = SKColors.Lime, BlendMode = SKBlendMode.Src };
                canvas.DrawRect(cover.Area.Rect, paint);
            }
            replacement.SetImmutable();
            using var alternate = SKImage.FromBitmap(replacement);
            foreach (var filter in new[] { mosaic, mosaic with { Tool = Tool.Blur } })
            {
                var scene = new Scene(crop, [filter, cover, step]);
                using var a = Renderer.Flatten(image, scene);
                using var b = Renderer.Flatten(alternate, scene);
                check(a.GetPixelSpan().SequenceEqual(b.GetPixelSpan()),
                    $"{filter.Tool} cannot spread covered pixels across a redaction boundary");
            }
        }
        foreach (var tool in Enum.GetValues<Tool>().Except([Tool.Select, Tool.Picker, Tool.Eraser]))
        {
            var mark = new Mark(tool, new(33, 20), new(91, 70), ink, tool == Tool.Step ? "23" : "标注 ABC", [new(33,20), new(64,53), new(91,70)]);
            using var rendered = Renderer.Flatten(image, new(crop, [mark]));
            check(!rendered.GetPixelSpan().SequenceEqual(result.GetPixelSpan()), $"{tool} changes output pixels");
        }
        PresentationChecks.Run(check);
        var defaults = new Services.FrameletSettings { HasCapturePadding = false };
        var rounded = FrameStyle.ForCapture(defaults);
        check(rounded is { Enabled: true, Radius: 32, Padding: 0, Shadow: 0, Backdrop: Services.Backdrop.Transparent },
            "transparent 32px corners remain available on an unpadded capture");
        using (var cut = Renderer.Flatten(image, new(crop, []), rounded.EffectiveRadius(crop.Width, crop.Height)))
        {
            check(cut.Width == crop.Width && cut.Height == crop.Height && cut.GetPixel(0, 0).Alpha == 0 &&
                cut.GetPixel(cut.Width - 1, cut.Height - 1).Alpha == 0 && cut.GetPixel(50, 26) == result.GetPixel(50, 26),
                "transparent rounding clears all outer pixels without affecting the crop's dimensions or center");
            using var copy = Pixels.ToAvalonia(cut);
            using var retained = Pixels.FromAvalonia(copy);
            check(retained.GetPixel(0, 0).Alpha == 0 && retained.GetPixel(40, 20) == cut.GetPixel(40, 20),
                "alpha survives Avalonia clipboard conversion");
            foreach (var format in Enum.GetValues<OutputFormat>())
            {
                using var bitmap = Pixels.Decode(Pixels.Encode(cut, format));
                var corner = bitmap.GetPixel(0, 0);
                check(format == OutputFormat.Jpeg ? corner.Alpha == 255 && corner.Green > 235 : corner.Alpha == 0,
                    $"{format} retains a transparent corner or flattens JPEG onto white");
            }
        }
        (rounded with { Radius = 16 }).Remember(defaults);
        check(FrameStyle.ForCapture(defaults).Radius == 16 && !defaults.HasFrame, "transparent radius persists separately from decorative backgrounds");
        (rounded with { Enabled = false }).Remember(defaults);
        check(!FrameStyle.ForCapture(defaults).Enabled && !defaults.HasRoundedCorners, "remembering Original clears the remaining rounding");
        var style = new FrameStyle(true, Services.Backdrop.Transparent, 24, 20, 0, SKColors.White);
        using (var presentation = style.Render(masked))
        {
            check(presentation.Width == masked.Width + 48 && presentation.Height == masked.Height + 48 &&
                presentation.GetPixel(0, 0).Alpha == 0 && presentation.GetPixel(24, 24).Alpha == 0,
                "transparent presentation uses real alpha and rounded corners");
            check(presentation.GetPixel(60, 60) == opaque, "a presentation frame preserves opaque redactions");
        }
        using (var plain = (style with { Enabled = false }).Render(masked))
            check(plain.GetPixelSpan().SequenceEqual(masked.GetPixelSpan()), "original framing is pixel-identical");
        using var turned = Pixels.Transform(source, 1, false, false);
        using var restored = Pixels.Transform(turned, -1, false, false);
        check(turned.Width == 95 && turned.GetPixel(94, 0) == source.GetPixel(0, 0) && restored.GetPixelSpan().SequenceEqual(source.GetPixelSpan()),
            "90 degree transforms round-trip odd dimensions without resampling");
        foreach (var format in Enum.GetValues<OutputFormat>())
        {
            using var decoded = Pixels.Decode(Pixels.Encode(masked, format));
            check(decoded.Width == masked.Width && decoded.Height == masked.Height && (format != OutputFormat.Png || decoded.GetPixelSpan().SequenceEqual(masked.GetPixelSpan())),
                $"{format} round trip and crop dimensions");
        }
        using var preview = Pixels.ToAvalonia(masked);
        using var copied = Pixels.FromAvalonia(preview);
        check(copied.GetPixelSpan().SequenceEqual(masked.GetPixelSpan()), "Avalonia clipboard conversion keeps BGRA channels and row stride");
        try { Pixels.Validate(20_000, 20_000); check(false, "pixel budget"); }
        catch (InvalidDataException) { check(true, "pixel budget rejects oversized images before allocation"); }
        try { using var bad = Pixels.Decode([0x20, 0x00]); check(false, "invalid format"); }
        catch (InvalidDataException) { check(true, "corrupt clipboard images are rejected"); }
    }
}
