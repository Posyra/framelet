using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Posyra.Framelet.Core;
using Posyra.Framelet.Services;
using Posyra.Framelet.Ui;
using SkiaSharp;
using static Posyra.Framelet.Core.Tr;
using static Posyra.Framelet.Ui.Kit;
using Glyph = Tabler.Avalonia.TablerIconKind;

namespace Posyra.Framelet.Views;

internal sealed partial class EditorWindow
{
    private readonly Dictionary<Tool, Button> _tools = [];
    private readonly StackPanel _inkOptions = Col(0);
    private readonly List<(SKColor Color, Button Button)> _swatches = [];
    private readonly TextBlock _size, _zoom;
    private readonly Button _undo, _redo, _fill, _decorate;
    private readonly TextBox _hex;
    private readonly Button _reverse, _duplicate, _delete;
    private readonly WrapPanel _toolRow = new();
    private readonly Border _bar, _palette;
    private readonly Grid _toolLayout;
    private readonly StackPanel _actions;
    private readonly StackPanel _screenTools = Row(3);
    private Button? _scrollButton;
    private readonly PageRail? _pageRail;
    private readonly Border _top;
    private readonly Border _hints;
    private bool _hasStacked;

    private static (Tool Tool, Glyph Glyph, Key Key, string Label)[] Definitions() =>
    [
        (Tool.Select, Glyph.Pointer, Key.V, Of("选择标注 · 拖动控制点缩放或改向 · Alt 拖动选区", "Select annotations · Drag handles to resize or redirect · Alt-drag crop")),
        (Tool.Rectangle, Glyph.Rectangle, Key.R, Of("矩形", "Rectangle")),
        (Tool.Ellipse, Glyph.Oval, Key.O, Of("椭圆", "Ellipse")),
        (Tool.Arrow, Glyph.ArrowUpRight, Key.A, Of("箭头", "Arrow")),
        (Tool.Line, Glyph.Line, Key.L, Of("直线", "Line")),
        (Tool.Pen, Glyph.Pencil, Key.P, Of("画笔", "Pen")),
        (Tool.Marker, Glyph.Highlight, Key.H, Of("荧光笔", "Highlighter")),
        (Tool.Text, Glyph.LetterT, Key.T, Of("文字", "Text")),
        (Tool.Step, Glyph.CircleNumber1, Key.N, Of("序号", "Numbered step")),
        (Tool.Mosaic, Glyph.GridDots, Key.M, Of("马赛克", "Mosaic")),
        (Tool.Blur, Glyph.Blur, Key.B, Of("模糊", "Blur")),
        (Tool.Cover, Glyph.Lock, Key.K, Of("实心遮盖敏感信息", "Solid cover for private content")),
        (Tool.Spotlight, Glyph.Focus2, Key.S, Of("聚光", "Spotlight")),
        (Tool.Ruler, Glyph.Ruler2, Key.U, Of("测量像素", "Pixel ruler")),
        (Tool.Eraser, Glyph.Eraser, Key.E, Of("擦除单个标注", "Erase one annotation")),
        (Tool.Picker, Glyph.ColorPicker, Key.I, Of("吸取颜色作为画笔色", "Pick an ink color"))
    ];

    private Border Tools()
    {
        var handle = new Border { Width = 18, Height = 32, Child = _k.Icon(Glyph.GripVertical, 15, _k.Faint), Background = Brushes.Transparent }.Named("ToolGrip");
        AttachGrip(handle, true);
        _toolRow.Children.Add(handle);
        foreach (var (tool, icon, key, label) in Definitions())
        {
            if (tool is Tool.Pen or Tool.Mosaic or Tool.Ruler) _toolRow.Children.Add(_k.Divider(true));
            var button = _k.Button(icon, null, $"{label}   {key}", () => Choose(tool), height: 32, iconSize: 18).Named("Tool." + tool);
            _tools.Add(tool, button);
            _toolRow.Children.Add(button);
        }
        _toolRow.Children.Add(_decorate);
        _toolRow.VerticalAlignment = VerticalAlignment.Center;
        _toolRow.HorizontalAlignment = HorizontalAlignment.Center;
        _actions.Children.AddRange([_k.Divider(true), _undo, _redo, _k.Divider(true)]);
        _actions.Children.Add(_scrollButton = _k.Button(null, null, _desktop is not null
            ? Of("滚动长截图  J", "Scrolling capture  J") : Of("逐帧接图  J", "Stitch manually  J"), StartScroll, height: 32, symbol: _k.ScrollGlyph(19)).Named("Scroll"));
        _actions.Children.AddRange([
            _k.Button(Glyph.DeviceFloppy, null, Of("快速保存  ⌘ / Ctrl + S", "Quick save  ⌘ / Ctrl + S"), () => Submit(EditorAction.Save), height: 32).Named("Save"),
            _k.Button(Glyph.Download, null, Of("另存为  ⌘ / Ctrl + Shift + S", "Save as  ⌘ / Ctrl + Shift + S"), () => Submit(EditorAction.SaveAs), height: 32).Named("SaveAs"),
            _k.Button(Glyph.Pin, null, Of("贴到桌面  F3", "Pin to desktop  F3"), () => Submit(EditorAction.Pin), height: 32).Named("Pin"),
            _k.Button(Glyph.Sparkles, Of("提问", "Ask"), Of("询问 Everywhere  F2", "Ask Everywhere  F2"), Ask, Tone.Accent, 32).Named("Ask"),
            _attach
                ? _k.Button(Glyph.Paperclip, Of("附加", "Attach"), Of("添加到原草稿，不发送  Enter", "Attach to the original draft without sending  Enter"),
                    () => Submit(EditorAction.Attach), Tone.Solid, 32).Named("Attach")
                : _k.Button(Glyph.Check, Of("复制", "Copy"), Of("复制并关闭  Enter", "Copy and close  Enter"), () => Submit(EditorAction.Copy), Tone.Solid, 32).Named("Copy")
        ]);
        _actions.HorizontalAlignment = HorizontalAlignment.Center;
        _toolLayout.Children.Add(_toolRow);
        _toolLayout.Children.Add(_actions);
        Grid.SetColumn(_actions, 1);
        return _k.Card(_toolLayout, 16, 7, _k.Glass, shadow: true).Named("Tools");
    }

