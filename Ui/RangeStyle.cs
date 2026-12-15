using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Posyra.Framelet.Ui;

internal sealed partial class Kit
{
    /// <summary>Use Avalonia's real Track and Thumb so keyboard, accessibility and pointer input share one range.</summary>
    public void StyleSlider(Slider slider)
    {
        slider.Cursor = new Cursor(StandardCursorType.Hand);
        slider.MinWidth = 35;
        slider.Template = new FuncControlTemplate<Slider>((owner, scope) =>
        {
            var knob = new Thumb
            {
                Width = 16, Height = 16, Focusable = false,
                Template = new FuncControlTemplate<Thumb>((_, _) => new Border
                {
                    CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(2.5),
                    BorderBrush = Solid, Background = Paper,
                    Child = new SurfaceShadow(8, .25) { Margin = new Thickness(-2.5), IsHitTestVisible = false }
                })
            };
            var line = new Border
            {
                Height = 5, VerticalAlignment = VerticalAlignment.Center, Background = Line,
                CornerRadius = new CornerRadius(3), Margin = new Thickness(6, 0), IsHitTestVisible = false
            };
            var filled = new Border
            {
                Height = 5, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left,
                Background = Solid, CornerRadius = new CornerRadius(3), Margin = new Thickness(6, 0), IsHitTestVisible = false
            };
            var track = new Track
            {
                Name = "PART_Track", Orientation = Orientation.Horizontal, Thumb = knob,
                [!Track.MinimumProperty] = owner[!RangeBase.MinimumProperty],
                [!Track.MaximumProperty] = owner[!RangeBase.MaximumProperty],
                [!Track.ValueProperty] = owner[!!RangeBase.ValueProperty]
            };
            scope.Register("PART_Track", track);
            var panel = new Panel { Background = Brushes.Transparent, Children = { line, filled, track } };
            void Refresh() => filled.Width = Math.Max(0, panel.Bounds.Width - 12) *
                Math.Clamp((owner.Value - owner.Minimum) / Math.Max(1, owner.Maximum - owner.Minimum), 0, 1);
            panel.SizeChanged += (_, _) => Refresh();
            track.PropertyChanged += (_, args) =>
            {
                if (args.Property == Track.ValueProperty) Refresh();
            };
            // A click on either side of the thumb jumps to that position.
            panel.PointerPressed += (_, e) =>
            {
                if (knob.IsPointerOver || !e.GetCurrentPoint(panel).Properties.IsLeftButtonPressed) return;
                var x = e.GetPosition(panel).X;
                var progress = Math.Clamp((x - 8) / Math.Max(1, panel.Bounds.Width - 16), 0, 1);
                owner.SetCurrentValue(RangeBase.ValueProperty, Math.Round(owner.Minimum + progress * (owner.Maximum - owner.Minimum)));
                owner.Focus();
                e.Handled = true;
            };
            return panel;
        });
    }
}
