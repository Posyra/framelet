using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Posyra.Framelet.Core;
using Posyra.Framelet.Services;
using Posyra.Framelet.Ui;
using SkiaSharp;
using static Posyra.Framelet.Core.Tr;
using static Posyra.Framelet.Ui.Kit;
using Glyph = Tabler.Avalonia.TablerIconKind;

namespace Posyra.Framelet.Views;

/// <summary>A live proof at document scale. The style does not replace the editable crop.</summary>
internal sealed class FramePanel : Border, IDisposable
{
    private readonly Kit _k;
    private readonly Action<FrameStyle, bool> _apply;
    private readonly FrameSample _sample;
    private readonly TextBlock _size;
    private readonly CheckBox _remember;
    private readonly TextBox _hex;
    private readonly Button _plain, _accept, _auto;
    private readonly StackPanel _adjustments;
    private readonly Dictionary<Backdrop, Button> _presets = [];
    private readonly Dictionary<string, Slider> _sliders = [];
    private readonly Grid _layout;
    private readonly Border _preview;
    private readonly ScrollViewer _options;
    private readonly Box _crop;
    private FrameStyle _style;
    private bool _stacked, _disposed, _syncing;

    public FramePanel(Kit kit, SKBitmap thumb, Box crop, FrameStyle style, Action<FrameStyle, bool> apply, Action cancel)
    {
        _k = kit;
        _apply = apply;
        _crop = crop;
        _style = style with { Enabled = true };
        Background = kit.Scrim;
        this.Named("FramePanel");
        _size = kit.Text("", 12, kit.Muted, FontWeight.Medium).Named("FrameDimensions");
        var header = Columns("Auto,*,Auto,Auto", 10, Brand.Mark(26), kit.Text(Of("美化截图", "Frame your capture"), 17, kit.Ink, FontWeight.SemiBold),
            _size, kit.Button(Glyph.X, null, Of("取消  Esc", "Cancel  Esc"), cancel, height: 28).Named("FrameCancel"));
        _sample = new FrameSample(thumb, crop).Named("FrameSample");
        _preview = new Border { Background = kit.Ground, CornerRadius = new CornerRadius(15), ClipToBounds = true, Padding = new Thickness(15), Child = _sample };
        var swatches = new WrapPanel();
        Backdrop[] order = [Backdrop.Lagoon, Backdrop.Iris, Backdrop.Sunset, Backdrop.Mist, Backdrop.Blossom, Backdrop.Midnight,
            Backdrop.Paper, Backdrop.Transparent, Backdrop.Solid];
        foreach (var value in order)
        {
            var (start, end) = (style with { Backdrop = value }).Colors;
            var name = NameOf(value);
            var gradient = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops = [new GradientStop(Color.Parse(Pixels.Hex(start)), 0), new GradientStop(Color.Parse(Pixels.Hex(end)), 1)]
            };
            var fill = new Border { CornerRadius = new CornerRadius(7), Background = gradient, Width = 67, Height = 34 };
            if (value is Backdrop.Transparent or Backdrop.Solid)
            {
                fill.Child = kit.Icon(value == Backdrop.Solid ? Glyph.ColorSwatch : Glyph.FrameOff, 18, kit.Ink);
                fill.Background = kit.Raised;
            }
            var caption = kit.Text(name, 11.5, kit.Muted, FontWeight.Medium);
            caption.HorizontalAlignment = HorizontalAlignment.Center;
            var tile = kit.Surface(Col(4, fill, caption), name, () =>
            {
                var expose = !_style.AutoPadding && _style.Padding == 0 && value != Backdrop.Transparent;
                _style = _style with { Backdrop = value, Enabled = true, AutoPadding = _style.AutoPadding || expose };
                Update();
                _k.Motion.Enter(_sample, y: 0, scale: .99, duration: 160);
            })
                .Named("Preset." + value);
            tile.Width = 91;
            tile.Padding = new Thickness(2, 6);
            tile.BorderThickness = new Thickness(1.5);
            tile.Margin = new Thickness(0, 0, 4, 4);
            tile.CornerRadius = new CornerRadius(10);
            HintTip.Set(tile, name);
            _presets.Add(value, tile);
            swatches.Children.Add(tile);
        }
        _hex = kit.Input("#RRGGBB").Named("FrameColor");
        _hex.MaxLength = 7;
        _hex.Text = Pixels.Hex(style.Color);
        _hex.TextChanged += (_, _) => Update();
        _plain = kit.Button(Glyph.FrameOff, Of("原图", "Original"), Of("去掉外边距、阴影、圆角和背景", "Use the marked crop without effects"), () =>
        {
            _style = _style with { Enabled = !_style.Enabled };
            Update();
        }, height: 30, iconSize: 15).Named("Original");
        _remember = new CheckBox { Content = kit.Text(Of("保存为默认样式", "Use as default"), 12.5), MinHeight = 28, IsChecked = false }.Named("RememberFrame");
        _accept = kit.Button(Glyph.Check, Of("应用", "Apply"), Of("应用并返回编辑  Enter", "Apply and return  Enter"), Apply, Tone.Solid, 36).Named("ApplyFrame");
        _auto = kit.Button(Glyph.Sparkles, Of("自动", "Auto"),
            Of("自动匹配外边距，拖动滑块可改为固定值", "Fit margins to the image. Drag the slider to use a fixed width."),
            ToggleAutomatic, Tone.Accent, 22, 13).Named("AutoPadding");
        _auto.Padding = new Thickness(7, 0);
        _adjustments = Col(8, _hex,
            Adjust(Of("外边距", "Margin"), "Padding", style.EffectivePadding(crop.Width, crop.Height), 240, v =>
                _style = _style with { AutoPadding = false, Padding = v, Shadow = v == 0 ? 0 : _style.Shadow }),
            Adjust(Of("圆角", "Radius"), "Radius", style.Radius, 160, v => _style = _style with { Radius = v }),
            Adjust(Of("阴影", "Shadow"), "Shadow", style.Shadow, 100, v => _style = _style with
                { Shadow = v, AutoPadding = _style.AutoPadding || v > 0 && _style.Padding == 0 }, "%"));
        _options = Scroll(Col(9, Columns("*,Auto", 6, kit.Text(Of("背景", "Background"), 14, kit.Ink, FontWeight.SemiBold), _plain), swatches, _adjustments));
        _options.MinHeight = 0;
        _layout = Columns("*,304", 16, _preview, _options);
        _layout.RowDefinitions = new RowDefinitions("*");
        var bottom = Columns("*,Auto,Auto", 8, _remember, kit.Button(null, Of("取消", "Cancel"), Of("取消", "Cancel"), cancel, Tone.Soft, 36), _accept);
        var panel = Rows("Auto,*,Auto", 13, header, _layout, bottom);
        var card = kit.Card(panel, 22, 17, shadow: true).Named("FrameSurface");
        card.Margin = new Thickness(14);
        card.MaxWidth = 960;
        card.MaxHeight = 570;
        card.SizeChanged += (_, e) => Reflow(e.NewSize.Width, e.NewSize.Height);
        Child = card;
        kit.Motion.Fade(_adjustments);
        kit.Motion.Enter(this, y: 0, duration: 134);
        kit.Motion.Enter(card, y: 8, scale: .98, duration: 225);
        kit.Motion.Enter(_options, y: 4, delay: 28, duration: 185);
        Update();
    }

    private static string NameOf(Backdrop value) => value switch
    {
        Backdrop.Lagoon => Of("海湾", "Lagoon"), Backdrop.Iris => Of("鸢尾", "Iris"), Backdrop.Sunset => Of("日落", "Sunset"),
        Backdrop.Midnight => Of("夜色", "Midnight"), Backdrop.Paper => Of("暖纸", "Paper"),
        Backdrop.Mist => Of("晨雾", "Mist"), Backdrop.Blossom => Of("春樱", "Blossom"),
        Backdrop.Solid => Of("纯色", "Solid"), _ => Of("透明", "Transparent")
    };

    private void Reflow(double width, double height)
    {
        var stack = width < 670;
        if (_stacked != stack)
        {
            _stacked = stack;
            _layout.ColumnDefinitions = new ColumnDefinitions(stack ? "*" : "*,304");
            _layout.RowDefinitions = new RowDefinitions(stack ? "2*,3*" : "*");
            _layout.RowSpacing = stack ? 8 : 0;
            Grid.SetColumn(_options, stack ? 0 : 1);
            Grid.SetRow(_options, stack ? 1 : 0);
        }
        _size.IsVisible = width >= 438;
        _preview.Padding = new Thickness(height < 400 ? 5 : 15);
    }

    private Control Adjust(string title, string id, int initial, int maximum, Action<int> update, string unit = " px")
    {
        var value = _k.Text(initial + unit, 12, _k.Muted, FontWeight.SemiBold);
        var slider = new Slider { Minimum = 0, Maximum = maximum, TickFrequency = 1, IsSnapToTickEnabled = true,
            SmallChange = 1, LargeChange = 10, Value = initial, Height = 24, Foreground = _k.Accent }.Named("Frame" + id);
        _sliders[id] = slider;
        _k.StyleSlider(slider);
        AutomationProperties.SetName(slider, title);
        slider.PropertyChanged += (_, e) =>
        {
            if (e.Property != Slider.ValueProperty) return;
            var current = (int)Math.Round(slider.Value);
            value.Text = current + unit;
            if (_syncing) return;
            update(current);
            Update();
        };
        var label = _k.Text(title, 12.5, _k.Ink, FontWeight.Medium);
        return Col(1, Columns("*,Auto", 6, id == "Padding" ? Row(7, label, _auto) : label, value), slider);
    }

    private void ToggleAutomatic()
    {
        _style = _style with { AutoPadding = !_style.AutoPadding, Padding = _style.EffectivePadding(_crop.Width, _crop.Height) };
        Update();
        _k.Motion.Enter(_sample, y: 0, scale: .99, duration: 170);
    }

    private void Update()
    {
        if (_disposed) return;
        // Keeping the controls in sync must never turn an automatic margin into a
        // fixed one, or reset the saved shadow when Original is only being previewed.
        var live = _style with { Enabled = true };
        _syncing = true;
        try
        {
            _sliders["Padding"].Value = live.EffectivePadding(_crop.Width, _crop.Height);
            _sliders["Shadow"].Value = live.Shadow;
        }
        finally { _syncing = false; }
        _k.SetTone(_auto, _style.AutoPadding ? Tone.Accent : Tone.Soft);
        AutomationProperties.SetName(_auto, _style.AutoPadding ? Of("使用固定外边距", "Switch to fixed margins") : Of("自动匹配外边距", "Fit margins automatically"));
        var custom = _style.Backdrop == Backdrop.Solid && _style.Enabled;
        _hex.IsVisible = custom;
        var parsed = Core.Clip.TryColor(_hex.Text ?? "", out var color);
        if (parsed && custom) _style = _style with { Color = color };
        _hex.BorderBrush = parsed ? _k.Line : _k.Danger;
        _adjustments.IsEnabled = _style.Enabled;
        _adjustments.Opacity = _style.Enabled ? 1 : .46;
        _k.SetTone(_plain, !_style.Enabled ? Tone.Accent : Tone.Soft);
        foreach (var (value, tile) in _presets) tile.BorderBrush = _style.Enabled && value == _style.Backdrop ? _k.Accent : Brushes.Transparent;
        var size = _style.Size(_crop.Width, _crop.Height);
        var fits = size.Width <= Pixels.MaxEdge && size.Height <= Pixels.MaxEdge && (long)size.Width * size.Height <= Pixels.MaxPixels;
        _accept.IsEnabled = fits && (!custom || parsed);
        _size.Text = fits ? $"{size.Width} × {size.Height} px" : Of("请减小选区", "Reduce the selection");
        _size.Foreground = fits ? _k.Muted : _k.Danger;
        _sample.Show(_style);
    }

    public void Apply() { if (!_disposed && _accept.IsEnabled) _apply(_style, _remember.IsChecked == true); }
    public void Dispose() { _disposed = true; _sample.Dispose(); }

    private sealed class FrameSample(SKBitmap thumb, Box crop) : Control, IDisposable
    {
        private FrameStyle _style;
        private bool _disposed;
        public void Show(FrameStyle style) { _style = style; InvalidateVisual(); }
        public override void Render(DrawingContext context)
        {
            if (!_disposed && Bounds.Width > 1 && Bounds.Height > 1)
                context.Custom(new Drawing(new Rect(Bounds.Size), SKImage.FromBitmap(thumb), crop, _style));
        }
        public void Dispose() { _disposed = true; thumb.Dispose(); }
    }

    private sealed class Drawing(Rect bounds, SKImage source, Box crop, FrameStyle style) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public bool HitTest(Point point) => false;
        public bool Equals(ICustomDrawOperation? other) => ReferenceEquals(this, other);
        public void Dispose() => source.Dispose();
        public void Render(ImmediateDrawingContext context)
        {
            if (context.TryGetFeature<ISkiaSharpApiLeaseFeature>() is not { } feature) return;
            using var lease = feature.Lease();
            var canvas = lease.SkCanvas;
            using var state = new SKAutoCanvasRestore(canvas);
            var size = style.Size(crop.Width, crop.Height);
            var zoom = (float)Math.Min(bounds.Width / size.Width, bounds.Height / size.Height);
            canvas.Translate(((float)bounds.Width - size.Width * zoom) / 2, ((float)bounds.Height - size.Height * zoom) / 2);
            canvas.Scale(zoom);
            canvas.ClipRect(SKRect.Create(size.Width, size.Height));
            if (style.Backdrop == Backdrop.Transparent && style.Enabled)
            {
                using var paint = new SKPaint();
                var cell = 10 / zoom;
                for (var y = 0; y * cell < size.Height; y++)
                    for (var x = 0; x * cell < size.Width; x++)
                    {
                        paint.Color = (x + y) % 2 == 0 ? new SKColor(237, 240, 244) : new SKColor(218, 226, 232);
                        canvas.DrawRect(SKRect.Create(x * cell, y * cell, cell, cell), paint);
                    }
            }
            style.Draw(canvas, source, crop.Width, crop.Height, true);
        }
    }
}
