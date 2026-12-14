using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Everywhere.Interop;
using Posyra.Framelet.Core;
using Posyra.Framelet.Services;
using Posyra.Framelet.Ui;
using SkiaSharp;
using static Posyra.Framelet.Core.Tr;
using static Posyra.Framelet.Ui.Kit;
using Glyph = Tabler.Avalonia.TablerIconKind;

namespace Posyra.Framelet.Views;

internal enum PinAction { Copy, CopyText, Save, Edit, Ask, Clone }

/// <summary>One independent, borderless reference. Presentation zoom and opacity never affect the original pixels.</summary>
internal sealed class PinWindow : Window
{
    public Clip Original { get; }
    public Clip Picture { get; }
    public bool IsThrough { get; private set; }
    public bool IsThumbnail { get; private set; }
    public bool IsLocked { get; private set; }
    public int Turns { get; private set; }
    public bool IsFlippedX { get; private set; }
    public bool IsFlippedY { get; private set; }
    public double Scale { get; private set; }
    public bool IsClosed { get; private set; }
    public event Action<PinWindow, PinAction>? ActionRequested;
    public event Action? StateChanged;

    private readonly Kit _k;
    private readonly FrameletSettings _settings;
    private readonly IWindowHelper _windows;
    private readonly PinImage _image;
    private readonly Border _frame, _toolbar, _readout, _more;
    private readonly TextBlock _info;
    private readonly Button _pin, _mini;
    private readonly Bitmap _pixels;
    private readonly DispatcherTimer _hide = new() { Interval = TimeSpan.FromMilliseconds(1150) };
    private readonly double _initialScale;
    private double _oldScale;
    private PointerPressedEventArgs? _dragStart;
    private double DesktopScale => OperatingSystem.IsMacOS() ? 1 : RenderScaling;
    private int PixelWidth => (Turns & 1) == 0 ? Picture.Width : Picture.Height;
    private int PixelHeight => (Turns & 1) == 0 ? Picture.Height : Picture.Width;

