using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Automation;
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
    public long DisplayPixels => (long)_pixels.PixelSize.Width * _pixels.PixelSize.Height;
    public bool IsThrough { get; private set; }
    public bool IsThumbnail { get; private set; }
    public bool IsLocked { get; private set; }
    public int Turns { get; private set; }
    public bool IsFlippedX { get; private set; }
    public bool IsFlippedY { get; private set; }
    public double Scale { get; private set; }
    public double ImageOpacity { get; private set; }
    public bool IsHidden => _hiding || !IsVisible;
    public bool IsDismissing { get; private set; }
    internal bool Moving => _trajectory.Moving;
    public bool IsClosed { get; private set; }
    public event Action<PinWindow, PinAction>? ActionRequested;
    public event Action? StateChanged;

    private readonly Kit _k;
    private readonly FrameletSettings _settings;
    private readonly WindowMotion _trajectory;
    private bool _hiding;
    private bool MenuOpen => _k.Motion.Showing(_more);
    private readonly IWindowHelper _windows;
    private readonly PinImage _image;
    private readonly Border _frame, _toolbar, _readout, _more, _imageSurface;
    private readonly Popup _popup;
    private readonly Panel _layers;
    private Slider? _opacityControl;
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

    public PinWindow(Clip original, Clip picture, SKBitmap bitmap, FrameletSettings settings, IWindowHelper windows, int offset,
        PixelPoint? pointer, PixelRect? selection)
    {
        _settings = settings;
        _windows = windows;
        _k = Kit.For(settings);
        _trajectory = new WindowMotion(this, _k.Motion);
        ImageOpacity = settings.PinOpacity / 100d;
        Original = original;
        Picture = picture;
        _pixels = Pixels.ToAvalonia(bitmap);
        _image = new PinImage(_pixels).Named("PinImage");
        _pin = _k.Button(Glyph.Pin, null, Of("切换置顶  T", "Always on top  T"), ToggleTop, height: 29, iconSize: 16).Named("PinTop");
        _mini = _k.Button(Glyph.ArrowsMinimize, null, Of("切换缩略图  M", "Thumbnail  M"), ToggleThumbnail, height: 29, iconSize: 16);
        _toolbar = _k.Card(Row(1, _pin, _mini,
            _k.Button(Glyph.PhotoEdit, null, Of("继续标注  Space", "Edit  Space"), () => Request(PinAction.Edit), height: 29, iconSize: 16).Named("PinEdit"),
            _k.Button(Glyph.Sparkles, null, Of("询问 Everywhere  A", "Ask Everywhere  A"), () => Request(PinAction.Ask), Tone.Accent, 29, 17).Named("PinAsk"),
            _k.Button(Glyph.Copy, null, Of("复制图片  ⌘ / Ctrl + C", "Copy image  ⌘ / Ctrl + C"), () => Request(PinAction.Copy), height: 29, iconSize: 16).Named("PinCopy"),
            _k.Button(Glyph.Dots, null, Of("更多操作", "More actions"), ToggleMenu, height: 29).Named("PinMore"),
            _k.Button(Glyph.X, null, Of("关闭贴图  Esc", "Close pin  Esc"), Dismiss, height: 29, iconSize: 16).Named("PinClose")), 14, 5, _k.Glass, shadow: true);
        _toolbar.HorizontalAlignment = HorizontalAlignment.Right;
        _toolbar.VerticalAlignment = VerticalAlignment.Top;
        _toolbar.Margin = new Thickness(8);
        _toolbar.IsVisible = false;
        _info = _k.Text("", 11.5, _k.Ink, FontWeight.Medium);
        _readout = _k.Card(Row(5, _k.Icon(Glyph.Zoom, 15, _k.Accent), _info), 10, 7, _k.Glass, shadow: true);
        _readout.HorizontalAlignment = HorizontalAlignment.Left;
        _readout.VerticalAlignment = VerticalAlignment.Bottom;
        _readout.Margin = new Thickness(8);
        _readout.IsHitTestVisible = false;
        _readout.IsVisible = false;
        _more = _k.Card(new Panel(), 16, 9).Named("PinMenu");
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
        var imageSurface = new Border { Child = _image, Background = Brushes.Transparent, ClipToBounds = true, CornerRadius = new CornerRadius(settings.PinRadius) };
        _imageSurface = new Border
        {
            Child = imageSurface, Opacity = ImageOpacity, BorderBrush = _k.Line,
            BorderThickness = new Thickness(settings.HasPinBorder ? 1 : 0), CornerRadius = new CornerRadius(settings.PinRadius)
        }.Named("PinContent");
        _k.Motion.Fade(_imageSurface, 88);
        _imageSurface.PointerPressed += Pressed;
        _imageSurface.PointerMoved += Moved;
        _imageSurface.PointerReleased += (_, _) => _dragStart = null;
        _imageSurface.PointerCaptureLost += (_, _) => _dragStart = null;
        _imageSurface.PointerWheelChanged += Wheel;
        var container = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = Avalonia.Media.StretchDirection.DownOnly,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Child = _toolbar };
        _popup = new Popup { Placement = PlacementMode.Right, IsLightDismissEnabled = true, HorizontalOffset = 4 }.Named("SmallPinMenu");
        _popup.Closed += (_, _) => CloseMenu();
        _layers = new Panel { Children = { _imageSurface, container, _readout, _more, _popup } };
        _frame = new Border
        {
            CornerRadius = new CornerRadius(settings.PinRadius),
            Child = _layers
        }.Named("PinSurface");
        Content = _frame;
        _popup.PlacementTarget = _frame;
        var placement = FloatingPlacement.Choose(Screens, settings.PinPosition, pointer, selection);
        _initialScale = placement.PinScale(PixelWidth, PixelHeight, settings.PinZoom);
        SetSize(_initialScale, null);
        WindowStartupLocation = WindowStartupLocation.Manual;
        Position = placement.Locate(Width, Height, offset);
        _hide.Tick += (_, _) => { _hide.Stop(); _k.Motion.Present(_readout, false); };
        PointerEntered += (_, _) =>
        {
            if (IsThrough || MenuOpen) return;
            _k.Motion.Present(_toolbar, true, y: -4, scale: .98);
            ShowInfo();
        };
        PointerExited += (_, _) => { _k.Motion.Present(_toolbar, false, y: -4); _dragStart = null; };
        Deactivated += (_, _) => { if (!_popup.IsOpen) CloseMenu(); };
        // Do not replay the entrance on the temporary Hide/Show around a capture.
        _k.Motion.Enter(_frame, y: 5, scale: .968, duration: 205);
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
            CloseMenu();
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
            using var pixels = source.Open(22, token);
            using var rotated = Pixels.Transform(pixels, turns, x, y, token);
            return Core.Clip.Picture(rotated, token: token);
        }, token);
    }

    public void RestoreInput()
    {
        if (IsClosed || IsDismissing) return;
        var reversing = _hiding && IsVisible;
        _hiding = false;
        IsThrough = false;
        ApplyWindow();
        if (!IsVisible)
        {
            _k.Motion.Enter(_frame, y: 5, scale: .968, duration: 205);
            Show();
        }
        else if (reversing) _k.Motion.Enter(_frame, y: 4, scale: .97, duration: 190);
        _windows.RaiseWindow(this);
        StateChanged?.Invoke();
    }

    public void SetThrough(bool value)
    {
        IsThrough = value;
        CloseMenu();
        _k.Motion.Present(_toolbar, false, y: -4);
        ApplyWindow();
        if (value) ShowInfo(Of("从帧贴页恢复交互", "Restore from Framelet"));
        StateChanged?.Invoke();
    }

    public void ToggleVisibility()
    {
        if (IsHidden || IsThrough) RestoreInput();
        else
        {
            if (IsDismissing) return;
            CloseMenu();
            _hiding = true;
            _k.Motion.Exit(_frame, () =>
            {
                if (IsClosed || !_hiding) return;
                if (IsDismissing) Close();
                else Hide();
            }, scale: .96, y: 6);
            StateChanged?.Invoke();
        }
    }

    public void Dismiss()
    {
        if (IsClosed || IsDismissing) return;
        IsDismissing = true;
        if (!IsVisible) { Close(); return; }
        if (_hiding) return;
        CloseMenu();
        _k.Motion.Exit(_frame, () => { if (!IsClosed && IsVisible) Close(); }, scale: .94, y: 7, duration: 137);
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
        if (MenuOpen) { CloseMenu(); return; }
        if (e.ClickCount == 2)
        {
            switch (e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? PinDoubleClick.Thumbnail : _settings.PinAction)
            {
                case PinDoubleClick.Close: Dismiss(); break;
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
        _trajectory.Complete();
        BeginMoveDrag(start);
    }

    private void Wheel(object? sender, PointerWheelEventArgs e)
    {
        if ((e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0) SetOpacity(ImageOpacity + e.Delta.Y * .05);
        else Zoom(Math.Pow(1 + _settings.ZoomStep / 100d, Math.Clamp(e.Delta.Y, -4, 4)), e.GetPosition(this));
        e.Handled = true;
    }

    private void SetOpacity(double value)
    {
        _imageSurface.Opacity = ImageOpacity = Math.Clamp(value, .15, 1);
        if (_opacityControl is { } slider && Math.Abs(slider.Value - ImageOpacity * 100) > .1) slider.Value = Math.Round(ImageOpacity * 100);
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

    private void SetSize(double scale, Point? pivot, int duration = 138)
    {
        var oldW = Width;
        var oldH = Height;
        var maxAxis = Math.Max(PixelWidth, PixelHeight);
        var lower = 72d / maxAxis;
        var upper = Math.Max(lower, Math.Min(12, 6144d / maxAxis));
        Scale = Math.Clamp(scale, lower, upper);
        var width = Math.Max(48, Math.Round(PixelWidth * Scale) + 2);
        var height = Math.Max(38, Math.Round(PixelHeight * Scale) + 2);
        var target = Position;
        if (pivot is { } point && oldW > 0 && oldH > 0)
        {
            var x = Position.X + (int)Math.Round(point.X * (1 - width / oldW) * DesktopScale);
            var y = Position.Y + (int)Math.Round(point.Y * (1 - height / oldH) * DesktopScale);
            if (Screens.ScreenFromWindow(this) is { } screen)
            {
                var work = screen.WorkingArea;
                x = Math.Clamp(x, work.X - (int)(width * DesktopScale) + 34, work.Right - 34);
                y = Math.Clamp(y, work.Y - (int)(height * DesktopScale) + 34, work.Bottom - 34);
            }
            target = new PixelPoint(x, y);
        }
        _trajectory.To(width, height, target, duration, _image.Toward(Turns, IsFlippedX, IsFlippedY));
        StateChanged?.Invoke();
    }

    public void ToggleThumbnail()
    {
        if (IsLocked) return;
        if (!IsThumbnail) _oldScale = Scale;
        IsThumbnail = !IsThumbnail;
        _k.SetTone(_mini, IsThumbnail ? Tone.Accent : Tone.Plain);
        var target = IsThumbnail ? Math.Min(_oldScale, 155d / Math.Max(PixelWidth, PixelHeight)) : _oldScale;
        SetSize(target, new Point(Width / 2, Height / 2), IsThumbnail ? 216 : 242);
        ShowInfo();
    }

    private void Transform(int rotation = 0, bool horizontal = false, bool vertical = false)
    {
        if (rotation != 0 && IsFlippedX != IsFlippedY) rotation = -rotation;
        Turns = (Turns + rotation + 4) % 4;
        IsFlippedX ^= horizontal;
        IsFlippedY ^= vertical;
        SetSize(Scale, new Point(Width / 2, Height / 2), 228);
        ShowInfo();
    }

    public void Reset()
    {
        if (MenuOpen) CloseMenu();
        Turns = 0;
        IsFlippedX = IsFlippedY = IsThrough = IsThumbnail = IsLocked = false;
        _imageSurface.Opacity = ImageOpacity = 1;
        _k.SetTone(_mini, Tone.Plain);
        ApplyWindow();
        SetSize(_initialScale, new Point(Width / 2, Height / 2), 224);
        ShowInfo();
    }

    private void ShowInfo(string? value = null)
    {
        _info.Text = value ?? $"{Scale:P0}   ·   {Of("不透明度", "Opacity")} {ImageOpacity:P0}";
        var show = _trajectory.Target is { Width: > 167, Height: > 82 };
        _k.Motion.Present(_readout, show, y: 3, duration: 130);
        _hide.Stop();
        _hide.Start();
    }

    private void Request(PinAction action) => ActionRequested?.Invoke(this, action);

    private void CloseMenu()
    {
        // Dismiss an external popup synchronously so focus and Escape return to the pin.
        if (_popup.Child == _more) _more.IsVisible = false;
        else _k.Motion.Present(_more, false);
        _opacityControl = null;
        if (_popup.IsOpen) _popup.IsOpen = false;
        if (_popup.Child == _more)
        {
            _popup.Child = null;
            if (!IsClosed) _layers.Children.Add(_more);
        }
        if (!IsClosed && IsPointerOver && !IsThrough) _k.Motion.Present(_toolbar, true, y: -4);
    }

    private void ToggleMenu()
    {
        if (MenuOpen) { CloseMenu(); return; }
        _k.Motion.Present(_toolbar, false, y: -4);
        var list = Col(4);
        var size = _k.Text($"{PixelWidth} × {PixelHeight} px", 12.5, _k.Ink, FontWeight.SemiBold).Named("PinDimensions");
        var head = Columns("Auto,*,Auto", 7, Brand.Mark(21), size,
            _k.Button(Glyph.X, null, Of("关闭菜单  Esc", "Close menu  Esc"), CloseMenu, height: 25, iconSize: 15).Named("ClosePinMenu"));
        list.Children.Add(head.Margin(5, 1));
        Button TransformButton(Glyph icon, string title, string key, Action change)
        {
            var button = _k.Button(icon, null, $"{title}    {key}", () => { CloseMenu(); change(); }, Tone.Soft, 33, 17).Named("PinTransform." + key);
            button.Width = double.NaN;
            return button;
        }
        var transform = Columns("*,*,*,*,*", 4,
            TransformButton(Glyph.Rotate, Of("向左旋转", "Rotate left"), "1", () => Transform(-1)),
            TransformButton(Glyph.RotateClockwise, Of("向右旋转", "Rotate right"), "2", () => Transform(1)),
            TransformButton(Glyph.FlipHorizontal, Of("水平翻转", "Flip horizontally"), "3", () => Transform(horizontal: true)),
            TransformButton(Glyph.FlipVertical, Of("垂直翻转", "Flip vertically"), "4", () => Transform(vertical: true)),
            TransformButton(Glyph.Restore, Of("还原", "Reset"), "0", Reset));
        list.Children.Add(transform.Margin(1, 2));
        var percent = _k.Text($"{ImageOpacity:P0}", 12, _k.Accent, FontWeight.SemiBold);
        percent.MinWidth = 34;
        percent.TextAlignment = TextAlignment.Right;
        var opacity = new Slider { Minimum = 15, Maximum = 100, Value = Math.Round(ImageOpacity * 100), TickFrequency = 1, IsSnapToTickEnabled = true,
            Height = 26, SmallChange = 1, LargeChange = 5, Foreground = _k.Accent }.Named("Opacity");
        _k.StyleSlider(opacity);
        _opacityControl = opacity;
        AutomationProperties.SetName(opacity, Of("不透明度", "Opacity"));
        opacity.PropertyChanged += (_, e) =>
        {
            if (e.Property != Slider.ValueProperty) return;
            percent.Text = $"{opacity.Value:0}%";
            if (Math.Abs(ImageOpacity * 100 - opacity.Value) > .1) SetOpacity(opacity.Value / 100);
        };
        list.Children.Add(Columns("Auto,*,Auto", 7, _k.Icon(Glyph.Opacity, 16, _k.Muted), opacity, percent).Margin(6, 1));
        list.Children.Add(_k.Divider());
        void Option(Glyph icon, string label, string key, Action action)
        {
            var row = Columns("Auto,*,Auto", 9, _k.Icon(icon, 16, _k.Muted), _k.Text(label, 12.5), _k.Text(key, 11, _k.Muted));
            var button = _k.Surface(row, label, () => { CloseMenu(); action(); }).Named("PinAction." + key);
            button.Padding = new Thickness(8, 0);
            button.Height = 28;
            button.CornerRadius = new CornerRadius(8);
            list.Children.Add(button);
        }
        Option(IsLocked ? Glyph.LockOpen : Glyph.Lock, IsLocked ? Of("解锁位置", "Unlock position") : Of("锁定位置", "Lock position"), "L", ToggleLock);
        Option(Glyph.MouseOff, Of("穿透 · 帧贴页恢复", "Click through · restore in hub"), "P", () => SetThrough(true));
        Option(Glyph.EyeOff, Of("隐藏", "Hide"), "H", ToggleVisibility);
        list.Children.Add(_k.Divider());
        if (Original.Text is not null) Option(Glyph.ClipboardText, Of("复制原文", "Copy original text"), "", () => Request(PinAction.CopyText));
        Option(Glyph.CopyPlus, Of("复制为新贴图", "Duplicate"), "D", () => Request(PinAction.Clone));
        Option(Glyph.DeviceFloppy, Of("快速保存", "Quick save"), "S", () => Request(PinAction.Save));
        _more.Child = list;
        _more.Width = 262;
        var outside = Math.Min(Width, _trajectory.Target.Width) < 300 || Math.Min(Height, _trajectory.Target.Height) < (Original.Text is not null ? 360 : 330);
        _more.Margin = new Thickness(outside ? 0 : 12);
        _more.IsVisible = true;
        if (outside)
        {
            _layers.Children.Remove(_more);
            _popup.Child = _more;
            _popup.IsOpen = true;
        }
        _k.Motion.Enter(_more, y: 5, x: 3, scale: .975, duration: 175);
    }

    private void ToggleLock()
    {
        IsLocked = !IsLocked;
        ShowInfo(IsLocked ? Of("位置已锁定", "Position locked") : Of("已解锁", "Unlocked"));
        StateChanged?.Invoke();
    }

    private void HandleKey(object? sender, KeyEventArgs e)
    {
        if (e.Handled || IsClosed || IsDismissing) return;
        if (MenuOpen && e.Key is not (Key.Escape or Key.OemOpenBrackets or Key.OemCloseBrackets)) CloseMenu();
        var step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 10 : 1;
        switch (e.Key)
        {
            case Key.Escape: if (MenuOpen) CloseMenu(); else Dismiss(); break;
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
            case Key.OemOpenBrackets: SetOpacity(ImageOpacity - .05); break;
            case Key.OemCloseBrackets: SetOpacity(ImageOpacity + .05); break;
            case Key.M: ToggleThumbnail(); break;
            case Key.L: ToggleLock(); break;
            case Key.T: ToggleTop(); break;
            case Key.P: SetThrough(true); break;
            case Key.H: ToggleVisibility(); break;
            case Key.Left or Key.Right or Key.Up or Key.Down when !IsLocked:
                _trajectory.Complete();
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
        private double _rotation, _horizontal = 1, _vertical = 1;

        // Use the shortest arc from the rendered pose. Export reads only the logical
        // quarter-turn and flip state, even when a second action interrupts this one.
        public Action<double>? Toward(int turns, bool flipX, bool flipY)
        {
            var from = _rotation;
            var delta = Math.IEEERemainder(turns - from, 4);
            var x = _horizontal;
            var y = _vertical;
            var toX = flipX ? -1d : 1d;
            var toY = flipY ? -1d : 1d;
            if (delta == 0 && x == toX && y == toY) return null;
            return p =>
            {
                _rotation = p == 1 ? turns : from + delta * p;
                _horizontal = p == 1 ? toX : x + (toX - x) * p;
                _vertical = p == 1 ? toY : y + (toY - y) * p;
                InvalidateVisual();
            };
        }

        public override void Render(DrawingContext context)
        {
            if (Source is not { } pixels) return;
            var w = pixels.PixelSize.Width;
            var h = pixels.PixelSize.Height;
            var angle = _rotation * Math.PI / 2;
            var sin = Math.Abs(Math.Sin(angle));
            var cos = Math.Abs(Math.Cos(angle));
            var scale = Math.Min(Bounds.Width / (w * cos + h * sin), Bounds.Height / (w * sin + h * cos));
            var transform = Matrix.CreateRotation(angle) * Matrix.CreateScale(_horizontal, _vertical) *
                Matrix.CreateTranslation(Bounds.Width / 2, Bounds.Height / 2);
            using var push = context.PushTransform(transform);
            context.DrawImage(pixels, new Rect(-w * scale / 2, -h * scale / 2, w * scale, h * scale));
        }
    }
}
