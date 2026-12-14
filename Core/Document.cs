using System.Collections.Immutable;
using SkiaSharp;

namespace Posyra.Framelet.Core;

internal enum Tool
{
    Select, Rectangle, Ellipse, Arrow, Line, Pen, Marker, Text, Step, Mosaic, Blur, Cover, Spotlight, Ruler, Eraser, Picker
}

internal readonly record struct Ink(SKColor Color, float Width, float TextSize, int BlockSize, bool IsFilled = false, bool HasOutline = true);

/// <summary>Immutable instructions are shared by consecutive undo states and the compositor thread.</summary>
internal sealed record Mark(Tool Tool, SKPoint A, SKPoint B, Ink Ink, string Text = "", ImmutableArray<SKPoint> Path = default)
{
    public Box Area => Box.Between(A, B);
    public bool IsStroke => Tool is Tool.Pen or Tool.Marker;
    public bool IsLine => Tool is Tool.Line or Tool.Arrow or Tool.Ruler;
    public bool IsDrawable => Tool switch
    {
        Tool.Select or Tool.Eraser or Tool.Picker => false,
        Tool.Text or Tool.Step => !string.IsNullOrWhiteSpace(Text),
        Tool.Pen or Tool.Marker => !Path.IsDefaultOrEmpty,
        Tool.Line or Tool.Arrow or Tool.Ruler => SKPoint.Distance(A, B) >= 1,
        _ => Area.HasArea
    };

    public Box Bounds
    {
        get
        {
            if (Tool == Tool.Text) return LabelLayout.Bounds(A, Text, Ink.TextSize);
            if (Tool == Tool.Step)
            {
                var radius = Math.Max(10, (int)Math.Ceiling(Ink.TextSize * .81));
                return new((int)A.X - radius, (int)A.Y - radius, 2 * radius, 2 * radius);
            }
            if (!IsStroke || Path.IsDefaultOrEmpty) return Area;
            var min = A;
            var max = A;
            foreach (var p in Path)
            {
                min = new(Math.Min(min.X, p.X), Math.Min(min.Y, p.Y));
                max = new(Math.Max(max.X, p.X), Math.Max(max.Y, p.Y));
            }
            return Box.Between(min, max);
        }
    }

    public Mark Translate(float x, float y)
    {
        var delta = new SKPoint(x, y);
        return this with { A = A + delta, B = B + delta, Path = Path.IsDefault ? default : [.. Path.Select(p => p + delta)] };
    }

    public bool Hit(SKPoint p, float tolerance)
    {
        var radius = tolerance + Ink.Width * (Tool == Tool.Marker ? 2.5f : .5f);
        if (IsLine)
        {
            if (Distance(p, A, B) <= radius) return true;
            if (Tool != Tool.Arrow) return false;
            var length = SKPoint.Distance(A, B);
            if (length < 1) return false;
            var head = Math.Min(length * .62f, Math.Max(12, Ink.Width * 5.8f));
            var distance = ((B.X - p.X) * (B.X - A.X) + (B.Y - p.Y) * (B.Y - A.Y)) / length;
            return distance >= 0 && distance <= head && Distance(p, A, B) <= radius + distance * .41f;
        }
        if (IsStroke)
        {
            if (SKPoint.Distance(A, p) <= radius) return true;
            for (var i = 1; i < Path.Length; i++)
                if (Distance(p, Path[i - 1], Path[i]) <= radius) return true;
            return false;
        }
        var area = Bounds;
        if (Tool == Tool.Ellipse)
        {
            var dx = (p.X - area.Center.X) / Math.Max(.5, area.Width * .5);
            var dy = (p.Y - area.Center.Y) / Math.Max(.5, area.Height * .5);
            var d = Math.Sqrt(dx * dx + dy * dy);
            return (Ink.IsFilled && d <= 1) || Math.Abs(d - 1) * Math.Min(area.Width, area.Height) / 2 <= radius;
        }
        var grip = area.Hit(p, radius);
        return grip != Grip.None && (grip != Grip.Move || Tool != Tool.Rectangle || Ink.IsFilled);
    }

    private static float Distance(SKPoint p, SKPoint a, SKPoint b)
    {
        var segment = b - a;
        var length = segment.X * segment.X + segment.Y * segment.Y;
        if (length < .01f) return SKPoint.Distance(p, a);
        var t = Math.Clamp(((p.X - a.X) * segment.X + (p.Y - a.Y) * segment.Y) / length, 0, 1);
        return SKPoint.Distance(p, new(a.X + t * segment.X, a.Y + t * segment.Y));
    }
}

