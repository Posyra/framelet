// Adapted for Framelet from Posyra/context-insight under Apache-2.0.
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Posyra.Framelet.Ui;
using Posyra.Framelet.Services;
using Microsoft.Extensions.Logging;
using Tabler.Avalonia;
using static Posyra.Framelet.Core.Tr;
using static Posyra.Framelet.Ui.Kit;

namespace Posyra.Framelet.Views;

/// <summary>Theme-aware illustrations and synthetic examples stored in the installed mod, never fetched from a URL.</summary>
internal sealed class ShowcaseView
{
    private static class K
    {
        internal const string Ink = "ForegroundColor", Muted = "MutedColor", Line = "BorderColor", Line60 = "BorderColor60",
            Inset = "SecondaryCardBackgroundColor", Popup = "PopupBackgroundColor";
    }

    private static TextBlock Text(string? value, double size, string brush, FontWeight weight = FontWeight.Normal, bool wrap = false) =>
        new TextBlock
        {
            Text = value, FontSize = size, FontWeight = weight, VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis
        }.Bind(TextBlock.ForegroundProperty, brush);

    private static TablerIcon Icon(TablerIconKind glyph, double size, string color = K.Ink) =>
        new TablerIcon { Kind = glyph, Size = size, Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center }
            .Bind(TablerIcon.ForegroundProperty, color);

    private static Button IconButton(TablerIconKind kind, string label)
    {
        var button = new Button { Content = Icon(kind, 16), Width = 32, Height = 32, MinWidth = 32, MinHeight = 32,
            Padding = default, CornerRadius = new CornerRadius(8) };
        button.Classes.Add("Ghost");
        AutomationProperties.SetName(button, label);
        // Unlike our floating tools, this native host button survives in the focus manager.
        // It must not carry any mod callbacks after the gallery detaches.
        ToolTip.SetTip(button, label);
        return button;
    }

    private sealed record Example(string File, string Title, string Description);
    private readonly Example[] _examples =
    [
        new("home", Of("帧贴工作台", "Workspace"), Of("从侧栏打开帧贴。选择多张最近截图，按选择顺序横拼或竖拼。",
            "Launch Framelet from the sidebar. Select recent captures in order and join them across or down.")),
        new("select", Of("框选与取色", "Capture & sample"), Of("按 F1 冻结完整屏幕，框选前点副屏可切换。按 C 取色，F5 切换构图线。",
            "Freeze the full display with F1. Click another screen before drawing to switch. C copies a color, F5 toggles guides.")),
        new("editor", Of("标注与遮盖", "Annotate & redact"), Of("添加矩形、编号、箭头和文字。分享前用实色遮盖敏感信息。",
            "Add a rectangle, a numbered step, an arrow or a label. Cover sensitive details with an opaque block before sharing.")),
        new("ask", Of("带图提问", "Ask Everywhere"), Of("按 F2 框选，点预览放大检查。选词后按 Enter 发送，Shift+Enter 换行，也可只放入草稿。",
            "Select with F2, click the image for a closer look and edit the question. Press Enter to send, Shift+Enter for a new line, or create a draft.")),
        new("pin", Of("置顶贴图", "Floating pins"), Of("按 F3 贴出当前剪贴板内容。拖动贴图、滚轮缩放，右键打开更多操作。",
            "Press F3 to pin the current clipboard. Drag to move, scroll to zoom or right-click for more actions.")),
        new("clipboard", Of("剪贴板历史", "Clipboard history"), Of("Shift+F3 选择历史贴图，Ctrl+Shift+V（Mac 用 ⌘⇧V）选择粘贴。悬停图片看大图，F4 预览选中项。",
            "Shift+F3 pins from history. Ctrl+Shift+V (⌘⇧V on Mac) opens the paste picker. Hover over a picture to enlarge it or press F4 for the selection."))
    ];
    private readonly string _suffix = IsChinese ? ".zh-Hans.png" : ".png";
    private readonly string _directory;
    private readonly ILogger _logger;
    private readonly Panel _pane;
    private readonly Control _readme;
    private readonly Grid _body;
    private readonly TabControl _tabs;
    private readonly Thickness _original;
    private readonly StackPanel _gallery;
    private readonly Image _hero = new Image { Width = 900, Height = 300 }.Named("Showcase.Hero");
    private readonly Image _preview = new Image { Stretch = Stretch.Uniform }.Named("Showcase.Image");
    private readonly FlowGrid _tiles = new() { MinColumnWidth = 134, Gap = 10, MaxColumns = 3, BalanceRows = true };
    private readonly Button _previous = IconButton(TablerIconKind.ChevronLeft, Of("上一张", "Previous")).Named("Showcase.Previous");
    private readonly Button _next = IconButton(TablerIconKind.ChevronRight, Of("下一张", "Next")).Named("Showcase.Next");
    private readonly Dictionary<Image, string> _wanted = [];
    private readonly TextBlock _heading = Text(null, 16, K.Ink, FontWeight.SemiBold, true);
    private readonly TextBlock _description = Text(null, 12, K.Muted, wrap: true);
    private readonly TextBlock _position = Text(null, 12, K.Muted);
    private readonly ScrollViewer _scroll = new();
    private readonly Button _zoom = IconButton(TablerIconKind.ZoomIn, Of("实际大小", "Actual size")).Named("Showcase.Zoom");
    private readonly Button _close = IconButton(TablerIconKind.X, Of("关闭预览", "Close preview")).Named("Showcase.Close");
    private readonly Border _viewer;
    private readonly Ui.Motion _motion;
    private IDisposable? _margin;
    private Task _decoding = Task.CompletedTask;
    private int _selected;
    private bool _actualSize;
    private bool _detached;