    private Border Palette()
    {
        var swatches = Row(3);
        foreach (var code in new[] { "#F45441", "#FFA63D", "#FFE05B", "#34D399", "#38BDF8", "#5971F3", "#AA65E8", "#FFFFFF", "#15262D" })
        {
            var color = SKColor.Parse(code);
            var circle = new Border { Width = 17, Height = 17, CornerRadius = new CornerRadius(9), Background = Brush(color),
                BorderBrush = _k.Line, BorderThickness = new Thickness(.6) }.Center();
            var button = _k.Surface(circle, code, () => InkChange(_canvas.Ink with { Color = color })).Named("Color." + code[1..]);
            button.Width = button.Height = 25;
            button.CornerRadius = new CornerRadius(13);
            button.BorderThickness = new Thickness(1.5);
            HintTip.Set(button, code);
            _swatches.Add((color, button));
            swatches.Children.Add(button);
        }
        _hex.Width = 84;
        _hex.MinHeight = _hex.Height = 29;
        _hex.Padding = new Thickness(7, 2);
        _hex.MaxLength = 7;
        _hex.FontSize = 12;
        _hex.LostFocus += (_, _) => ApplyColor();
        var scale = Row(3, _k.Button(Glyph.Minus, null, Of("减小", "Decrease"), () => Adjust(-1), height: 26, iconSize: 14), _size,
            _k.Button(Glyph.Plus, null, Of("增大", "Increase"), () => Adjust(1), height: 26, iconSize: 14));
        _size.MinWidth = 33;
        _size.TextAlignment = TextAlignment.Center;
        _inkOptions.Children.AddRange([swatches, _hex, _k.Divider(true), scale, _fill, _reverse, _duplicate, _delete]);
        _inkOptions.Orientation = Orientation.Horizontal;
        _inkOptions.Spacing = 6;
        return _k.Card(_inkOptions, 14, 6, _k.Glass, shadow: true).Named("Ink");
    }

    private void ApplyColor()
    {
        if (Core.Clip.TryColor(_hex.Text ?? "", out var color)) InkChange(_canvas.Ink with { Color = color });
        else _hex.Text = Pixels.Hex(_canvas.Ink.Color);
    }

    private void Choose(Tool tool)
    {
        if (_isBusy || !_canvas.Scene.Crop.HasArea && tool != Tool.Picker) return;
        _canvas.SetTool(tool);
        _canvas.Focus();
    }

    private void InkChange(Ink ink)
    {
        _canvas.ChangeInk(ink);
        if (!_settings.ShouldRememberInk) return;
        _settings.PenColor = Pixels.Hex(ink.Color);
        _settings.StrokeWidth = (int)ink.Width;
        _settings.TextSize = (int)ink.TextSize;
        _settings.BlockSize = ink.BlockSize;
        _settings.HasTextOutline = ink.HasOutline;
    }

    private Tool ActiveTool => _canvas.Selected >= 0 && _canvas.Selected < _canvas.Scene.Marks.Length ? _canvas.Scene.Marks[_canvas.Selected].Tool : _canvas.Tool;

    private void Adjust(int step)
    {
        var ink = _canvas.Ink;
        InkChange(ActiveTool switch
        {
            Tool.Text or Tool.Step => ink with { TextSize = Math.Clamp(ink.TextSize + step * 2, 10, 120) },
            Tool.Mosaic or Tool.Blur => ink with { BlockSize = Math.Clamp(ink.BlockSize + step * 2, 4, 80) },
            _ => ink with { Width = Math.Clamp(ink.Width + step, 1, 30) }
        });
    }

    private void FillOrOutline()
    {
        var ink = _canvas.Ink;
        InkChange(ActiveTool == Tool.Text ? ink with { HasOutline = !ink.HasOutline } : ink with { IsFilled = !ink.IsFilled });
    }

