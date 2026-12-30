using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Everywhere.I18N;
using Everywhere.Modding.Testing;
using Everywhere.Interop;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Posyra.Framelet.Core;
using Posyra.Framelet.Services;
using Posyra.Framelet.Ui;
using Posyra.Framelet.Views;
using SkiaSharp;
using static Posyra.Framelet.Proof.PickerChecks;

namespace Posyra.Framelet.Proof;

/// <summary>Opt-in synthetic walkthrough of real controls. The recorder adds a pointer indicator, dimming and window shadows.</summary>
internal sealed class Walkthrough(IModTestContext host, Stream output, string folder, Action<bool, string> check)
{
    private const int Width = 1280, Height = 720;
    private Point? _pointer;
    private int _frame;
    private int _tap = -20;

    public static async Task RecordAsync(IModTestContext host, string folder, Action<bool, string> check)
    {
        var previous = LocaleManager.CurrentLocale;
        try
        {
            LocaleManager.CurrentLocale = LocaleName.ZhHans;
            using var file = File.Create(Path.Combine(folder, "walkthrough.bgra"));
            await new Walkthrough(host, file, folder, check).FilmAsync();
        }
        finally { LocaleManager.CurrentLocale = previous; }
    }

    private async Task FilmAsync()
    {
        var source = await File.ReadAllBytesAsync("tests/fixtures/coast.png");
        var settings = new FrameletSettings { Theme = ThemeChoice.Light, HasNotifications = false, Motion = MotionChoice.Full, ClipboardMinutes = 0 };
        var log = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Framelet.Walkthrough");
        await using var session = new FrameletSession(host.Services, settings, host.DataDirectory, default, log);
        session.Start();
        using var page = new Hub(HostChecks.Id, session, () => { });
        using var coast = Pixels.Decode(source);
        using var photo = SKImage.FromBitmap(coast);
        using var tram = Renderer.Flatten(photo, new(new Box(150, 200, 750, 510), []));
        using var sea = Renderer.Flatten(photo, new(new Box(650, 90, 945, 685), []));
        using var swatch = Clip.Plain("#7EDBC5").Open(25);
        foreach (var image in new[] { sea, swatch, tram, coast }) session.Recent.History.Remember(Clip.Picture(image));
        var home = new Window { Content = page, Width = Width, Height = Height, WindowDecorations = WindowDecorations.None };
        home.Show();
        try
        {
            await Sequence(page, 36);
            _pointer = new Point(960, 346);
            await MoveAsync(page, home, Center(Find<Button>(page, "Launch.Ask"), home), 19);
            await Sequence(page, 12);
            await MoveAsync(page, home, Center(Find<Button>(page, "Launch.Capture"), home), 18);
            await Sequence(page, 12);
            _tap = _frame;
            var first = new AssistantLabel(Guid.NewGuid(), "Studio Vision");
            var second = new AssistantLabel(Guid.NewGuid(), "Mochi Vision");
            var editor = new EditorWindow(Pixels.Decode(source), settings, () => first with { Choices = () => [first, second] }, (_, _, _) =>
                throw new InvalidOperationException("A walkthrough must never send, save or publish."), new PixelRect(0, 0, Width, Height), isNewCapture: true);
            editor.Show();
            try
            {
                var surface = Find<Panel>(editor, "Editor");
                await MoveAsync(surface, editor, new Point(150, 110), 24);
                await DragAsync(surface, editor, new Point(1105, 574), 33);
                await Sequence(surface, 19);
                await PressAsync(surface, editor, "Tool.Rectangle");
                await MoveAsync(surface, editor, new Point(222, 190), 18);
                await DragAsync(surface, editor, new Point(640, 548), 23);
                await PressAsync(surface, editor, "Tool.Arrow");
                await MoveAsync(surface, editor, new Point(804, 197), 16);
                await DragAsync(surface, editor, new Point(696, 309), 19);
                await Sequence(surface, 12);
                check(Find<PixelCanvas>(editor, "Canvas").Scene.Marks is [{ Tool: Tool.Rectangle }, { Tool: Tool.Arrow }],
                    "walkthrough created the rectangle and arrow using pointer input");
                await PressAsync(surface, editor, "Tool.Select");
                await MoveAsync(surface, editor, new Point(750, 253), 14);
                await DragAsync(surface, editor, new Point(750, 253), 2);
                await MoveAsync(surface, editor, new Point(696, 309), 11);
                await DragAsync(surface, editor, new Point(642, 287), 18);
                var canvas = Find<PixelCanvas>(editor, "Canvas");
                check(canvas.Selected == 1 && Math.Abs(canvas.View.ToView(canvas.Scene.Marks[1].B).X - 642) < 2,
                    "walkthrough redirected the arrow using a real endpoint grip");
                await Sequence(surface, 11);
                await PressAsync(surface, editor, "Style");
                await editor.Pending;
                await Sequence(surface, 24);
                var shadow = Find<Slider>(editor, "FrameShadow");
                var margin = Find<Slider>(editor, "FramePadding");
                check(shadow.Value == 32 && margin.Value > 0 && Find<Button>(editor, "AutoPadding").Tag is Tone.Accent,
                    "walkthrough shows the automatic margin and transparent shadow");
                await PressAsync(surface, editor, "Original");
                await Sequence(surface, 15);
                await PressAsync(surface, editor, "Original");
                await Sequence(surface, 15);
                await PressAsync(surface, editor, "ApplyFrame");
                await Sequence(surface, 10);
                await PressAsync(surface, editor, "Ask");
                await Sequence(surface, 14);
                await MoveAsync(surface, editor, Center(Find<Button>(editor, "QuickAsk.Translate"), editor), 12);
                await Sequence(surface, 15);
                check(QuickAskChecks.IsOpen(editor) && editor.Topmost, "walkthrough shows quick actions before opening the prompt");
                await PressAsync(surface, editor, "QuickAsk.Custom");
                await editor.Pending;
                await Sequence(surface, 20);
                var question = Find<TextBox>(editor, "Question");
                check(string.IsNullOrEmpty(question.Text), "walkthrough opens a blank custom prompt");
                await PressAsync(surface, editor, "ChooseAssistant");
                await Sequence(surface, 18);
                Find<TextBox>(editor, "AssistantSearch").Text = "Mochi";
                await Sequence(surface, 8);
                await PressAsync(surface, editor, "AssistantChoice.0");
                await Sequence(surface, 15);
                check(Find<TextBlock>(editor, "AssistantName").Text == "Mochi Vision", "walkthrough changed only the per-image assistant");
                _pointer = null;
                foreach (var character in "裁成竖版海报时，怎样保留电车和远处的海岸线？")
                {
                    question.Text += character;
                    question.CaretIndex = question.Text.Length;
                    await Sequence(surface, 2);
                }
                await Sequence(surface, 35);
                check(question.IsFocused && !editor.Topmost, "walkthrough question is focused on the input layer");
            }
            finally { editor.Close(); }
            var history = session.Clipboard.History;
            foreach (var item in new[] { Clip.Plain("带上三脚架和备用电池"), Clip.Plain("#F2B7D5"), Clip.Picture(sea),
                Clip.Plain("海岸路线 · 第二站"), Clip.Plain("#7EDBC5"), Clip.Picture(coast), Clip.Plain("海岸电车 · 拍摄清单") }) history.Remember(item);
            var picker = new ClipboardPicker(session.Clipboard, settings, ClipAction.Paste);
            using var background = Snapshot(page);
            picker.Show();
            try
            {
                var popup = Find<Border>(picker, "ClipboardChooser");
                await Sequence(popup, 24, background: background);
                KeyPress(picker, Key.Down);
                await Sequence(popup, 15, background: background);
                KeyPress(picker, Key.F4);
                await Sequence(popup, 33, background: background);
                KeyPress(picker, Key.Down);
                await Sequence(popup, 22, background: background);
                KeyPress(picker, Key.Escape);
                await Sequence(popup, 12, background: background);
                picker.ShowMode(ClipAction.Pin);
                await Sequence(popup, 15, background: background);
                KeyPress(picker, Key.E, KeyModifiers.Meta);
                await Sequence(popup, 29, background: background);
                check(picker.IsVisible && !picker.Completion.IsCompleted, "walkthrough browsed history without choosing or writing the clipboard");
            }
            finally { picker.Close(); }
            var pin = await session.Board.AddAsync(Clip.Picture(tram), default);
            try
            {
                var surface = Find<Border>(pin, "PinSurface");
                pin.MouseMove(new Point(58, 100));
                await Sequence(surface, 19, background: background);
                Click(pin, Find<Button>(pin, "PinMore"));
                await Sequence(surface, 35, background: background);
                var opacity = Find<Slider>(pin, "Opacity");
                await Sequence(surface, 24, t => opacity.Value = 100 - 62 * Math.Sin(t * Math.PI), background);
                check(pin.ImageOpacity > .99 && pin.GetVisualDescendants().OfType<Slider>().Any(s => s.IsEffectivelyVisible),
                    "the live pin menu stays visible while picture opacity changes");
                KeyPress(pin, Key.Escape);
                await Sequence(surface, 13, background: background);
                KeyPress(pin, Key.M);
                await Sequence(surface, 20, background: background);
                check(pin.IsThumbnail && pin.Width <= 157, "walkthrough shows a native thumbnail");
                KeyPress(pin, Key.M);
                await Sequence(surface, 21, background: background);
                check(!pin.IsThumbnail && pin.Width > 300, "walkthrough restores the reference");
            }
            finally { pin.Close(); }
            // Advance only through the generated illustration, never the physical display.
            const int paneWidth = 456, paneHeight = 311;
            SKBitmap Pane(int top) => Renderer.Flatten(photo, new(new(498, top, paneWidth, paneHeight), []));
            var region = new Region(new(0, 0, Width, Height), new(0, 0, Width, Height), new(218, 120, paneWidth, paneHeight));
            var offset = 0;
            settings.ScrollInterval = 160;
            var scroll = new ScrollWindow(Pane(0), region, settings, host.Services.GetRequiredService<IWindowHelper>(),
                _ => Task.FromResult(Pane(offset)), 1, default);
            scroll.Show();
            try
            {
                var bar = Find<Border>(scroll, "ScrollStatus");
                var live = Find<ScrollPreview>(scroll, "ScrollPreview");
                await Sequence(bar, 16, background: background);
                int[] advances = [127, 267, 422, 525, 630];
                for (var index = 0; index < advances.Length; index++)
                {
                    offset = advances[index];
                    await Sequence(bar, 15, background: background);
                    await AppearanceChecks.UntilAsync(host, () => live.Pages == index + 2);
                }
                check(live.DetailSize.Width == 432, "walkthrough shows a sharp advancing edge beside the page thumbnail");
                Click(scroll, Find<Button>(scroll, "PauseScroll"));
                await Sequence(bar, 13, background: background);
                Click(scroll, Find<Button>(scroll, "ToggleScrollPreview"));
                await Sequence(bar, 24, background: background);
                Click(scroll, Find<Button>(scroll, "ToggleScrollPreview"));
                await Sequence(bar, 17, background: background);
                Click(scroll, Find<Button>(scroll, "ReviewScroll"));
                await Sequence(bar, 23, background: background);
                var slider = Find<Slider>(scroll, "ScrollDistance");
                var distance = advances[^1] - advances[^2];
                await Sequence(bar, 27, t => slider.Value = distance + Math.Round(16 * Math.Sin(t * Math.PI)), background);
                await Sequence(bar, 13, background: background);
                Click(scroll, Find<Button>(scroll, "AcceptSeam"));
                await Sequence(bar, 17, background: background);
                scroll.Stop(true);
                using var joined = await scroll.Completion;
                using var expected = Renderer.Flatten(photo, new(new(498, 0, paneWidth, photo.Height), []));
                check(joined is not null && joined.GetPixelSpan().SequenceEqual(expected.GetPixelSpan()),
                    "the walkthrough adjusts a seam and returns every pixel of the full illustration");
                _pointer = null;
                var reader = new EditorWindow(joined!.Copy(), settings, () => first, (_, _, _) =>
                    throw new InvalidOperationException("A walkthrough must never send, save or publish."))
                {
                    Width = Width, Height = Height, WindowDecorations = WindowDecorations.None
                };
                reader.RestoreScroll(new(new(new(0, 0, paneWidth, paneHeight), []), FrameStyle.ForCapture(settings)), 0);
                reader.Show();
                try
                {
                    var stage = Find<Panel>(reader, "Editor");
                    var canvas = Find<PixelCanvas>(reader, "Canvas");
                    await Sequence(stage, 20);
                    var original = canvas.View;
                    await PressAsync(stage, reader, "FitWidth");
                    await Sequence(stage, 10);
                    var rail = Find<PageRail>(reader, "PageRail");
                    var thumb = rail.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.Thumb>().Single();
                    var position = Center(thumb, reader);
                    await MoveAsync(stage, reader, position, 10);
                    await DragAsync(stage, reader, position + new Point(0, .97 * (rail.Bounds.Height - thumb.Bounds.Height)), 60);
                    check(canvas.FitWidth && canvas.ReadingFraction > .91, "walkthrough drags the native reading rail down the joined page");
                    await PressAsync(stage, reader, "ResetZoom");
                    _pointer = null;
                    await Sequence(stage, 18);
                    check(!canvas.FitWidth && canvas.View == original && canvas.Scene.Crop == canvas.Document.Image,
                        "walkthrough restores the complete page without changing the crop");
                }
                finally { reader.Close(); }
            }
            finally { if (scroll.IsVisible) scroll.Close(); }
            await Sequence(page, 22);
            Console.WriteLine($"Rendered {_frame} frames at {Width} x {Height}, BGRA 30 fps.");
        }
        finally { home.Close(); }
    }