    public ShowcaseView(Panel pane, Control readme, Grid body, TabControl tabs, string directory, ILogger logger, MotionChoice motion)
    {
        _directory = directory;
        _motion = new(motion);
        _logger = logger;
        _pane = pane;
        _readme = readme;
        _original = readme.Margin;
        _body = body;
        _tabs = tabs;
        var banner = new Border { CornerRadius = new CornerRadius(14), ClipToBounds = true, Child = new Viewbox { Child = _hero } };
        AutomationProperties.SetAccessibilityView(_hero, AccessibilityView.Raw);
        for (var i = 0; i < _examples.Length; i++)
        {
            var example = _examples[i];
            var image = new Image { Width = 400, Height = 242, Stretch = Stretch.UniformToFill }.Named($"Showcase.Thumbnail.{i}");
            var frame = new Border { CornerRadius = new CornerRadius(8), ClipToBounds = true, Child = new Viewbox { Child = image } };
            var title = Text(example.Title, 12, K.Ink, FontWeight.Medium, true);
            var tile = new Button
            {
                Padding = new Thickness(4), CornerRadius = new CornerRadius(12), Cursor = new Cursor(StandardCursorType.Hand),
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Top,
                Content = Col(6, frame, Columns("*,Auto", 4, title, Icon(TablerIconKind.ArrowsMaximize, 13)).Margin(4, 2))
            }.Named($"Showcase.Open.{i}");
            tile.Classes.Add("Ghost");
            tile.Bind(Button.BorderBrushProperty, K.Line60);
            tile.BorderThickness = new Thickness(1);
            AutomationProperties.SetName(tile, example.Title);
            AutomationProperties.SetHelpText(tile, example.Description);
            _tiles.Children.Add(tile);
            Request(image, example.File + _suffix, 480);
        }
        var intro = Columns("*,Auto", 8, Text(Of("界面预览", "Screenshots"), 15, K.Ink, FontWeight.SemiBold),
            Text(Of("示例数据", "Sample data"), 11, K.Muted));
        _gallery = Col(10, banner, intro.Margin(0, 3), _tiles).Named("Showcase");
        _gallery.VerticalAlignment = VerticalAlignment.Top;
        _gallery.AddHandler(Button.ClickEvent, Clicked);
        _gallery.SizeChanged += Resize;
        _gallery.ActualThemeVariantChanged += ThemeChanged;
        _viewer = BuildViewer();
        pane.Children.Add(_gallery);
        _motion.Enter(_gallery, y: 5, duration: 201);
        ThemeChanged(null, EventArgs.Empty);
    }

