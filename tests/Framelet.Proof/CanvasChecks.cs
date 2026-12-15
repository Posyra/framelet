using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Everywhere.Modding.Testing;
using Posyra.Framelet.Core;
using Posyra.Framelet.Services;
using Posyra.Framelet.Views;
using SkiaSharp;

namespace Posyra.Framelet.Proof;

internal static class CanvasChecks
{
    public static void Drag(Window window, Point begin, Point end)
    {
        window.MouseMove(begin);
        window.MouseDown(begin, MouseButton.Left);
        window.MouseMove((begin + end) / 2, RawInputModifiers.LeftMouseButton);
        window.MouseMove(end, RawInputModifiers.LeftMouseButton);
        window.MouseUp(end, MouseButton.Left);
    }

    public static async Task RunAsync(IModTestContext host, string output, Action<bool, string> check)
    {
        using var content = new PixelCanvas(PixelChecks.Pattern(960, 600), new FrameletSettings(), true);
        var window = new Window { Width = 960, Height = 600, Content = content, WindowDecorations = WindowDecorations.None };
        window.Show();
        try
        {
            await PickerChecks.SettleAsync(host, window);
            var selected = 0;
            content.SelectionCompleted += () => selected++;
            window.MouseMove(new Point(225, 150));
            Renders.Save(content, output, "lens");
            Drag(window, new(720, 480), new(120, 100));
            check(content.Scene.Crop == new Box(120, 100, 600, 380) && selected == 1, $"pointer drag commits one crop ({content.Scene.Crop})");
            Drag(window, new(720, 480), new(760, 520));
            check(content.Scene.Crop == new Box(120, 100, 640, 420), "dragging a corner resizes instead of starting a new crop");
            Drag(window, new(340, 230), new(400, 270));
            check(content.Scene.Crop == new Box(180, 140, 640, 420), "dragging inside a selection moves it");
            content.SetTool(Tool.Arrow);
            Drag(window, new(500, 270), new(320, 360));
            content.SetTool(Tool.Pen);
            Drag(window, new(330, 190), new(490, 190));
            content.SetTool(Tool.Step);
            Drag(window, new(600, 250), new(602, 251));
            check(content.Scene.Marks is [{ Tool: Tool.Arrow }, { Tool: Tool.Pen }, { Tool: Tool.Step, Text: "1" }], "tool gestures commit arrow, continuous path and numbered step");
            content.SetTool(Tool.Select);
            Drag(window, new(600, 250), new(602, 292));
            check(content.Scene.Marks[^1].A == new SKPoint(602, 292), "a selected annotation moves without shifting the crop");
            content.Nudge(-1, 0, false);
            check(content.Scene.Marks[^1].A.X == 601, "arrow nudging moves only the selected mark");
            content.DeleteSelected();
            content.Undo();
            check(content.Scene.Marks.Length == 3, "Delete and Undo restore a single selected mark");
            content.SetTool(Tool.Select);
            var cropBefore = content.Scene.Crop;
            var arrowBefore = content.Scene.Marks[0];
            Drag(window, new(320, 360), new(240, 404));
            var arrowAfter = content.Scene.Marks[0];
            check(arrowAfter.B == new SKPoint(240, 404) && arrowAfter.A == arrowBefore.A && content.Selected == 0 && content.Scene.Crop == cropBefore,
                "dragging an unselected arrow tip redirects it without moving the crop or tail");
            content.ReverseArrow();
            check(content.Scene.Marks[0].A == arrowAfter.B && content.Scene.Marks[0].B == arrowAfter.A,
                "one-click reverse swaps the exact endpoints");
            content.Undo(); content.Undo();
            check(content.Scene.Marks[0] == arrowBefore, "one undo step for the entire gesture and one for reverse");
            Drag(window, new(390, 190), new(390, 190));
            Drag(window, new(490, 190), new(480, 214));
            check(content.Scene.Marks[1].Path[^1] == new SKPoint(480, 214), "the horizontal pen endpoint can pivot around its anchor");
            content.DuplicateSelected();
            check(content.Selected == 3 && content.Scene.Marks.Length == 4 && content.Scene.Marks[3].Path[0] != content.Scene.Marks[1].Path[0],
                "duplicate makes an independently editable path");
            content.DeleteSelected();
            content.SetTool(Tool.Rectangle);
            Drag(window, new(408, 368), new(685, 494));
            content.SetTool(Tool.Select);
            Drag(window, new(506, 442), new(506, 442));
            var rectangle = content.Document.Current;
            window.MouseDown(new(685, 494), MouseButton.Left);
            window.MouseMove(new(761, 517), RawInputModifiers.LeftMouseButton);
            check(content.Scene.Marks[^1].Area.Right == 761 && content.Document.Current == rectangle,
                "live resize follows the pointer without committing intermediate samples");
            content.AbortGesture();
            window.MouseUp(new(761, 517), MouseButton.Left);
            check(content.Scene == rectangle, "cancel discards the complete resize preview");
            Drag(window, new(685, 494), new(761, 517));
            content.Nudge(4, 0, true);
            check(content.Scene.Marks[^1].Area == new Box(408, 368, 357, 149) && content.Scene.Crop == cropBefore,
                "dragging a corner and keyboard resizing target the selected annotation");
            Renders.Save(content, output, "selected-rectangle");
            content.SetTool(Tool.Cover);
            Drag(window, new(190, 150), new(295, 220));
            Renders.Save(content, output, "canvas");
            using var shown = Pixels.Decode(await File.ReadAllBytesAsync(Path.Combine(output, "canvas.png")));
            using var snapshot = content.Snapshot();
            using var final = Renderer.Flatten(snapshot, content.Scene);
            check(shown.GetPixel(238, 184) == final.GetPixel(58, 44) && shown.GetPixel(238, 184) == new SKColor(19, 27, 36),
                "Skia compositor cover agrees with the exported image");
            content.Zoom(1.5, new Point(500, 280));
            await AppearanceChecks.UntilAsync(host, () => !content.IsZooming);
            check(content.View.Scale > 1.49f && content.Scene.Crop == new Box(180, 140, 640, 420), "viewport zoom leaves the export geometry unchanged");
            content.IsPanning = true;
            Drag(window, new(250, 160), new(940, 580));
            content.IsPanning = false;
            var visible = content.View.ToView(content.Document.Image);
            check(visible.Left <= 0 && visible.Top <= 0 && visible.Right >= 960 && visible.Bottom >= 600, "panning cannot uncover a frozen display edge");
            content.Zoom(.001);
            await AppearanceChecks.UntilAsync(host, () => !content.IsZooming);
            check(content.View.ToView(content.Document.Image) == SKRect.Create(960, 600) && content.DisplayZoom == 1,
                "zooming out stops at full display coverage");
            content.Zoom(1.2, new Point(400, 335));
            content.Zoom(1.2, new Point(400, 335));
            await AppearanceChecks.UntilAsync(host, () => !content.IsZooming);
            var anchor = content.View.ToSource(400, 335);
            check(Math.Abs(content.View.Scale - 1.44) < .001 && Math.Abs(anchor.X - 400) < .01 && Math.Abs(anchor.Y - 335) < .01,
                "consecutive wheel steps share the same pointer anchor and accumulate without drift");
            content.ResetZoom();
            await Task.Delay(35);
            window.MouseDown(new(480, 300), MouseButton.Middle);
            var held = content.View;
            await Task.Delay(179);
            check(!content.IsZooming && content.View == held, "a gesture locks the painted transform and cancels the pending zoom");
            window.MouseUp(new(480, 300), MouseButton.Middle);
        }
        finally { window.Close(); }
        await CheckOverviewAsync(host, output, check);
    }