internal sealed record Scene(Box Crop, ImmutableArray<Mark> Marks)
{
    public int Hit(SKPoint point, float tolerance)
    {
        for (var i = Marks.Length - 1; i >= 0; i--)
            if (Marks[i].Hit(point, tolerance)) return i;
        return -1;
    }

    public int SelectAt(SKPoint point, float tolerance)
    {
        var index = Hit(point, tolerance);
        if (index >= 0) return index;
        // Prefer visible strokes over the empty interior of another annotation.
        for (var i = Marks.Length - 1; i >= 0; i--)
        {
            var mark = Marks[i];
            if (mark.Tool == Tool.Rectangle && mark.Area.Contains(point)) return i;
            if (mark.Tool != Tool.Ellipse || !mark.Area.Contains(point)) continue;
            var delta = point - mark.Area.Center;
            var x = 2 * delta.X / mark.Area.Width;
            var y = 2 * delta.Y / mark.Area.Height;
            if (x * x + y * y <= 1) return i;
        }
        return -1;
    }

    public int NextStep(int first)
    {
        for (var i = Marks.Length - 1; i >= 0; i--)
            if (Marks[i].Tool == Tool.Step && int.TryParse(Marks[i].Text, out var n)) return Math.Min(999, n + 1);
        return first;
    }
}

/// <summary>A gesture commits once on release. Preview and cancel never consume history slots.</summary>
internal sealed class Document
{
    public Box Image { get; }
    public Scene Current { get; private set; }
    public bool CanUndo => _position > 0;
    public bool CanRedo => _position + 1 < _states.Count;

    private readonly List<Scene> _states = [];
    private readonly int _limit;
    private int _position;

    public Document(int width, int height, bool hasSelection, int undoLimit)
    {
        Image = new(0, 0, width, height);
        _limit = Math.Clamp(undoLimit, 4, 250);
        Current = new(hasSelection ? Image : default, []);
        _states.Add(Current);
    }

    public void Commit(Scene next)
    {
        if (next.Crop.HasArea) next = next with { Crop = next.Crop.Intersect(Image) };
        if (Current == next) return;
        if (CanRedo) _states.RemoveRange(_position + 1, _states.Count - _position - 1);
        _states.Add(Current = next);
        if (_states.Count > _limit + 1) _states.RemoveAt(0);
        _position = _states.Count - 1;
    }

    public void Select(Box crop) => Commit(Current with { Crop = crop.Intersect(Image) });
    public void Clear() => Commit(Current with { Marks = [] });
    public void Remove(int index) => Commit(Current with { Marks = Current.Marks.RemoveAt(index) });
    public void Replace(int index, Mark mark) => Commit(Current with { Marks = Current.Marks.SetItem(index, mark) });
    public void Add(Mark mark)
    {
        if (Current.Crop.HasArea && mark.IsDrawable) Commit(Current with { Marks = Current.Marks.Add(mark) });
    }

    public void Undo()
    {
        if (CanUndo) Current = _states[--_position];
    }

    public void Redo()
    {
        if (CanRedo) Current = _states[++_position];
    }

    public static SKPoint Constrain(Tool tool, SKPoint a, SKPoint b, Box limit)
    {
        var delta = b - a;
        if (tool is Tool.Arrow or Tool.Line or Tool.Ruler)
        {
            const float angle = MathF.PI / 4;
            var theta = MathF.Round(MathF.Atan2(delta.Y, delta.X) / angle) * angle;
            var length = SKPoint.Distance(a, b);
            var cos = MathF.Cos(theta);
            var sin = MathF.Sin(theta);
            if (Math.Abs(cos) > .0001) length = Math.Min(length, ((cos > 0 ? limit.Right : limit.X) - a.X) / cos);
            if (Math.Abs(sin) > .0001) length = Math.Min(length, ((sin > 0 ? limit.Bottom : limit.Y) - a.Y) / sin);
            return limit.Clamp(new(a.X + length * cos, a.Y + length * sin));
        }
        var size = Math.Max(Math.Abs(delta.X), Math.Abs(delta.Y));
        size = Math.Min(size, delta.X < 0 ? a.X - limit.X : limit.Right - a.X);
        size = Math.Min(size, delta.Y < 0 ? a.Y - limit.Y : limit.Bottom - a.Y);
        return new(a.X + MathF.CopySign(size, delta.X), a.Y + MathF.CopySign(size, delta.Y));
    }
}