    private static Point Center(Control child, Window root) => child.TranslatePoint(new Point(child.Bounds.Width / 2, child.Bounds.Height / 2), root)
        ?? throw new InvalidOperationException("Detached control.");

    private async Task PressAsync(Control surface, Window window, string id)
    {
        window.UpdateLayout();
        var button = Find<Button>(window, id);
        await MoveAsync(surface, window, Center(button, window), 16);
        var target = Center(button, window);
        _pointer = target;
        window.MouseDown(target, MouseButton.Left);
        _tap = _frame;
        await Sequence(surface, 3);
        window.MouseUp(target, MouseButton.Left);
        await host.DrainUIAsync();
    }

    private async Task DragAsync(Control surface, Window window, Point end, int count)
    {
        window.MouseDown(_pointer!.Value, MouseButton.Left);
        _tap = _frame;
        await MoveAsync(surface, window, end, count, true);
        window.MouseUp(end, MouseButton.Left);
        await host.DrainUIAsync();
        await Sequence(surface, 9);
    }

    private Task MoveAsync(Control surface, Window window, Point end, int count, bool dragging = false)
    {
        var start = _pointer ?? end;
        return Sequence(surface, count, t =>
        {
            var eased = .5 - .5 * Math.Cos(Math.PI * t);
            _pointer = start + (end - start) * eased;
            window.MouseMove(_pointer.Value, dragging ? RawInputModifiers.LeftMouseButton : default);
        });
    }

