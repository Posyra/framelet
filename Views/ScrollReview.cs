using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Posyra.Framelet.Core;
using Posyra.Framelet.Ui;
using SkiaSharp;
using static Posyra.Framelet.Core.Tr;
using static Posyra.Framelet.Ui.Kit;
using Glyph = Tabler.Avalonia.TablerIconKind;

namespace Posyra.Framelet.Views;

/// <summary>Local proof of a user-specified seam, rendered from the two unscaled captures.</summary>
internal sealed class ScrollReview : Border, IDisposable
{
    private readonly SKImage _previous, _next;
    private readonly Sample _sample;
    private readonly TextBlock _label;
    private readonly Slider _slider;
    private int _direction;

    public ScrollReview(Kit kit, ScrollJoiner join, SKBitmap? frame, Action<int> apply, Action cancel)
    {
        var correcting = frame is null;
        _previous = correcting ? join.BeforeLast() : join.Reference();
        _next = frame is null ? join.Reference() : SKImage.FromBitmap(frame);
        _direction = join.Direction == 0 ? 1 : join.Direction;
        _sample = new Sample(_previous, _next) { ClipToBounds = true };
        var preview = new Border { Child = _sample, Background = kit.Ground, CornerRadius = new CornerRadius(10), ClipToBounds = true };
        _slider = new Slider { Minimum = 1, Maximum = _next.Height, Value = Math.Max(1, Math.Abs(join.LastShift) > 0 ?
            Math.Abs(join.LastShift) : _next.Height / 2), TickFrequency = 1, IsSnapToTickEnabled = true, Height = 24 }.Named("ScrollDistance");
        kit.StyleSlider(_slider);
        Avalonia.Automation.AutomationProperties.SetName(_slider, Of("滚动距离", "Scroll distance"));
        _label = kit.Text("", 12, kit.Ink, FontWeight.SemiBold);
        var flip = kit.Button(Glyph.ArrowsUpDown, null, Of("切换上下方向", "Change direction"),
            () => { _direction *= -1; Refresh(); }, Tone.Soft, 26).Named("ScrollDirection");
        flip.IsVisible = (correcting ? join.EarlierDirection : join.Direction) == 0;
        _slider.PropertyChanged += (_, e) => { if (e.Property == Slider.ValueProperty) Refresh(); };
        var steps = Columns("Auto,Auto,*,Auto,Auto", 6, flip,
            kit.Button(Glyph.Minus, null, Of("减少一像素", "One pixel less"), () => _slider.Value--, height: 26), _slider,
            kit.Button(Glyph.Plus, null, Of("增加一像素", "One pixel more"), () => _slider.Value++, height: 26), _label);
        var actions = Columns("*,Auto,Auto", 6, kit.Text(Of("调整接缝，确认画面连续", "Align the two sides of the seam"), 12, kit.Muted),
            kit.Button(null, correcting ? Of("保持原样", "Keep original") : Of("放弃本帧", "Skip frame"), "Esc", cancel, Tone.Soft, 31).Named("SkipSeam"),
            kit.Button(Glyph.Check, correcting ? Of("更新接缝", "Update seam") : Of("接上", "Join"), Of("按此位移拼接", "Join at this offset"), () => apply(Shift), Tone.Solid, 31).Named("AcceptSeam"));
        ClipToBounds = true;
        Child = Rows("*,Auto,Auto", 7, preview, steps, actions);
        kit.Motion.Enter(preview, y: 4, scale: .982, duration: 192);
        kit.Motion.Enter(steps, y: 4, delay: 34, duration: 168);
        kit.Motion.Enter(actions, y: 3, delay: 48, duration: 153);
        Refresh();
    }

    private int Shift => _direction * (int)Math.Round(_slider.Value);
    private void Refresh()
    {
        _label.Text = $"{(Shift > 0 ? "↓" : "↑")} {Math.Abs(Shift)} px";
        _sample.Distance = Shift;
        _sample.InvalidateVisual();
    }

    public void Dispose()
    {
        _sample.Retire();
        _previous.Dispose();
        _next.Dispose();
    }

    private sealed class Sample(SKImage first, SKImage second) : Control
    {
        public int Distance { get; set; }
        private bool _closed;
        public void Retire() => _closed = true;
        public override void Render(DrawingContext context)
        {
            if (_closed || Bounds.Width < 1 || Bounds.Height < 1) return;
            var source = new SKRectI(0, 0, first.Width, first.Height);
            // The operation owns its references across compositor frames.
            context.Custom(new Drawing(new Rect(Bounds.Size), first.Subset(source)!, second.Subset(source)!, Distance));
        }
    }

    private sealed class Drawing(Rect bounds, SKImage first, SKImage second, int distance) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public bool Equals(ICustomDrawOperation? other) => ReferenceEquals(this, other);
        public bool HitTest(Point point) => false;
        public void Dispose() { first.Dispose(); second.Dispose(); }
        public void Render(ImmediateDrawingContext context)
        {
            if (context.TryGetFeature<ISkiaSharpApiLeaseFeature>() is not { } feature) return;
            using var lease = feature.Lease();
            var canvas = lease.SkCanvas;
            using var state = new SKAutoCanvasRestore(canvas);
            var width = (float)bounds.Width;
            var middle = (float)bounds.Height / 2;
            var factor = width / first.Width;
            var seam = (first.Height - distance) / 2;
            var upper = distance > 0 ? first : second;
            var lower = distance > 0 ? second : first;
            var top = distance > 0 ? seam + distance : seam;
            var bottom = distance > 0 ? seam : seam + distance;
            Paint(upper, top, 0);
            Paint(lower, bottom, middle);
            using var p = new SKPaint { Color = new SKColor(18, 198, 166), StrokeWidth = 2 };
            canvas.DrawLine(0, middle, 21, middle, p);
            canvas.DrawLine(width - 21, middle, width, middle, p);
            void Paint(SKImage image, int y, float at)
            {
                using var save = new SKAutoCanvasRestore(canvas);
                canvas.ClipRect(SKRect.Create(0, at, width, middle));
                canvas.DrawImage(image, SKRect.Create(0, middle - y * factor, width, image.Height * factor), Pixels.Smooth);
            }
        }
    }
}
