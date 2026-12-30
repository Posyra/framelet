using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Avalonia.Media.Imaging;
using Everywhere.Interop;
using Everywhere.Modding.Testing;
using Microsoft.Extensions.DependencyInjection;
using Posyra.Framelet.Core;
using Posyra.Framelet.Services;
using Posyra.Framelet.Views;
using SkiaSharp;
using static Posyra.Framelet.Proof.PickerChecks;

namespace Posyra.Framelet.Proof;

internal static class LongEditorChecks
{
    public static async Task ReaderAsync(IModTestContext host, string output, SKBitmap page, FrameletSettings settings, string suffix, Action<bool, string> check)
    {
        var editor = new EditorWindow(page.Copy(), settings, () => new(Guid.Empty, "Studio"), (_, _, _) => Task.FromResult(false))
        {
            Width = 912, Height = 678, WindowDecorations = WindowDecorations.None
        };
        var first = new Scene(new(0, 0, page.Width, 311), []);
        editor.RestoreScroll(new(first, FrameStyle.ForCapture(settings)), 0);
        editor.Show();
        try
        {
            await SettleAsync(host, editor);
            var canvas = Find<PixelCanvas>(editor, "Canvas");
            var surface = Find<Panel>(editor, "Editor");
            await Task.Delay(230);
            var initial = canvas.View;
            KeyPress(editor, Key.W);
            await AppearanceChecks.UntilAsync(host, () => !canvas.IsZooming);
            canvas.Seek(.52);
            await Task.Delay(180);
            await SettleAsync(host, editor);
            var rail = Find<PageRail>(editor, "PageRail");
            check(canvas.FitWidth && rail.IsEffectivelyVisible && Math.Abs(rail.Value - .52) < .001 && canvas.View.Scale > initial.Scale,
                "a captured page opens the width navigator with W and reaches the requested reading position");
            Renders.Save(surface, output, "scroll-reader" + suffix);
            KeyPress(editor, Key.W);
            await AppearanceChecks.UntilAsync(host, () => !canvas.IsZooming);
            check(!canvas.FitWidth && canvas.View == initial, "W returns from width mode to the full page");
        }
        finally { editor.Close(); }
    }