    public PinWindow(Clip original, Clip picture, SKBitmap bitmap, FrameletSettings settings, IWindowHelper windows, int offset)
    {
        _settings = settings;
        _windows = windows;
        _k = Kit.For(settings);
        Original = original;
        Picture = picture;
        _pixels = Pixels.ToAvalonia(bitmap);
        _image = new PinImage(_pixels).Named("PinImage");
        _pin = _k.Button(Glyph.Pin, null, Of("切换置顶  T", "Always on top  T"), ToggleTop, height: 29, iconSize: 16).Named("PinTop");
        _mini = _k.Button(Glyph.ArrowsMinimize, null, Of("切换缩略图  M", "Thumbnail  M"), ToggleThumbnail, height: 29, iconSize: 16);
        _toolbar = _k.Card(Row(1, _pin, _mini,
            _k.Button(Glyph.PhotoEdit, null, Of("继续标注  Space", "Edit  Space"), () => Request(PinAction.Edit), height: 29, iconSize: 16).Named("PinEdit"),
            _k.Button(Glyph.Sparkles, null, Of("询问 EveryWhere  A", "Ask EveryWhere  A"), () => Request(PinAction.Ask), Tone.Accent, 29, 17).Named("PinAsk"),
            _k.Button(Glyph.Copy, null, Of("复制图片  ⌘ / Ctrl + C", "Copy image  ⌘ / Ctrl + C"), () => Request(PinAction.Copy), height: 29, iconSize: 16).Named("PinCopy"),
            _k.Button(Glyph.Dots, null, Of("更多操作", "More actions"), ToggleMenu, height: 29).Named("PinMore"),
            _k.Button(Glyph.X, null, Of("关闭贴图  Esc", "Close pin  Esc"), Close, height: 29, iconSize: 16).Named("PinClose")), 11, 4, shadow: true);
        _toolbar.HorizontalAlignment = HorizontalAlignment.Right;
        _toolbar.VerticalAlignment = VerticalAlignment.Top;
        _toolbar.Margin = new Thickness(8);
        _toolbar.IsVisible = false;
        _info = _k.Text("", 11.5, _k.Ink, FontWeight.Medium);
        _readout = _k.Card(_info, 8, 6, shadow: true);
        _readout.HorizontalAlignment = HorizontalAlignment.Left;
        _readout.VerticalAlignment = VerticalAlignment.Bottom;
        _readout.Margin = new Thickness(8);
        _readout.IsHitTestVisible = false;
        _readout.IsVisible = false;
        _more = _k.Card(new Panel(), 12, 7);
        _more.Margin = new Thickness(10);
        _more.HorizontalAlignment = HorizontalAlignment.Right;
        _more.VerticalAlignment = VerticalAlignment.Center;
        _more.IsVisible = false;
        WindowDecorations = WindowDecorations.None;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        ShowActivated = false;
        ShowInTaskbar = false;
        CanResize = false;
        RequestedThemeVariant = _k.Theme;
        Title = Of("帧贴 · 桌面贴图", "Framelet · Pin");
        Topmost = settings.IsTopmost;
        Opacity = settings.PinOpacity / 100d;
        var imageSurface = new Border { Child = _image, Background = _k.Ground, ClipToBounds = true, CornerRadius = new CornerRadius(settings.PinRadius) };
        imageSurface.PointerPressed += Pressed;
        imageSurface.PointerMoved += Moved;
        imageSurface.PointerReleased += (_, _) => _dragStart = null;
        imageSurface.PointerCaptureLost += (_, _) => _dragStart = null;
        imageSurface.PointerWheelChanged += Wheel;
        var container = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = Avalonia.Media.StretchDirection.DownOnly,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Child = _toolbar };
        _frame = new Border
        {
            BorderBrush = _k.Line, BorderThickness = new Thickness(settings.HasPinBorder ? 1 : 0),
            CornerRadius = new CornerRadius(settings.PinRadius),
            Child = new Panel { Children = { imageSurface, container, _readout, _more } }
        }.Named("PinSurface");
        Content = _frame;
        var screen = Screens.Primary ?? Screens.All.FirstOrDefault();
        var bounds = screen?.WorkingArea ?? new PixelRect(0, 0, 1366, 768);
        var density = OperatingSystem.IsMacOS() ? 1 : screen?.Scaling ?? 1;
        _initialScale = Math.Max(.001, Math.Min(settings.PinZoom / 100d,
            Math.Min(bounds.Width * .62 / density / PixelWidth, bounds.Height * .66 / density / PixelHeight)));
        SetSize(_initialScale, null);
        WindowStartupLocation = WindowStartupLocation.Manual;
        Position = new PixelPoint(bounds.X + (int)((bounds.Width - Width * density) / 2 + (offset % 7 - 2) * 19 * density),
            bounds.Y + (int)((bounds.Height - Height * density) / 2 + (offset % 7 - 2) * 19 * density));
        _hide.Tick += (_, _) => { _hide.Stop(); _readout.IsVisible = false; };
        PointerEntered += (_, _) => { if (!IsThrough) { _toolbar.IsVisible = true; ShowInfo(); } };
        PointerExited += (_, _) => { _toolbar.IsVisible = false; _dragStart = null; };
        Deactivated += (_, _) => _more.IsVisible = false;
        Opened += (_, _) =>
        {
            ApplyWindow();
            try { windows.SetCornerRadius(this, settings.PinRadius); }
            catch (NotSupportedException) { }
        };
        AddHandler(KeyDownEvent, HandleKey, RoutingStrategies.Tunnel);
        Closed += (_, _) =>
        {
            IsClosed = true;
            _hide.Stop();
            _image.Source = null;
            _pixels.Dispose();
            ActionRequested = null;
            StateChanged = null;
        };
    }

    public Task<Clip> GetImageAsync(CancellationToken token)
    {
        var turns = Turns;
        var x = IsFlippedX;
        var y = IsFlippedY;
        var source = Picture;
        if (turns == 0 && !x && !y) return Task.FromResult(source);
        return Task.Run(() =>
        {
            using var pixels = source.Open(22);
            using var rotated = Pixels.Transform(pixels, turns, x, y);
            return Core.Clip.Picture(rotated);
        }, token);
    }

    public void RestoreInput()
    {
        IsThrough = false;
        ApplyWindow();
        if (!IsVisible) Show();
        _windows.RaiseWindow(this);
        StateChanged?.Invoke();
    }

    public void SetThrough(bool value)
    {
        IsThrough = value;
        _toolbar.IsVisible = _more.IsVisible = false;
        ApplyWindow();
        if (value) ShowInfo(Of("从帧贴页恢复交互", "Restore from Framelet"));
        StateChanged?.Invoke();
    }

    public void ToggleVisibility()
    {
        if (!IsVisible || IsThrough) RestoreInput();
        else { Hide(); StateChanged?.Invoke(); }
    }

    private void ApplyWindow()
    {
        _k.SetTone(_pin, Topmost ? Tone.Accent : Tone.Plain);
        _windows.SetWindowProperties(this, hitTestVisible: !IsThrough, layer: Topmost ? WindowLayer.Topmost : WindowLayer.Normal);
    }

    private void ToggleTop()
    {
        Topmost = !Topmost;
        ApplyWindow();
        ShowInfo(Topmost ? Of("已置顶", "Always on top") : Of("取消置顶", "Unpinned"));
        StateChanged?.Invoke();
    }

    private void Pressed(object? sender, PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(this);
        if (point.Properties.IsRightButtonPressed) { ToggleMenu(); e.Handled = true; return; }
        if (point.Properties.IsMiddleButtonPressed) { ToggleThumbnail(); e.Handled = true; return; }
        if (!point.Properties.IsLeftButtonPressed) return;
        if (_more.IsVisible) { _more.IsVisible = false; return; }
        if (e.ClickCount == 2)
        {
            switch (e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? PinDoubleClick.Thumbnail : _settings.PinAction)
            {
                case PinDoubleClick.Close: Close(); break;
                case PinDoubleClick.Hide: ToggleVisibility(); break;
                case PinDoubleClick.Edit: Request(PinAction.Edit); break;
                default: ToggleThumbnail(); break;
            }
            _dragStart = null;
        }
        else if (!IsLocked) _dragStart = e;
        e.Handled = true;
    }

    private void Moved(object? sender, PointerEventArgs e)
    {
        if (_dragStart is not { } start || IsLocked || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var delta = e.GetPosition(this) - start.GetPosition(this);
        if (delta.X * delta.X + delta.Y * delta.Y < 9) return;
        _dragStart = null;
        BeginMoveDrag(start);
    }

    private void Wheel(object? sender, PointerWheelEventArgs e)
    {
        if ((e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0) SetOpacity(Opacity + e.Delta.Y * .05);
        else Zoom(Math.Pow(1 + _settings.ZoomStep / 100d, Math.Clamp(e.Delta.Y, -4, 4)), e.GetPosition(this));
        e.Handled = true;
    }

    private void SetOpacity(double value)
    {
        Opacity = Math.Clamp(value, .15, 1);
        ShowInfo();
        StateChanged?.Invoke();
    }

    public void Zoom(double factor, Point? pivot = null)
    {
        if (IsLocked) return;
        IsThumbnail = false;
        _k.SetTone(_mini, Tone.Plain);
        SetSize(Scale * factor, pivot ?? new Point(Width / 2, Height / 2));
        ShowInfo();
    }

    private void SetSize(double scale, Point? pivot)
    {
        var oldW = Width;
        var oldH = Height;
        var maxAxis = Math.Max(PixelWidth, PixelHeight);
        var lower = 72d / maxAxis;
        var upper = Math.Max(lower, Math.Min(12, 6144d / maxAxis));
        Scale = Math.Clamp(scale, lower, upper);
        Width = Math.Max(48, Math.Round(PixelWidth * Scale) + 2);
        Height = Math.Max(38, Math.Round(PixelHeight * Scale) + 2);
        _image.Transform(Turns, IsFlippedX, IsFlippedY);
        if (pivot is { } point && oldW > 0 && oldH > 0)
        {
            var x = Position.X + (int)Math.Round(point.X * (1 - Width / oldW) * DesktopScale);
            var y = Position.Y + (int)Math.Round(point.Y * (1 - Height / oldH) * DesktopScale);
            if (Screens.ScreenFromWindow(this) is { } screen)
            {
                var work = screen.WorkingArea;
                x = Math.Clamp(x, work.X - (int)(Width * DesktopScale) + 34, work.Right - 34);
                y = Math.Clamp(y, work.Y - (int)(Height * DesktopScale) + 34, work.Bottom - 34);
            }
            Position = new PixelPoint(x, y);
        }
        StateChanged?.Invoke();
    }

    public void ToggleThumbnail()
    {
        if (IsLocked) return;
        if (!IsThumbnail) _oldScale = Scale;
        IsThumbnail = !IsThumbnail;
        _k.SetTone(_mini, IsThumbnail ? Tone.Accent : Tone.Plain);
        var target = IsThumbnail ? Math.Min(_oldScale, 155d / Math.Max(PixelWidth, PixelHeight)) : _oldScale;
        SetSize(target, new Point(Width / 2, Height / 2));
        ShowInfo();
    }

    private void Transform(int rotation = 0, bool horizontal = false, bool vertical = false)
    {
        if (rotation != 0 && IsFlippedX != IsFlippedY) rotation = -rotation;
        Turns = (Turns + rotation + 4) % 4;
        IsFlippedX ^= horizontal;
        IsFlippedY ^= vertical;
        SetSize(Scale, new Point(Width / 2, Height / 2));
        ShowInfo();
    }

    public void Reset()
    {
        Turns = 0;
        IsFlippedX = IsFlippedY = IsThrough = IsThumbnail = IsLocked = false;
        Opacity = 1;
        _k.SetTone(_mini, Tone.Plain);
        ApplyWindow();
        SetSize(_initialScale, new Point(Width / 2, Height / 2));
        ShowInfo();
    }

    private void ShowInfo(string? value = null)
    {
        _info.Text = value ?? $"{Scale:P0}   ·   {Of("不透明度", "Opacity")} {Opacity:P0}";
        _readout.IsVisible = Width > 142 && Height > 82;
        _hide.Stop();
        _hide.Start();
    }

    private void Request(PinAction action) => ActionRequested?.Invoke(this, action);

    private void ToggleMenu()
    {
        if (_more.IsVisible) { _more.IsVisible = false; return; }
        var list = Col(2);
        void Option(Glyph icon, string label, string key, Action action)
        {
            var row = Columns("Auto,*,Auto", 8, _k.Icon(icon, 15, _k.Muted), _k.Text(label, 12.5), _k.Text(key, 11, _k.Muted));
            var button = _k.Surface(row, label, () => { _more.IsVisible = false; action(); });
            button.Padding = new Thickness(8, 6);
            list.Children.Add(button);
        }
        Option(Glyph.Rotate, Of("向左旋转", "Rotate left"), "1", () => Transform(-1));
        Option(Glyph.RotateClockwise, Of("向右旋转", "Rotate right"), "2", () => Transform(1));
        Option(Glyph.FlipHorizontal, Of("水平翻转", "Flip horizontally"), "3", () => Transform(horizontal: true));
        Option(Glyph.FlipVertical, Of("垂直翻转", "Flip vertically"), "4", () => Transform(vertical: true));
        Option(Glyph.Restore, Of("还原", "Reset"), "0", Reset);
        list.Children.Add(_k.Divider());
        Option(Glyph.Opacity, Of("降低不透明度", "More transparent"), "[", () => SetOpacity(Opacity - .1));
        Option(Glyph.Contrast, Of("提高不透明度", "More opaque"), "]", () => SetOpacity(Opacity + .1));
        Option(IsLocked ? Glyph.LockOpen : Glyph.Lock, IsLocked ? Of("解锁位置", "Unlock position") : Of("锁定位置", "Lock position"), "L", ToggleLock);
        Option(Glyph.MouseOff, Of("穿透 · 帧贴页恢复", "Click through · restore in hub"), "P", () => SetThrough(true));
        Option(Glyph.EyeOff, Of("隐藏", "Hide"), "H", ToggleVisibility);
        list.Children.Add(_k.Divider());
        if (Original.Text is not null) Option(Glyph.ClipboardText, Of("复制原文", "Copy original text"), "", () => Request(PinAction.CopyText));
        Option(Glyph.CopyPlus, Of("复制为新贴图", "Duplicate"), "D", () => Request(PinAction.Clone));
        Option(Glyph.DeviceFloppy, Of("快速保存", "Quick save"), "S", () => Request(PinAction.Save));
        _more.Child = Scroll(list);
        _more.Width = Math.Min(270, Math.Max(56, Width - 20));
        _more.MaxHeight = Math.Max(25, Height - 22);
        _more.IsVisible = true;
    }

    private void ToggleLock()
    {
        IsLocked = !IsLocked;
        ShowInfo(IsLocked ? Of("位置已锁定", "Position locked") : Of("已解锁", "Unlocked"));
        StateChanged?.Invoke();
    }

    private void HandleKey(object? sender, KeyEventArgs e)
    {
        if (e.Handled || IsClosed) return;
        var step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 10 : 1;
        switch (e.Key)
        {
            case Key.Escape: if (_more.IsVisible) _more.IsVisible = false; else Close(); break;
            case Key.C: Request(PinAction.Copy); break;
            case Key.S: Request(PinAction.Save); break;
            case Key.Space: Request(PinAction.Edit); break;
            case Key.A: Request(PinAction.Ask); break;
            case Key.D: Request(PinAction.Clone); break;
            case Key.D0 or Key.NumPad0: Reset(); break;
            case Key.D1: Transform(-1); break;
            case Key.D2: Transform(1); break;
            case Key.D3: Transform(horizontal: true); break;
            case Key.D4: Transform(vertical: true); break;
            case Key.Add or Key.OemPlus: Zoom(1.15); break;
            case Key.Subtract or Key.OemMinus: Zoom(1 / 1.15); break;
            case Key.OemOpenBrackets: SetOpacity(Opacity - .05); break;
            case Key.OemCloseBrackets: SetOpacity(Opacity + .05); break;
            case Key.M: ToggleThumbnail(); break;
            case Key.L: ToggleLock(); break;
            case Key.T: ToggleTop(); break;
            case Key.P: SetThrough(true); break;
            case Key.H: ToggleVisibility(); break;
            case Key.Left or Key.Right or Key.Up or Key.Down when !IsLocked:
                Position = new PixelPoint(Position.X + (e.Key == Key.Left ? -step : e.Key == Key.Right ? step : 0),
                    Position.Y + (e.Key == Key.Up ? -step : e.Key == Key.Down ? step : 0));
                break;
            default: return;
        }
        e.Handled = true;
    }

    private sealed class PinImage(Bitmap bitmap) : Control
    {
        public Bitmap? Source { get; set; } = bitmap;
        private int _rotation;
        private bool _flipX, _flipY;

        public void Transform(int rotation, bool flipX, bool flipY)
        {
            _rotation = rotation;
            _flipX = flipX;
            _flipY = flipY;
            InvalidateVisual();
        }

        public override void Render(DrawingContext context)
        {
            if (Source is not { } pixels) return;
            var w = pixels.PixelSize.Width;
            var h = pixels.PixelSize.Height;
            var side = (_rotation & 1) == 1;
            var scale = Math.Min(Bounds.Width / (side ? h : w), Bounds.Height / (side ? w : h));
            var transform = Matrix.CreateRotation(_rotation * Math.PI / 2) * Matrix.CreateScale(_flipX ? -1 : 1, _flipY ? -1 : 1) *
                Matrix.CreateTranslation(Bounds.Width / 2, Bounds.Height / 2);
            using var push = context.PushTransform(transform);
            context.DrawImage(pixels, new Rect(-w * scale / 2, -h * scale / 2, w * scale, h * scale));
        }
    }
}
