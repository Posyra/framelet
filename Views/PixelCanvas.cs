using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Posyra.Framelet.Core;
using Posyra.Framelet.Services;
using Posyra.Framelet.Ui;
using Posyra.Framelet.Platform;
using SkiaSharp;

namespace Posyra.Framelet.Views;

/// <summary>A single source-pixel document for an on-screen selection, imported image or an existing pin.</summary>
internal sealed class PixelCanvas : Control, IDisposable
{
    public Document Document { get; }
    public Scene Scene => _preview ?? Document.Current;
    public Viewport View => _viewport ?? Fit();
    public float DisplayZoom => IsFrozen ? View.Scale / Fit().Scale : View.Scale;
    public bool CanZoomOut => View.Scale > MinimumScale(Fit().Scale) * 1.001f;
    public bool IsLongPage => !IsFrozen && Document.Image.Height > Math.Max(800, Document.Image.Width * 1.55f);
    public bool FitWidth { get; private set; }
    public double ReadingFraction => Math.Clamp((Header - View.Y) / Math.Max(1, _source.Height * View.Scale - ReadingHeight), 0, 1);
    public double VisibleFraction => Math.Clamp(ReadingHeight / (_source.Height * View.Scale), 0, 1);
    public Thickness ReadingMargin => new(0, Header, 7, Footer);
    public bool IsDragging => _drag != Gesture.None;
    public bool IsPanning { get; set; }
    public bool HasGrid { get; private set; }
    public bool IsFrozen { get; private set; }
    public bool IsBlocked
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            InvalidateVisual();
        }
    }
    public FrameStyle Style
    {
        get;
        set { field = value; InvalidateVisual(); }
    }
    public Box? WindowHint { get; set; }
    public int Selected { get; private set; } = -1;
    public SKPoint Hover => _hover;
    public Ink Ink { get; set; }
    public Tool Tool { get; private set; }
    public event Action? Changed;
    public event Action? ViewChanged;
    public event Action? SelectionCompleted;
    public event Action? CopyRequested;
    public event Action? CancelRequested;
    public event Action<SKPoint, int>? TextRequested;
    public event Action<SKColor>? ColorSampled;
    public event Action<int>? SizeStep;

    private readonly SKBitmap _source;
    private readonly Kit _kit;
    internal CanvasColors LiveColors => CanvasColors.From(_kit);
    private void ThemeChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (!_isDisposed && e.Property == SolidColorBrush.ColorProperty) InvalidateVisual();
    }
    private readonly PageTiles? _tiles;
    private readonly FrameletSettings _settings;
    private readonly List<SKPoint> _stroke = [];
    private Viewport? _viewport, _zoomTarget;
    private double _readingPosition;
    private readonly FrameClock _zoom, _guideFade, _maskFade;
    private readonly MotionChoice _motion;
    private float _guides, _shade = 1;
    internal bool IsZooming => _zoom.Moving;
    private Viewport _startView;
    private Point _startPointer;
    private SKPoint _anchor, _hover;
    private Scene? _preview;
    private Grip _grip;
    private Gesture _drag;
    private IPointer? _pointer;
    private bool _hasHover;
    private bool _isDisposed;
    private StandardCursorType? _cursor;

    public PixelCanvas(SKBitmap source, FrameletSettings settings, bool isFrozen, Kit? kit = null)
    {
        _kit = kit ?? Kit.For(settings);
        _kit.Main.Solid.PropertyChanged += ThemeChanged;
        _kit.Paper.PropertyChanged += ThemeChanged;
        _kit.Ink.PropertyChanged += ThemeChanged;
        _settings = settings;
        _motion = MotionPreference.Resolve(settings.Motion);
        _zoom = new(this);
        _guideFade = new(this);
        _maskFade = new(this);
        _source = source;
        if (PageRender.NeedsBands(source.Width, source.Height)) _tiles = new PageTiles();
        source.SetImmutable();
        IsFrozen = isFrozen;
        if (isFrozen && _motion != MotionChoice.Off) _shade = .16f;
        HasGrid = settings.HasThirds;
        _guides = HasGrid ? 1 : 0;
        Document = new(source.Width, source.Height, !isFrozen, settings.UndoLimit);
        FitWidth = IsLongPage && source.Height > source.Width * 6L;
        var color = Core.Clip.TryColor(settings.PenColor, out var ink) ? ink : new SKColor(244, 84, 65);
        Ink = new(color, settings.StrokeWidth, settings.TextSize, settings.BlockSize, false, settings.HasTextOutline);
        Focusable = true;
        ClipToBounds = true;
        SizeChanged += (_, _) => { StopZoom(); _viewport = FitWidth ? ReadingView() : null; Notify(); };
        SetCursor(isFrozen ? StandardCursorType.Cross : StandardCursorType.Arrow);
    }

    public SKImage Snapshot() => SKImage.FromBitmap(_source);

    public SKColor ColorAt(SKPoint point) => _source.GetPixel(Math.Clamp((int)point.X, 0, _source.Width - 1), Math.Clamp((int)point.Y, 0, _source.Height - 1));

    public void SetTool(Tool tool)
    {
        AbortGesture();
        Tool = tool;
        Selected = -1;
        UpdateCursor();
        Notify();
    }

    public void Select(Box box)
    {
        AbortGesture();
        Document.Select(box);
        Selected = -1;
        Notify();
    }

    public void ChangeInk(Ink ink)
    {
        Ink = ink;
        if (Selected >= 0 && Selected < Scene.Marks.Length)
        {
            var mark = Scene.Marks[Selected];
            Document.Replace(Selected, mark with { Ink = ink });
        }
        Notify();
    }

    public void SetText(SKPoint origin, int index, string value)
    {
        var text = value.TrimEnd();
        if (text.Length == 0) return;
        var mark = new Mark(Tool.Text, origin, origin, Ink, text);
        if (index >= 0 && index < Document.Current.Marks.Length) Document.Replace(index, mark);
        else Document.Add(mark);
        Selected = -1;
        Notify();
    }

    public void DeleteSelected()
    {
        if (IsDragging || Selected < 0 || Selected >= Scene.Marks.Length) return;
        Document.Remove(Selected);
        Selected = -1;
        Notify();
    }

    public void Undo(bool redo = false)
    {
        AbortGesture();
        if (redo) Document.Redo(); else Document.Undo();
        Selected = -1;
        Notify();
    }

    public void ClearMarks()
    {
        Document.Clear();
        Selected = -1;
        Notify();
    }

    public void Nudge(int dx, int dy, bool resize)
    {
        if (!Scene.Crop.HasArea || IsDragging) return;
        if (Selected >= 0)
        {
            var mark = Scene.Marks[Selected];
            var grip = !resize ? Grip.Move : mark.IsLine || mark.IsStroke && !mark.Bounds.HasArea && mark.Path.Length > 1
                ? Grip.End : Grip.Right | Grip.Bottom;
            ApplyChange(MarkEditing.Change(mark, grip, new(dx, dy), Scene.Crop));
        }
        else Document.Select(Scene.Crop.Change(resize ? Grip.Right | Grip.Bottom : Grip.Move, dx, dy, Document.Image));
        Notify();
    }

    public void ReverseArrow()
    {
        if (IsDragging || Selected < 0 || Scene.Marks[Selected] is not { Tool: Tool.Arrow } arrow) return;
        ApplyChange(arrow with { A = arrow.B, B = arrow.A });
        Notify();
    }

    public void DuplicateSelected()
    {
        if (IsDragging || Selected < 0) return;
        var mark = Scene.Marks[Selected];
        var offset = Math.Max(4, MathF.Round(14 / View.Scale));
        var dx = mark.Bounds.Right + offset <= Scene.Crop.Right ? offset : -offset;
        var dy = mark.Bounds.Bottom + offset <= Scene.Crop.Bottom ? offset : -offset;
        var copy = MarkEditing.Change(mark, Grip.Move, new(dx, dy), Scene.Crop);
        if (copy.Tool == Tool.Step) copy = copy with { Text = Scene.NextStep(_settings.FirstStep).ToString() };
        Document.Add(copy);
        Selected = Scene.Marks.Length - 1;
        Notify();
    }

    private void ApplyChange(Mark next)
    {
        if (!next.IsDrawable || Document.Current.Marks[Selected] == next) return;
        Document.Replace(Selected, next);
        Ink = next.Ink;
    }

    private Grip HandleAt(SKPoint point) => Tool == Tool.Select && Selected >= 0
        ? MarkEditing.Hit(Scene.Marks[Selected], point, View) : Grip.None;

    public void DetachDisplay()
    {
        AbortGesture();
        IsFrozen = false;
        WindowHint = null;
        StopZoom();
        _viewport = null;
        if (!Scene.Crop.HasArea) Document.Select(Document.Image);
        Notify();
    }

    public void ToggleGuides()
    {
        HasGrid = !HasGrid;
        var from = _guides;
        var to = HasGrid ? 1 : 0;
        _guideFade.Start(_motion == MotionChoice.Off ? 0 : 132, p =>
        {
            _guides = (float)(from + (to - from) * p);
            InvalidateVisual();
        });
        Notify();
    }

    public void Shade(bool entering)
    {
        if (_motion == MotionChoice.Off) return;
        if (entering) _shade = .16f;
        var from = _shade;
        var to = entering ? 1 : 0;
        _maskFade.Start(entering ? 155 : 98, p =>
        {
            _shade = (float)(from + (to - from) * p);
            InvalidateVisual();
        });
    }

    public void ResetZoom()
    {
        FitWidth = false;
        Glide(null);
    }

    private float Footer => Bounds.Width < 565 ? 179 : Bounds.Width < 940 ? 149 : 114;
    private const float Header = 85;
    private float ReadingHeight => Math.Max(45, (float)Bounds.Height - Header - Footer);

    public void ToggleWidth()
    {
        if (!IsLongPage || IsDragging) return;
        if (FitWidth) { ResetZoom(); return; }
        FitWidth = true;
        Glide(ReadingView());
    }

    private Viewport ReadingView()
    {
        var width = (float)Bounds.Width;
        var fit = Fit().Scale;
        var scale = Math.Clamp((width - 64) / _source.Width, fit, Math.Max(18, fit));
        var travel = Math.Max(0, scale * _source.Height - ReadingHeight);
        return new((width - _source.Width * scale) / 2, Header - (float)(travel * _readingPosition), scale, scale);
    }

    public void Seek(double fraction)
    {
        if (!FitWidth || IsDragging || IsBlocked) return;
        _readingPosition = Math.Clamp(fraction, 0, 1);
        Glide(ReadingView(), 0);
    }

    public void Browse(Key key)
    {
        if (!IsLongPage || IsDragging) return;
        FitWidth = true;
        if (key is Key.Home or Key.End) _readingPosition = key == Key.Home ? 0 : 1;
        else { ScrollPage((key == Key.PageDown ? 1 : -1) * ReadingHeight * .88); return; }
        Glide(ReadingView());
    }

    private void ScrollPage(double distance)
    {
        var travel = Math.Max(1, ReadingView().Scale * _source.Height - ReadingHeight);
        _readingPosition = Math.Clamp(_readingPosition + distance / travel, 0, 1);
        Glide(ReadingView(), 99);
    }

    private float MinimumScale(float fit) => IsFrozen ? fit : Math.Min(fit, 1) * .6f;

    public void Zoom(double factor, Point? pivot = null)
    {
        if (IsDragging) return;
        FitWidth = false;
        var at = pivot ?? new Point(Bounds.Width / 2, Bounds.Height / 2);
        var fit = Fit();
        var scale = (float)Math.Clamp((_zoomTarget ?? View).Scale * factor, MinimumScale(fit.Scale), Math.Max(18, fit.Scale * 2));
        if (scale <= fit.Scale)
        {
            // A page that fits has no hidden edge to pan toward. Center it in the
            // actual editing area even when the wheel pivot was on the toolbar.
            var center = fit.ToView(Document.Image.Center);
            Glide(scale == fit.Scale ? null : fit.ZoomAt(center.X, center.Y, scale));
            return;
        }
        Glide(KeepVisible(View.ZoomAt((float)at.X, (float)at.Y, scale)));
    }

    private void StopZoom()
    {
        _zoom.Cancel();
        _zoomTarget = null;
    }

    private void Glide(Viewport? destination, int duration = 148)
    {
        var from = View;
        var to = destination ?? Fit();
        _zoomTarget = to;
        _zoom.Start(_motion == MotionChoice.Full && from != to ? duration : 0, p =>
        {
            float Between(float a, float b) => (float)(a + (b - a) * p);
            _viewport = p == 1 ? destination : new Viewport(Between(from.X, to.X), Between(from.Y, to.Y),
                Between(from.Scale, to.Scale), Between(from.ScaleY, to.ScaleY));
            if (p == 1) _zoomTarget = null;
            // Hit tests, sampling and the toolbar share the exact transform painted on this frame.
            InvalidateVisual();
            ViewChanged?.Invoke();
        });
    }

    private Viewport Fit()
    {
        var w = (float)Bounds.Width;
        var h = (float)Bounds.Height;
        if (IsFrozen) return Viewport.Display(w, h, Document.Image);
        // Reserve space for both tool rows even before the first ink selection. Changing brushes must
        // not make the image jump or obstruct the bottom pixels of a small reference image.
        var fit = Viewport.Fit(w, ReadingHeight, Document.Image, 12);
        return fit with { Y = fit.Y + Header };
    }

    private Viewport KeepVisible(Viewport viewport)
    {
        var w = _source.Width * viewport.Scale;
        var h = _source.Height * viewport.ScaleY;
        if (IsFrozen) return viewport with
        {
            X = Math.Clamp(viewport.X, Math.Min(0, (float)Bounds.Width - w), 0),
            Y = Math.Clamp(viewport.Y, Math.Min(0, (float)Bounds.Height - h), 0)
        };
        var inset = Math.Min(48, Math.Min(w, h) / 2);
        return viewport with
        {
            X = Math.Clamp(viewport.X, inset - w, Math.Max(0, (float)Bounds.Width - inset)),
            Y = Math.Clamp(viewport.Y, inset - h, Math.Max(0, (float)Bounds.Height - inset))
        };
    }

    public override void Render(DrawingContext context)
    {
        if (_isDisposed || Bounds.Width < 1 || Bounds.Height < 1) return;
        var hasLens = _hasHover && !IsBlocked && _settings.HasLens && (Tool == Tool.Picker ||
            _drag == Gesture.Select || _drag == Gesture.Adjust && _grip != Grip.Move || !Scene.Crop.HasArea);
        var hint = Scene.Crop.HasArea || _drag != Gesture.None || !_hasHover || WindowHint is not { } area || !area.Contains(_hover) ? default : area;
        var editingCrop = IsFrozen || Scene.Crop != Document.Image || _drag is Gesture.Select or Gesture.Adjust;
        context.Custom(new CanvasDraw(new Rect(Bounds.Size), Snapshot(), _tiles, View, Scene, Selected, hint, _hover,
            hasLens ? ColorAt(_hover) : null, _settings.HasCrosshair && _hasHover && (!Scene.Crop.HasArea || _drag == Gesture.Select),
            _settings.DimPercent, _settings.ColorFormat, IsFrozen, editingCrop, LiveColors, _settings.LensZoom,
            !IsBlocked && (Tool == Tool.Select || _drag is Gesture.Select or Gesture.Adjust) ? _guides : 0, _shade,
            Style.EffectiveRadius(Scene.Crop.Width, Scene.Crop.Height)));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (IsBlocked || IsDragging || _isDisposed) return;
        // A press during a zoom freezes the view at the frame the user actually saw.
        StopZoom();
        if (FitWidth)
        {
            _readingPosition = ReadingFraction;
            FitWidth = Math.Abs(View.Scale - ReadingView().Scale) < .0001f;
        }
        var point = e.GetCurrentPoint(this);
        var props = point.Properties;
        if (props.IsRightButtonPressed)
        {
            if (Tool != Tool.Select || Selected >= 0) SetTool(Tool.Select);
            else if (Scene.Crop.HasArea && IsFrozen) Select(default);
            else CancelRequested?.Invoke();
            e.Handled = true;
            return;
        }
        if (!props.IsLeftButtonPressed && !props.IsMiddleButtonPressed) return;
        Focus();
        _startPointer = point.Position;
        _startView = View;
        _anchor = _hover = Source(point.Position);
        var crop = Scene.Crop;
        var tolerance = 6 / View.Scale;
        e.Handled = true;
        var page = View.ToView(Document.Image);
        page.Inflate(6, 6);
        if (IsPanning || props.IsMiddleButtonPressed || !IsFrozen && !page.Contains((float)point.Position.X, (float)point.Position.Y))
            _drag = Gesture.Pan;
        else if (Tool == Tool.Picker)
        {
            ColorSampled?.Invoke(ColorAt(_anchor));
            return;
        }
        else if (Tool == Tool.Select && !e.KeyModifiers.HasFlag(KeyModifiers.Control) && (_grip = HandleAt(_anchor)) != Grip.None)
            _drag = Gesture.TransformMark;
        else if (!crop.HasArea || e.KeyModifiers.HasFlag(KeyModifiers.Control) || !crop.Contains(_anchor) && crop.Hit(_anchor, tolerance) == Grip.None)
        {
            _drag = Gesture.Select;
            Selected = -1;
        }
        else if (Tool == Tool.Select)
        {
            _grip = crop.Hit(_anchor, tolerance);
            Selected = e.KeyModifiers.HasFlag(KeyModifiers.Alt) ? -1 : Scene.SelectAt(_anchor, tolerance);
            if (e.ClickCount == 2 && Selected >= 0 && Scene.Marks[Selected].Tool == Tool.Text)
            {
                var mark = Scene.Marks[Selected];
                Ink = mark.Ink;
                TextRequested?.Invoke(mark.A, Selected);
                return;
            }
            if (e.ClickCount == 2 && _settings.IsDoubleClickCopy && _grip == Grip.Move && Selected < 0)
            {
                CopyRequested?.Invoke();
                return;
            }
            if (Selected >= 0 && (_grip == Grip.Move || Scene.Marks[Selected].Hit(_anchor, tolerance)))
            {
                _drag = Gesture.TransformMark;
                var hit = Scene.Marks[Selected];
                Ink = hit.Ink;
                // Line endpoints are directly draggable without an extra selection click.
                _grip = hit.IsLine ? MarkEditing.Hit(hit, _anchor, View) : Grip.None;
                if (_grip == Grip.None) _grip = Grip.Move;
            }
            else
            {
                _drag = !IsFrozen && crop == Document.Image && _grip == Grip.Move ? Gesture.Pan : Gesture.Adjust;
                Selected = -1;
            }
        }
        else if (Tool == Tool.Eraser)
        {
            Selected = Scene.Hit(_anchor, tolerance);
            DeleteSelected();
            return;
        }
        else if (Tool == Tool.Text)
        {
            TextRequested?.Invoke(_anchor, -1);
            return;
        }
        else
        {
            _drag = Gesture.Draw;
            _stroke.Clear();
            _stroke.Add(_anchor);
        }
        _pointer = e.Pointer;
        e.Pointer.Capture(this);
        UpdateCursor();
        UpdateGesture(point.Position, e.KeyModifiers);
        Notify();
    }

    private SKPoint Source(Point point) => Document.Image.Clamp(View.ToSource((float)point.X, (float)point.Y));

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_isDisposed || IsBlocked) return;
        var p = e.GetPosition(this);
        _hasHover = true;
        _hover = Source(p);
        if (IsDragging && _pointer == e.Pointer) UpdateGesture(p, e.KeyModifiers);
        else UpdateCursor();
        if (IsDragging || Selected >= 0 || Tool == Tool.Picker || !Scene.Crop.HasArea) InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hasHover = false;
        InvalidateVisual();
    }

    private void UpdateGesture(Point point, KeyModifiers modifiers)
    {
        if (_drag == Gesture.Pan)
        {
            if (FitWidth)
            {
                var destination = _startView.Y + point.Y - _startPointer.Y;
                _readingPosition = Math.Clamp((Header - destination) / Math.Max(1, _startView.Scale * _source.Height - ReadingHeight), 0, 1);
                _viewport = ReadingView();
                InvalidateVisual();
                ViewChanged?.Invoke();
                return;
            }
            _viewport = KeepVisible(_startView with { X = _startView.X + (float)(point.X - _startPointer.X), Y = _startView.Y + (float)(point.Y - _startPointer.Y) });
            InvalidateVisual();
            return;
        }
        var start = Document.Current;
        var end = Source(point);
        var delta = end - _anchor;
        if (modifiers.HasFlag(KeyModifiers.Shift) && _drag is Gesture.Select or Gesture.Draw && Tool is not (Tool.Pen or Tool.Marker))
            end = Document.Constrain(_drag == Gesture.Select ? Tool.Select : Tool, _anchor, end, Document.Image);
        switch (_drag)
        {
            case Gesture.Select:
                _preview = start with { Crop = Box.Between(_anchor, end).Intersect(Document.Image) };
                break;
            case Gesture.Adjust:
                _preview = start with { Crop = start.Crop.Change(_grip, (int)Math.Round(delta.X), (int)Math.Round(delta.Y), Document.Image) };
                break;
            case Gesture.TransformMark:
                var current = start.Marks[Selected];
                var next = MarkEditing.Change(current, _grip, delta, start.Crop, modifiers.HasFlag(KeyModifiers.Shift));
                _preview = next == current || !next.IsDrawable ? start : start with { Marks = start.Marks.SetItem(Selected, next) };
                break;
            case Gesture.Draw:
                end = start.Crop.Clamp(end);
                var isStroke = Tool is Tool.Pen or Tool.Marker;
                if (isStroke && _stroke.Count < 16_000 && SKPoint.Distance(_stroke[^1], end) * View.Scale >= 1.25) _stroke.Add(end);
                var text = Tool == Tool.Step ? start.NextStep(_settings.FirstStep).ToString() : "";
                var mark = new Mark(Tool, _anchor, end, Ink, text, isStroke ? [.. _stroke] : default);
                _preview = mark.IsDrawable ? start with { Marks = start.Marks.Add(mark) } : start;
                break;
        }
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!IsDragging || e.Pointer != _pointer) return;
        var point = e.GetPosition(this);
        UpdateGesture(point, e.KeyModifiers);
        var didSelect = _drag == Gesture.Select;
        if (didSelect && Math.Abs(point.X - _startPointer.X) < 2 && Math.Abs(point.Y - _startPointer.Y) < 2)
        {
            _preview = WindowHint is { } hint && hint.Contains(_anchor) ? Document.Current with { Crop = hint } : Document.Current;
            didSelect = _preview != Document.Current;
        }
        if (_preview is { Crop.HasArea: true } next && next != Document.Current)
        {
            Document.Commit(next);
            if (_drag == Gesture.TransformMark) Ink = next.Marks[Selected].Ink;
        }
        AbortGesture();
        UpdateCursor();
        Notify();
        if (didSelect && Scene.Crop.HasArea) SelectionCompleted?.Invoke();
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_pointer is null) return;
        _pointer = null;
        AbortGesture();
        Notify();
    }

    public void AbortGesture()
    {
        _drag = Gesture.None;
        _preview = null;
        _stroke.Clear();
        var p = _pointer;
        _pointer = null;
        if (p?.Captured == this) p.Capture(null);
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (IsBlocked || IsDragging) return;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) SizeStep?.Invoke(Math.Sign(e.Delta.Y));
        else if (FitWidth && e.KeyModifiers == KeyModifiers.None) ScrollPage(-e.Delta.Y * 72);
        else Zoom(Math.Pow(1.13, Math.Clamp(e.Delta.Y, -4, 4)), e.GetPosition(this));
        e.Handled = true;
    }

    private void UpdateCursor()
    {
        if (_drag == Gesture.Pan || IsPanning) { SetCursor(StandardCursorType.Hand); return; }
        if (Tool != Tool.Select) { SetCursor(Tool == Tool.Text ? StandardCursorType.Ibeam : StandardCursorType.Cross); return; }
        var grip = _drag == Gesture.TransformMark ? _grip : HandleAt(_hover);
        if (grip == Grip.None) grip = Scene.Crop.Hit(_hover, 6 / View.Scale);
        SetCursor(grip switch
        {
            Grip.Left or Grip.Right => StandardCursorType.SizeWestEast,
            Grip.Top or Grip.Bottom => StandardCursorType.SizeNorthSouth,
            Grip.Left | Grip.Top or Grip.Right | Grip.Bottom => StandardCursorType.TopLeftCorner,
            Grip.Right | Grip.Top or Grip.Left | Grip.Bottom => StandardCursorType.TopRightCorner,
            Grip.Move => StandardCursorType.SizeAll,
            Grip.Start or Grip.End => StandardCursorType.Hand,
            _ => StandardCursorType.Cross
        });
    }

    private void SetCursor(StandardCursorType value)
    {
        if (_cursor == value) return;
        _cursor = value;
        Cursor = new Cursor(value);
    }

    private void Notify()
    {
        InvalidateVisual();
        Changed?.Invoke();
    }

    public void Dispose()
    {
        if (_isDisposed) return;
        _isDisposed = true;
        _kit.Main.Solid.PropertyChanged -= ThemeChanged;
        _kit.Paper.PropertyChanged -= ThemeChanged;
        _kit.Ink.PropertyChanged -= ThemeChanged;
        StopZoom();
        _guideFade.Cancel();
        _maskFade.Cancel();
        AbortGesture();
        _tiles?.Dispose();
        _source.Dispose();
    }

    private enum Gesture { None, Select, Adjust, TransformMark, Draw, Pan }
}