    private static SKBitmap Snapshot(Control control)
    {
        using var render = new RenderTargetBitmap(PixelSize.FromSize(control.Bounds.Size, 1), new Vector(96, 96));
        render.Render(control);
        return Pixels.FromAvalonia(render);
    }

    private async Task Sequence(Control surface, int count, Action<double>? change = null, SKBitmap? background = null)
    {
        using var frame = Pixels.New(Width, Height);
        using var canvas = new SKCanvas(frame);
        using var paint = new SKPaint { IsAntialias = true };
        for (var index = 0; index < count; index++)
        {
            var started = Stopwatch.GetTimestamp();
            change?.Invoke((index + 1d) / count);
            await host.DrainUIAsync();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            surface.UpdateLayout();
            using var bitmap = Snapshot(surface);
            canvas.Clear(new SKColor(235, 244, 249));
            if (background is not null)
            {
                canvas.DrawBitmap(background, 0, 0, Pixels.Sharp);
                canvas.DrawColor(new SKColor(20, 37, 60, 105), SKBlendMode.SrcOver);
                using var shadow = new SKPaint { Color = new SKColor(12, 29, 48, 115), IsAntialias = true };
                using var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 16);
                shadow.MaskFilter = blur;
                canvas.DrawRoundRect(SKRect.Create((Width - bitmap.Width) / 2f + 1, (Height - bitmap.Height) / 2f + 10,
                    bitmap.Width - 2, bitmap.Height - 3), 16, 16, shadow);
            }
            canvas.DrawBitmap(bitmap, (Width - bitmap.Width) / 2f, (Height - bitmap.Height) / 2f, Pixels.Sharp);
            if (_pointer is { } at) DrawPointer(canvas, paint, (float)at.X, (float)at.Y, _frame - _tap);
            canvas.Flush();
            output.Write(frame.GetPixelSpan());
            if (_frame % 60 == 0) File.WriteAllBytes(Path.Combine(folder, $"frame-{_frame:000}.png"), Pixels.Encode(frame));
            _frame++;
            var remaining = 33 - (int)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            if (remaining > 0) await Task.Delay(remaining);
        }
    }

    private static void DrawPointer(SKCanvas canvas, SKPaint paint, float x, float y, int age)
    {
        using var save = new SKAutoCanvasRestore(canvas);
        canvas.Translate(x, y);
        if (age is >= 0 and <= 11)
        {
            paint.Color = new SKColor(68, 216, 187, (byte)(190 - age * 16));
            paint.Style = SKPaintStyle.Stroke;
            paint.StrokeWidth = 2.6f;
            canvas.DrawCircle(0, 0, 7 + age * 1.8f, paint);
        }
        using var builder = new SKPathBuilder();
        builder.MoveTo(0, 0); builder.LineTo(1, 19); builder.LineTo(6, 14); builder.LineTo(10, 22);
        builder.LineTo(14, 20); builder.LineTo(10, 12); builder.LineTo(17, 11); builder.Close();
        using var cursor = builder.Detach();
        paint.Color = SKColors.White;
        paint.Style = SKPaintStyle.Stroke;
        paint.StrokeJoin = SKStrokeJoin.Round;
        paint.StrokeWidth = 3.5f;
        canvas.DrawPath(cursor, paint);
        paint.Style = SKPaintStyle.Fill;
        paint.Color = new SKColor(20, 35, 54);
        canvas.DrawPath(cursor, paint);
    }
}
