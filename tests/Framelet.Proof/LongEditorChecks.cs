using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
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
        Clip? copied = null;
        string? saved = null;
        var editor = new EditorWindow(pixels, settings, () => new(Guid.Empty, "Image test"), async (_, result, token) =>
        {
            if (result.Action == EditorAction.Save && result.Export is { } page) saved = await Files.QuickSaveAsync(page, settings, token);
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
            Click(editor, Find<Button>(editor, "Style"));
            await editor.Pending.WaitAsync(TimeSpan.FromSeconds(10));
            await SettleAsync(host, editor);
            var apply = Find<Button>(editor, "ApplyFrame");
            check(apply.IsEffectivelyEnabled, "frame controls accept a page taller than 32768 with margin and shadow");
            Click(editor, apply);
            await SettleAsync(host, editor);
            Click(editor, Find<Button>(editor, "Save"));
            await editor.Pending.WaitAsync(TimeSpan.FromSeconds(10));
            check(saved is not null && Path.GetFileName(saved) == $"{size.Width}x{size.Height}.png", "quick save chooses full-size PNG when the configured codec cannot represent the page");
            var data = await File.ReadAllBytesAsync(saved ?? throw new InvalidOperationException("No output"));
            using var decoded = PagePng.Open(data, size);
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
            using var restored = clip.Open(22);
            check(restored.GetPixelSpan().SequenceEqual(decoded.GetPixelSpan()), "opening a captured page for editing does not use the input size budget");
            var clipboard = editor.Clipboard ?? throw new InvalidOperationException();
            await using var shelf = new ClipboardShelf(clipboard, settings, () => null, () => false);
            var write = await shelf.WriteAsync(clip, default);
            check(await shelf.MatchesAsync(write, default) && (await shelf.LatestAsync(default))?.Id == clip.Id,
                "isolated clipboard readback and latest-item pinning retain the native full PNG");
            using var board = new PinBoard(settings, host.Services.GetRequiredService<IWindowHelper>());
            var pin = await board.AddAsync(clip, default);
            await SettleAsync(host, pin);
            check(pin.DisplayPixels < 5_000_000 && pin.Picture.Height == size.Height && (await pin.GetImageAsync(default)).Png == clip.Png,
                "a lightweight pin retains the original for copy, re-edit and save");
            board.CloseAll();
            using var reduced = Pixels.Decode(AskEverywhere.Prepare(clip, 1536));
            check(reduced.Height == 1536 && reduced.Width >= 1, "a long page reaches the configured assistant image size without a second full decode");
            Click(editor, Find<Button>(editor, "Ask"));
            await editor.Pending.WaitAsync(TimeSpan.FromSeconds(10));
            await SettleAsync(host, editor);
            check(Find<Image>(editor, "QuestionPreview").Source is Bitmap { PixelSize.Height: 1600 }, "the F2 panel renders the entire marked image as a bounded preview");
            KeyPress(editor, Key.Escape);
        }
        finally { editor.Close(); }
    }
}