    public static async Task RunAsync(IModTestContext host, string output, Action<bool, string> check)
    {
        var folder = Path.Combine(host.DataDirectory, "long-page-save");
        var settings = new FrameletSettings { SaveDirectory = folder, FilePattern = "{width}x{height}", Format = SaveFormat.Webp, Motion = MotionChoice.Off };
        const int width = 276, height = 35121;
        var pixels = CaptureSurface.Create(width, height);
        pixels.Erase(SKColors.Aquamarine);
        pixels.Erase(SKColors.Navy, new(0, height - 56, width, height));
        pixels.SetImmutable();
        var style = FrameStyle.ForCapture(settings);
        var size = style.Size(width, height);
        var margin = (size.Width - width) / 2;
        Clip? copied = null, remembered = null;
        string? saved = null;
        var canceled = false;
        var editor = new EditorWindow(pixels, settings, () => new(Guid.Empty, "Image test"), async (_, result, token) =>
        {
            if (result.Action == EditorAction.Save && result.Export is { } page)
            {
                if (!canceled)
                {
                    try
                    {
                        await Task.Run(() => page.WritePng(Stream.Null, token), token);
                        await Task.Delay(Timeout.Infinite, token);
                    }
                    finally { canceled = true; }
                }
                var export = new SaveImage(page, settings.HistoryMegabytes * 1024L * 1024L);
                saved = await Files.QuickSaveAsync(export, settings, token);
                remembered = export.Recent;
            }
            if (result.Action == EditorAction.Copy) copied = result.Image;
            return false;
        });
        var crop = new Box(0, 0, width, 400);
        editor.RestoreScroll(new(new(crop, [new Mark(Tool.Cover, new(50, 90), new(180, 190), default)]), style), 0);
        editor.Show();
        try
        {
            await SettleAsync(host, editor);
            var canvas = Find<PixelCanvas>(editor, "Canvas");
            check(canvas.Document.Image == new Box(0, 0, width, height) && canvas.Scene.Marks.Length == 1,
                "a 35121-row assembly keeps original dimensions and annotations in the editor");
            check(canvas.FitWidth, "an exceptionally thin page opens in width mode instead of a four-pixel-wide overview");
            KeyPress(editor, Key.D0);
            await SettleAsync(host, editor);
            var scene = canvas.Scene;
            var fit = canvas.View;
            var surface = Find<Panel>(editor, "Editor");
            Click(editor, Find<Button>(editor, "FitWidth"));
            await SettleAsync(host, editor);
            var rail = Find<PageRail>(editor, "PageRail");
            check(canvas.FitWidth && canvas.View.Y >= 66 && canvas.View.Scale > fit.Scale && rail.IsEffectivelyVisible &&
                Math.Abs(canvas.View.ToView(canvas.Document.Image).Width - canvas.Bounds.Width + 64) < 1,
                "fit-width reserves the reader rail and header without covering row zero");
            var begin = canvas.View;
            KeyPress(editor, Key.PageDown);
            check(canvas.View.Y < begin.Y - 120 && rail.Value > 0, "page down scrolls the viewport, not the content");
            KeyPress(editor, Key.End);
            await SettleAsync(host, editor);
            var imageBottom = canvas.View.ToView(canvas.Document.Image).Bottom;
            check(Math.Abs(rail.Value - 1) < .001 && imageBottom < canvas.Bounds.Height - 80 && imageBottom > canvas.Bounds.Height - 200,
                "End parks the very last source row above the editing controls");
            using (var frame = new RenderTargetBitmap(PixelSize.FromSize(canvas.Bounds.Size, 1), new(96, 96)))
            {
                frame.Render(canvas);
                using var visual = Pixels.FromAvalonia(frame);
                check(visual.GetPixel(visual.Width / 2, (int)imageBottom - 4) == SKColors.Navy && visual.GetPixel(7, 90).Alpha == 0,
                    "a source row beyond 32768 draws in the tiled viewport with a clear desk");
            }
            var start = rail.TranslatePoint(new Point(9, rail.Bounds.Height - 15), surface) ?? throw new InvalidOperationException();
            CanvasChecks.Drag(editor, start, start - new Point(0, rail.Bounds.Height / 2));
            check(rail.Value is > .3 and < .7 && Math.Abs(canvas.ReadingFraction - rail.Value) < .001,
                $"the native thumb scrubs back through the full page ({rail.Value:0.000})");
            KeyPress(editor, Key.Home);
            editor.MouseWheel(new Point(213, 148), new Vector(0, -1));
            check(Math.Abs(canvas.View.Y - (begin.Y - 72)) < .01 && canvas.View.Scale == begin.Scale,
                "the wheel reads vertically in width mode and does not change drawing scale");
            KeyPress(editor, Key.D0);
            check(canvas.View == fit && !rail.IsVisible && canvas.Scene == scene,
                "reset returns to the same overview and preserves editable marks");
            Renders.Save(surface, output, "long-window");
            Click(editor, Find<Button>(editor, "Style"));
            await editor.Pending.WaitAsync(TimeSpan.FromSeconds(10));
            await SettleAsync(host, editor);
            var apply = Find<Button>(editor, "ApplyFrame");
            check(apply.IsEffectivelyEnabled, "frame controls accept a page taller than 32768 with margin and shadow");
            Click(editor, apply);
            await SettleAsync(host, editor);
            Click(editor, Find<Button>(editor, "Save"));
            await AppearanceChecks.UntilAsync(host, () => editor.GetVisualDescendants().OfType<TextBlock>()
                .Any(t => Avalonia.Automation.AutomationProperties.GetAutomationId(t) == "Framelet.PageWorkLabel" && t.IsEffectivelyVisible), 6000);
            await SettleAsync(host, editor);
            Renders.Save(surface, output, "long-progress");
            KeyPress(editor, Key.Escape);
            await editor.Pending.WaitAsync(TimeSpan.FromSeconds(5));
            check(canceled && saved is null && editor.IsVisible && !canvas.IsBlocked && canvas.Scene == scene &&
                Find<Button>(editor, "Save").IsEffectivelyEnabled, "canceling a long export preserves every mark, the viewport and the ability to save again");
            Click(editor, Find<Button>(editor, "Save"));
            await editor.Pending.WaitAsync(TimeSpan.FromSeconds(10));
            check(saved is not null && Path.GetFileName(saved) == $"{size.Width}x{size.Height}.png", "quick save chooses full-size PNG when the configured codec cannot represent the page");
            var data = await File.ReadAllBytesAsync(saved ?? throw new InvalidOperationException("No output"));
            check(remembered is { PagePreview: not null, Thumbnail: not null } && remembered.Png!.AsSpan().SequenceEqual(data),
                "a full streamed save within the history budget keeps the exact finished PNG and its two previews");
            using var decoded = PagePng.Open(data, size);
            await using (var savedFile = File.OpenRead(saved))
            using (var fromDisk = await Files.OpenAsync(savedFile, default))
                check(fromDisk.GetPixelSpan().SequenceEqual(decoded.GetPixelSpan()), "explicit file-open restores a full long PNG without the external clipboard limit");
            var damaged = (byte[])data.Clone();
            damaged[50] ^= 4;
            try { using var invalid = PagePng.Open(damaged, size); check(false, "corrupt PNG block"); }
            catch (InvalidDataException) { check(true, "reopening a corrupted data chunk fails before publishing any pixels"); }
            try { using var shortFile = PagePng.Open(data[..^4], size); check(false, "truncated PNG end"); }
            catch (EndOfStreamException) { check(true, "a truncated PNG trailer cannot become a complete page"); }
            check(decoded.GetPixel(0, 0).Alpha == 0 && decoded.GetPixel(margin + 103, margin + 107) == new SKColor(19, 27, 36) &&
                decoded.GetPixel(size.Width / 2, height + margin - 1) == SKColors.Navy && decoded.GetPixel(size.Width / 2, height + margin + 1).Alpha > 0,
                "the streamed file contains the redaction, last colored line, transparent corner, and shadow");
            using var stream = new MemoryStream(data);
            using var codec = SKCodec.Create(stream);
            check(codec is not null && codec.Info.Width == size.Width && codec.Info.Height == size.Height,
                "an independent PNG decoder accepts the exact saved dimensions");
            Click(editor, Find<Button>(editor, "Copy"));
            await editor.Pending.WaitAsync(TimeSpan.FromSeconds(10));
            var clip = copied ?? throw new InvalidOperationException("No page on Copy");
            check(clip.Png!.AsSpan().SequenceEqual(data) && clip.PagePreview is not null, "copy uses the same complete PNG as save plus a bounded preview");
            using (var preview = PagePng.Open(data, size, previewOnly: true))
            using (var original = clip.OpenDisplay(22))
                check(preview.Info.Size == original.Info.Size && preview.GetPixelSpan().SequenceEqual(original.GetPixelSpan()),
                    "a streaming favorite preview matches all pixels of the editor preview, including transparency and band edges");
            using var restored = clip.Open(22);
            check(restored.GetPixelSpan().SequenceEqual(decoded.GetPixelSpan()), "opening a captured page for editing does not use the input size budget");
            var clipboard = editor.Clipboard ?? throw new InvalidOperationException();
            await using var shelf = new ClipboardShelf(clipboard, settings, host.DataDirectory, () => null, () => false);
            var write = await shelf.WriteAsync(clip, default);
            check(await shelf.MatchesAsync(write, default) && (await shelf.LatestAsync(default))?.Id == clip.Id,
                "isolated clipboard readback and latest-item pinning retain the native full PNG");
            using var board = new PinBoard(settings, host.Services.GetRequiredService<IWindowHelper>());
            var pin = await board.AddAsync(clip, default);
            await SettleAsync(host, pin);
            check(pin.DisplayPixels < 5_000_000 && pin.Picture.Height == size.Height && (await pin.GetImageAsync(default)).Png == clip.Png,
                "a lightweight pin retains the original for copy, re-edit and save");
            KeyPress(pin, Key.D2);
            var rotated = await pin.GetImageAsync(default);
            using (var horizontal = new MemoryStream(rotated.Png!, false))
            using (var fromFile = await Files.OpenAsync(horizontal, default))
            using (var upright = Pixels.Transform(fromFile, 3, false, false))
                check(rotated.Width == size.Height && rotated.Height == size.Width && upright.GetPixelSpan().SequenceEqual(decoded.GetPixelSpan()),
                    "a pinned page rotates, exports and reopens in landscape with the same redacted pixels from first to last");
            board.CloseAll();
            await ArchiveAsync(folder, remembered ?? throw new InvalidOperationException("Missing saved page"), check);
            using var reduced = Pixels.Decode(AskEverywhere.Prepare(clip, 1536));
            check(reduced.Height == 1536 && reduced.Width >= 1, "a long page reaches the configured assistant image size without a second full decode");
            Click(editor, Find<Button>(editor, "Ask"));
            await SettleAsync(host, editor);
            Click(editor, Find<Button>(editor, "QuickAsk.Custom"));
            await editor.Pending.WaitAsync(TimeSpan.FromSeconds(10));
            await SettleAsync(host, editor);
            check(Find<Image>(editor, "QuestionPreview").Source is Bitmap { PixelSize.Height: 1600 }, "Custom renders the entire marked page as a bounded preview");
            KeyPress(editor, Key.Escape);
        }
        finally { editor.Close(); }
    }