    private void RefreshZoom()
    {
        _smaller.IsEnabled = _canvas.CanZoomOut;
        if (_fitWidth is not null) _k.SetTone(_fitWidth, _canvas.FitWidth ? Tone.Accent : Tone.Soft);
        _pageRail?.Sync(!_isChromeHidden && !_canvas.IsBlocked && _canvas.FitWidth);
        var percent = _canvas.DisplayZoom * 100;
        _zoom.Text = percent switch { < .1f => "<0.1%", < 1 => $"{percent:0.0}%", _ => $"{Math.Round(percent)}%" };
    }

    private void RefreshTools()
    {
        if (_isClosed || _dismissing) return;
        var crop = _canvas.Scene.Crop;
        var isEditing = _ask is null && _textEntry is null && _framePanel is null;
        var idle = !_canvas.IsDragging && isEditing && !_isChromeHidden;
        var tool = ActiveTool;
        var selected = _canvas.Selected >= 0;
        var bar = crop.HasArea && idle;
        var palette = bar && (selected || tool is not (Tool.Select or Tool.Cover or Tool.Eraser or Tool.Picker));
        _k.Motion.Present(_bar, bar, y: 5, scale: .993, duration: 180);
        _k.Motion.Present(_palette, palette, y: 3, scale: .99, duration: 150);
        _reverse.IsVisible = selected && tool == Tool.Arrow;
        _duplicate.IsVisible = _delete.IsVisible = selected;
        _inkOptions.Children[3].IsVisible = tool != Tool.Cover;
        _k.Motion.Present(_top, idle, y: -5);
        _k.Motion.Present(_hints, idle && !crop.HasArea && _settings.HasHints, y: 5);
        RefreshZoom();
        _k.SetTone(_guide, _canvas.HasGrid ? Tone.Accent : Tone.Plain);
        if (!crop.HasArea) _manualBar = null;
        _undo.IsEnabled = _canvas.Document.CanUndo;
        _redo.IsEnabled = _canvas.Document.CanRedo;
        _k.SetTone(_decorate, _style.Enabled ? Tone.Accent : Tone.Plain);
        foreach (var (kind, button) in _tools) _k.SetTone(button, _canvas.Tool == kind ? Tone.Accent : Tone.Plain);
        var ink = _canvas.Ink;
        _size.Text = (tool switch { Tool.Text or Tool.Step => ink.TextSize, Tool.Mosaic or Tool.Blur => ink.BlockSize, _ => ink.Width }) + " px";
        foreach (var (color, button) in _swatches) button.BorderBrush = ink.Color == color ? _k.Ink : Brushes.Transparent;
        if (!_hex.IsFocused) _hex.Text = Pixels.Hex(ink.Color);
        _fill.IsVisible = tool is Tool.Rectangle or Tool.Ellipse or Tool.Text;
        _k.SetTone(_fill, (tool == Tool.Text ? ink.HasOutline : ink.IsFilled) ? Tone.Accent : Tone.Plain);
        _inkOptions.Children[0].IsVisible = tool is not (Tool.Mosaic or Tool.Blur or Tool.Cover);
        _hex.IsVisible = _inkOptions.Children[0].IsVisible && ClientSize.Width >= (selected ? 650 : 575);
        _inkOptions.Children[2].IsVisible = _inkOptions.Children[0].IsVisible;
        Reposition();
    }

    private void Reposition()
    {
        var w = ClientSize.Width;
        var h = ClientSize.Height;
        if (w <= 0 || h <= 0 || _isClosed) return;
        var stacked = w < 1040;
        if (_hasStacked != stacked)
        {
            _hasStacked = stacked;
            _toolLayout.ColumnDefinitions = new ColumnDefinitions(stacked ? "*" : "Auto,Auto");
            _toolLayout.RowDefinitions = new RowDefinitions(stacked ? "Auto,Auto" : "Auto");
            Grid.SetColumn(_actions, stacked ? 0 : 1);
            Grid.SetRow(_actions, stacked ? 1 : 0);
            _actions.Children[0].IsVisible = !stacked;
        }
        _toolRow.MaxWidth = Math.Max(290, w - 52);
        _bar.MaxWidth = Math.Max(316, w - 20);
        _bar.Measure(new Size(_bar.MaxWidth, h));
        var swatches = (StackPanel)_inkOptions.Children[0];
        var visible = w < 440 ? 4 : w < 540 && _canvas.Selected >= 0 ? 6 : 9;
        for (var i = 0; i < swatches.Children.Count; i++) swatches.Children[i].IsVisible = i < visible;
        _palette.Measure(new Size(w, h));
        DockControls(w, h);
    }

    private static void Place(Control panel, double x, double y)
    {
        panel.HorizontalAlignment = HorizontalAlignment.Left;
        panel.VerticalAlignment = VerticalAlignment.Top;
        Canvas.SetLeft(panel, x);
        Canvas.SetTop(panel, y);
    }
}