    private void ThemeChanged(object? sender, EventArgs args) => Request(_hero, _gallery.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark ? "intro-dark.png" : "intro.png", 1500);

    private void Resize(object? sender, SizeChangedEventArgs args)
    {
        if (!args.HeightChanged || _detached) return;
        // Keep the original README control, data binding, lifetime and security restrictions intact.
        var offset = new Thickness(_original.Left, _original.Top + args.NewSize.Height + 12, _original.Right, _original.Bottom);
        var previous = _margin;
        _margin = _readme.SetValue(Control.MarginProperty, offset, BindingPriority.Animation);
        previous?.Dispose();
    }

    private Border BuildViewer()
    {
        _scroll.Content = _preview;
        var image = new Border { Child = _scroll, ClipToBounds = true, CornerRadius = new CornerRadius(12) }.Bind(Border.BackgroundProperty, K.Inset);
        var controls = Columns("Auto,*,Auto", 8, Row(4, _previous, _position, _next), _heading, Row(4, _zoom, _close));
        var grid = Rows("Auto,*,Auto", 12, controls, image, _description);
        var surface = new Border { Child = grid, Padding = new Thickness(14), ClipToBounds = true, CornerRadius = new CornerRadius(15),
            BorderThickness = new Thickness(1), ZIndex = 10 }.Bind(Border.BackgroundProperty, K.Popup).Bind(Border.BorderBrushProperty, K.Line);
        surface.Named("Showcase.Viewer");
        Grid.SetColumnSpan(surface, Math.Max(1, _body.ColumnDefinitions.Count));
        Grid.SetRowSpan(surface, Math.Max(1, _body.RowDefinitions.Count));
        KeyboardNavigation.SetTabNavigation(surface, KeyboardNavigationMode.Cycle);
        surface.AddHandler(InputElement.KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        surface.AddHandler(Button.ClickEvent, Clicked);
        return surface;
    }

    private void Clicked(object? sender, RoutedEventArgs args)
    {
        if (args.Source is not Button button) return;
        if (button == _close) Close();
        else if (button == _zoom) Zoom(!_actualSize);
        else if (button == _previous) Select(_selected - 1);
        else if (button == _next) Select(_selected + 1);
        else if (_tiles.Children.IndexOf(button) is var index && index >= 0) Open(index);
        else return;
        args.Handled = true;
    }

    private void OnKey(object? sender, KeyEventArgs args)
    {
        if (args.KeyModifiers != KeyModifiers.None) return;
        switch (args.Key)
        {
            case Key.Escape: Close(); break;
            case Key.Left when !_actualSize: Select(_selected - 1); break;
            case Key.Right when !_actualSize: Select(_selected + 1); break;
            default: return;
        }
        args.Handled = true;
    }

    private void Open(int index)
    {
        if (_detached) return;
        _motion.ClearOutgoing(_body);
        if (_viewer.Parent is not null) return;
        _viewer.IsEnabled = true;
        _body.Children.Add(_viewer);
        _motion.Enter(_viewer, y: 8, scale: .98, duration: 199);
        _tabs.SelectionChanged += TabChanged;
        Select(index);
        _close.Focus();
    }

    private void TabChanged(object? sender, SelectionChangedEventArgs args)
    {
        if (args.Source == _tabs) Close(false);
    }

    private void Select(int index)
    {
        _selected = (index + _examples.Length) % _examples.Length;
        var example = _examples[_selected];
        _position.Text = $"{_selected + 1} / {_examples.Length}";
        _heading.Text = example.Title;
        _description.Text = example.Description;
        _motion.Enter(_description, y: 3, duration: 128);
        _motion.Enter(_heading, y: 2, duration: 142);
        AutomationProperties.SetName(_preview, example.Description);
        Zoom(false);
        Request(_preview, example.File + _suffix, 0);
    }

    private void Zoom(bool actualSize)
    {
        var changed = _actualSize != actualSize;
        _actualSize = actualSize;
        var label = actualSize ? Of("适合窗口", "Fit to window") : Of("实际大小", "Actual size");
        AutomationProperties.SetName(_zoom, label);
        ToolTip.SetTip(_zoom, label);
        _zoom.Content = Icon(actualSize ? TablerIconKind.ZoomOut : TablerIconKind.ZoomIn, 15, K.Ink);
        _preview.Stretch = actualSize ? Stretch.None : Stretch.Uniform;
        if (changed) _motion.Enter(_preview, y: 0, scale: actualSize ? .94 : 1.04, duration: 174);
        _scroll.HorizontalScrollBarVisibility = _scroll.VerticalScrollBarVisibility = actualSize ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        _scroll.Offset = default;
    }

    private void Close(bool focus = true)
    {
        _tabs.SelectionChanged -= TabChanged;
        foreach (var button in new[] { _previous, _next, _zoom, _close })
            if (ToolTip.GetIsOpen(button)) ToolTip.SetIsOpen(button, false);
        _wanted.Remove(_preview);
        if (focus && !_detached && _viewer.Parent == _body)
        {
            _tiles.Children[_selected].Focus();
            _motion.Retire(_body, _viewer, () => Clear(_preview));
        }
        else
        {
            _motion.ClearOutgoing(_body);
            _body.Children.Remove(_viewer);
            Clear(_preview);
        }
    }

    private static void Clear(Image image)
    {
        var previous = image.Source;
        image.Source = null;
        (previous as Bitmap)?.Dispose();
    }

    // Decode in order. Rapid changes only publish the newest choice and never leave a file handle open.
    private void Request(Image image, string filename, int width)
    {
        if (_detached || _wanted.GetValueOrDefault(image) == filename) return;
        _wanted[image] = filename;
        if (image != _hero && image != _preview) Clear(image);
        _decoding = DecodeAsync(_decoding, image, filename, width);
    }

    private async Task DecodeAsync(Task previous, Image image, string filename, int width)
    {
        await previous;
        if (_detached || _wanted.GetValueOrDefault(image) != filename) return;
        try
        {
            var decoded = await Task.Run(() =>
            {
                using var file = File.OpenRead(Path.Combine(_directory, filename));
                return width > 0 ? Bitmap.DecodeToWidth(file, width) : new Bitmap(file);
            });
            if (_detached || _wanted.GetValueOrDefault(image) != filename) { decoded.Dispose(); return; }
            Clear(image);
            image.Source = decoded;
            _motion.Enter(image, y: image == _hero ? 0 : 2, scale: image == _preview ? .987 : 1, duration: 161);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _logger.LogWarning(ex, "Could not display the bundled example {ImageName}.", filename);
            if (!_detached && _wanted.GetValueOrDefault(image) == filename)
            {
                if (image == _preview) Clear(image);
                if (image == _preview) _description.Text = Of("无法载入此示例。", "This screenshot is unavailable.");
                else if (image.Parent is Viewbox { Parent: Border frame }) frame.IsVisible = false;
            }
        }
    }

    public Task Detach()
    {
        _detached = true;
        // The host can retain the last keyboard or pointer target beyond this page's lifetime.
        // Break every route from a remembered button back into the collectible mod assembly.
        _viewer.RemoveHandler(InputElement.KeyDownEvent, OnKey);
        _viewer.RemoveHandler(Button.ClickEvent, Clicked);
        _gallery.RemoveHandler(Button.ClickEvent, Clicked);
        _gallery.SizeChanged -= Resize;
        _gallery.ActualThemeVariantChanged -= ThemeChanged;
        Close(false);
        _pane.Children.Remove(_gallery);
        _tiles.Children.Clear();
        _gallery.Children.Clear();
        _margin?.Dispose();
        foreach (var image in _wanted.Keys) Clear(image);
        _wanted.Clear();
        return _decoding;
    }
}

// Keep the host's dynamic resource bindings on the native mod details screen.
internal static class GalleryResources
{
    public static T Bind<T>(this T target, AvaloniaProperty property, string key) where T : AvaloniaObject
    {
        target.Bind(property, new DynamicResourceExtension(key));
        return target;
    }
}