    private static async Task ArchiveAsync(string folder, Clip page, Action<bool, string> check)
    {
        // Reproduce the pre-streaming history format, including its arbitrary row filters.
        using var previous = PixelChecks.Pattern(27, 17401);
        var bytes = Pixels.Encode(previous);
        var legacy = new Clip
        {
            Time = DateTimeOffset.Now.AddMinutes(-1), Kind = ClipKind.Image,
            Width = previous.Width, Height = previous.Height, Png = bytes,
            Id = "i" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))
        };
        var settings = new FrameletSettings { CanPersistHistory = true };
        await using (var store = new RecentImages(folder, settings))
        {
            await store.LoadAsync(default);
            store.History.Remember(legacy);
            store.History.Remember(page);
        }
        await using var reloaded = new RecentImages(folder, settings);
        await reloaded.LoadAsync(default);
        check(!reloaded.HasStorageError && reloaded.History.Items.Count == 2 && reloaded.History.Items[0].Id == page.Id,
            "opt-in history restores both legacy and streamed pages without losing original dimensions");
        using var restored = reloaded.History.Items.Single(x => x.Width == previous.Width).Open(22);
        check(restored.GetPixelSpan().SequenceEqual(previous.GetPixelSpan()), "an older tall PNG is still readable after a history upgrade");
    }
}