    private static async Task CheckOverviewAsync(IModTestContext host, string output, Action<bool, string> check)
    {
        var source = Pixels.New(3840, 12374);
        var paper = new SKColor(220, 251, 244);
        source.Erase(paper);
        var settings = new FrameletSettings { HasRoundedCorners = true, CaptureRadius = 34, Motion = MotionChoice.Off };
        using var canvas = new PixelCanvas(source, settings, false) { Style = FrameStyle.ForCapture(settings) };
        var window = new Window { Width = 1080, Height = 720, Content = canvas, WindowDecorations = WindowDecorations.None };
        window.Show();
        try
        {
            await PickerChecks.SettleAsync(host, window);
            canvas.Zoom(4, new Point(291, 123));
            canvas.Zoom(.04 / canvas.View.Scale, new Point(712, 301));
            var page = canvas.View.ToView(canvas.Document.Image);
            check(Math.Abs(canvas.View.Scale - .04) < .00001 && page.Top >= 70 && page.Bottom <= 620 &&
                Math.Abs(page.MidX - 540) < .5, "4% zoom recenters the entire 3840 × 12374 page between the toolbars");
            using var first = Raster();
            Renders.Save(canvas, output, "long-overview", 2);
            check(HasClearDesk(first, page) && first.GetPixel((int)page.MidX * 2, (int)page.MidY * 2) == paper,
                "2x full-page view has no dimmed surround, selection border, handles or size badge");
            canvas.Zoom(.8); canvas.Zoom(1.25);
            using var second = Raster();
            check(first.GetPixelSpan().SequenceEqual(second.GetPixelSpan()), "repeated zoom at the same scale produces a pixel-identical desk");
            canvas.Select(new Box(800, 2100, 2200, 6400));
            using var cropped = Raster();
            check(cropped.GetPixel(80, 80).Alpha == 0 && cropped.GetPixel((int)page.MidX * 2, (int)page.MidY * 2) == paper &&
                cropped.GetPixel((int)page.MidX * 2, (int)(page.Top + 20) * 2) != paper,
                "the dim mask of an explicit crop stays on the image, with an unobscured interior");

            SKBitmap Raster()
            {
                using var target = new RenderTargetBitmap(PixelSize.FromSize(canvas.Bounds.Size, 2), new(192, 192));
                target.Render(canvas);
                return Pixels.FromAvalonia(target);
            }

            static bool HasClearDesk(SKBitmap raster, SKRect page)
            {
                var bytes = raster.GetPixelSpan();
                for (var y = 0; y < raster.Height; y++)
                    for (var x = 0; x < raster.Width; x++)
                        if ((x < page.Left * 2 - 1 || x > page.Right * 2 + 1 || y < page.Top * 2 - 1 || y > page.Bottom * 2 + 1) &&
                            bytes[y * raster.RowBytes + x * 4 + 3] != 0) return false;
                return true;
            }
        }
        finally { window.Close(); }
    }
}
