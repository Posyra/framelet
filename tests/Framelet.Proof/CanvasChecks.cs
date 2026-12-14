using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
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
            content.SetTool(Tool.Cover);
            Drag(window, new(190, 150), new(295, 220));
            Renders.Save(content, output, "canvas");
            using var shown = Pixels.Decode(await File.ReadAllBytesAsync(Path.Combine(output, "canvas.png")));
            using var snapshot = content.Snapshot();
            using var final = Renderer.Flatten(snapshot, content.Scene);
            check(shown.GetPixel(238, 184) == final.GetPixel(58, 44) && shown.GetPixel(238, 184) == new SKColor(19, 27, 36),
                "Skia compositor cover agrees with the exported image");
            content.Zoom(1.5, new Point(500, 280));
            check(content.View.Scale > 1.49f && content.Scene.Crop == new Box(180, 140, 640, 420), "viewport zoom leaves the export geometry unchanged");
            content.IsPanning = true;
            Drag(window, new(250, 160), new(940, 580));
            content.IsPanning = false;
            var visible = content.View.ToView(content.Document.Image);
            check(visible.Left <= 0 && visible.Top <= 0 && visible.Right >= 960 && visible.Bottom >= 600, "panning cannot uncover a frozen display edge");
            content.Zoom(.001);
            check(content.View.ToView(content.Document.Image) == SKRect.Create(960, 600) && content.DisplayZoom == 1,
                "zooming out stops at full display coverage");
        }
        finally { window.Close(); }
    }
}
