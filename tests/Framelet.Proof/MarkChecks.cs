using Posyra.Framelet.Core;
using SkiaSharp;

namespace Posyra.Framelet.Proof;

internal static class MarkChecks
{
    public static void Run(Action<bool, string> check)
    {
        var view = new Viewport(17, 11, .75f, .7f);
        var crop = new Box(12, 15, 480, 350);
        var ink = new Ink(SKColors.Orange, 4, 18, 6);
        Span<MarkHandle> handles = stackalloc MarkHandle[MarkEditing.MaxHandles];
        foreach (var tool in Enum.GetValues<Tool>().Except([Tool.Select, Tool.Eraser, Tool.Picker]))
        {
            var mark = new Mark(tool, new(90, 74), new(210, 162), ink, tool == Tool.Step ? "12" : "Note",
                tool is Tool.Pen or Tool.Marker ? [new(90, 74), new(150, 120), new(210, 162)] : default);
            var n = MarkEditing.Handles(mark, view, handles);
            var stable = true;
            foreach (var handle in handles[..n])
            {
                var edge = MarkEditing.Hit(mark, handle.Point, view);
                var delta = new SKPoint(edge.HasFlag(Grip.Left) ? -19 : 19, edge.HasFlag(Grip.Top) ? -21 : 21);
                var resized = MarkEditing.Change(mark, edge, delta, crop);
                stable &= edge == handle.Grip && resized.IsDrawable && resized != mark && resized.Bounds != mark.Bounds &&
                    MarkEditing.Change(mark, edge, default, crop) == mark;
            }
            var moved = MarkEditing.Change(mark, Grip.Move, new(20_000, -500), crop);
            check(n >= 2 && stable && moved.Bounds.X >= crop.X && moved.Bounds.Y >= crop.Y && moved.Bounds.Right <= crop.Right,
                $"{tool} exposes {n} editable handles at display scale and remains movable inside the crop");
        }
        var line = new Mark(Tool.Arrow, new(110, 200), new(165, 82), ink);
        var snapped = MarkEditing.Change(line, Grip.End, new(85, 130), crop, true);
        check(snapped.A == line.A && Math.Abs(snapped.B.Y - line.A.Y) < .01 && snapped.B.X > line.B.X,
            "Shift snaps an arrow tip around the untouched origin");
        check(MarkEditing.Change(line, Grip.Start, line.B - line.A, crop) == line, "a zero-length direction does not corrupt an arrow");
        var backwards = new Mark(Tool.Rectangle, new(275, 165), new(75, 65), ink);
        var locked = MarkEditing.Change(backwards, Grip.Right | Grip.Bottom, new(90, 20), crop, true);
        check(locked.B == backwards.B && locked.Area.Width == locked.Area.Height * 2, "reversed shapes keep the opposite corner and ratio when constrained");
        var stroke = new Mark(Tool.Pen, new(40, 45), new(150, 45), ink, Path: [new(40, 45), new(95, 45), new(150, 45)]);
        var rotated = MarkEditing.Change(stroke, Grip.End, new(-110, 110), crop);
        check(rotated.Path[1] == new SKPoint(40, 100) && rotated.Path[2] == new SKPoint(40, 155) &&
            stroke.Path[1] == new SKPoint(95, 45), "rotating a horizontal stroke transforms every sample without changing the undo snapshot");
        var text = new Mark(Tool.Text, new(82, 90), new(82, 90), ink, "你好\nHello");
        var enlarged = MarkEditing.Change(text, Grip.Right | Grip.Bottom, new(32, 55), crop);
        check(enlarged.Ink.TextSize > ink.TextSize && enlarged.A == text.A && enlarged.Text == text.Text,
            "font scaling preserves editable multilingual text and its pinned baseline origin");
        var scene = new Scene(crop, [line, backwards]);
        check(scene.SelectAt(new(165, 82), 3) == 0 && scene.SelectAt(new(215, 111), 3) == 1,
            "empty outlines let the pointer pick a nested arrow or drag the outline by its interior");
    }
}
