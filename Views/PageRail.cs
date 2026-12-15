using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Posyra.Framelet.Ui;
using static Posyra.Framelet.Core.Tr;

namespace Posyra.Framelet.Views;

/// <summary>Scrub from the top to the last row without disturbing the document selection.</summary>
internal sealed class PageRail : Slider
{
    private readonly PixelCanvas _page;
    private readonly Kit _kit;
    private readonly Thumb _handle;
    private bool _syncing;

    public PageRail(PixelCanvas page, Kit kit)
    {
        _page = page;
        _kit = kit;
        this.Named("PageRail");
        AutomationProperties.SetName(this, Of("长图浏览位置", "Reading position"));
        IsVisible = false;
        Minimum = 0;
        Maximum = 1;
        SmallChange = .01;
        LargeChange = .1;
        MinHeight = MinWidth = 0;
        Width = 18;
        HorizontalAlignment = HorizontalAlignment.Right;
        Orientation = Orientation.Vertical;
        IsDirectionReversed = true;
        _handle = new Thumb
        {
            Width = 18, Height = 32, Focusable = false,
            Template = new FuncControlTemplate<Thumb>((_, _) => new Border
            {
                Background = Brushes.Transparent, Child = new Border
                {
                    Width = 5, Background = kit.Solid, CornerRadius = new CornerRadius(3)
                }
            })
        };
        Template = new FuncControlTemplate<Slider>((owner, scope) =>
        {
            var track = new Track
            {
                Name = "PART_Track", Orientation = Orientation.Vertical, IsDirectionReversed = true, Thumb = _handle,
                [!Track.MinimumProperty] = owner[!RangeBase.MinimumProperty],
                [!Track.MaximumProperty] = owner[!RangeBase.MaximumProperty],
                [!Track.ValueProperty] = owner[!!RangeBase.ValueProperty]
            };
            scope.Register("PART_Track", track);
            return new Panel
            {
                Background = Brushes.Transparent,
                Children = { new Border { Width = 3, Background = kit.Line, CornerRadius = new CornerRadius(2) }, track }
            };
        });
        ValueChanged += (_, _) => { if (!_syncing) _page.Seek(Value); };
        PointerPressed += (_, e) =>
        {
            if (_handle.IsPointerOver || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            _page.Seek((e.GetPosition(this).Y - _handle.Height / 2) / Math.Max(1, Bounds.Height - _handle.Height));
            e.Handled = true;
        };
    }

    public void Sync(bool show)
    {
        _kit.Motion.Present(this, show, y: 0, scale: 1, duration: 125);
        if (!show) return;
        _syncing = true;
        try
        {
            Margin = _page.ReadingMargin;
            var height = Math.Max(1, _page.Bounds.Height - Margin.Top - Margin.Bottom);
            _handle.Height = Math.Min(height, Math.Max(30, Math.Round(height * _page.VisibleFraction)));
            Value = _page.ReadingFraction;
        }
        finally { _syncing = false; }
    }
}
