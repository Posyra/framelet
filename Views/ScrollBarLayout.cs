using Avalonia;
using Avalonia.Controls;

namespace Posyra.Framelet.Views;

/// <summary>Lay out every presented native size, including in-flight reversals and fractional DPI rounding.</summary>
internal sealed class ScrollBarLayout : Panel
{
    private readonly Control _heading, _actions, _preview;
    private bool _review;
    public bool Review
    {
        get => _review;
        set { if (_review == value) return; _review = value; InvalidateMeasure(); }
    }

    public ScrollBarLayout(Control heading, Control actions, Control preview)
    {
        _heading = heading;
        _actions = actions;
        _preview = preview;
        Children.AddRange([_heading, _preview, _actions]);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var slot = new Size(double.IsFinite(availableSize.Width) ? availableSize.Width : 380,
            double.IsFinite(availableSize.Height) ? availableSize.Height : 230);
        _actions.Measure(new Size(double.PositiveInfinity, 30));
        Layout(slot, true);
        return slot;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Layout(finalSize, false);
        return finalSize;
    }

    private void Layout(Size size, bool measure)
    {
        var w = size.Width;
        var h = size.Height;
        var row = Review ? Math.Min(h, w < 358 ? 76 : 38) : h;
        var actionWidth = Math.Min(w, _actions.DesiredSize.Width);
        var available = Math.Max(0, w - actionWidth);
        // Keep the actions right-aligned until they clear the title. The image
        // moves down its own column before growing into the available width.
        var below = Math.Clamp((row - 64) / 16, 0, 1);
        var actionX = available * (1 - .5 * below);
        var actionY = Math.Max(0, row - 30 - 4 * Math.Clamp((76 - row) / 38, 0, 1));
        var lift = Math.Clamp((row - 76) / 45, 0, 1);
        var open = Math.Clamp((row - 118) / 75, 0, 1);
        var left = _preview.IsVisible ? 54 * (1 - Math.Clamp((row - 114) / 45, 0, 1)) : 0;
        var right = row >= 72 ? w : Math.Max(0, actionX - 8);
        Place(_heading, new(left, 0, Math.Max(0, right - left), 38 - lift));
        if (_preview.IsVisible)
        {
            var width = 46 + (w - 46) * open;
            var y = 45 * lift;
            Place(_preview, new(0, y, Math.Max(0, width), Math.Max(38, actionY - 8 - y)));
        }
        if (!measure) _actions.Arrange(new(actionX, actionY, actionWidth, 30));
        for (var i = 3; i < Children.Count; i++)
        {
            var top = Review ? row + 7 : 45;
            Place(Children[i], new(0, top, w, Math.Max(0, h - top)));
        }

        void Place(Control child, Rect rect)
        {
            if (measure) child.Measure(rect.Size);
            else child.Arrange(rect);
        }
    }
}
