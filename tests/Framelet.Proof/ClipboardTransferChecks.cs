using System.Reflection;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Posyra.Framelet.Core;
using Posyra.Framelet.Services;

namespace Posyra.Framelet.Proof;

/// <summary>Exercise contention, delayed ownership and readback without touching a system clipboard.</summary>
internal static class ClipboardTransferChecks
{
    public static async Task RunAsync(string directory, Action<bool, string> check)
    {
        var clipboard = DispatchProxy.Create<IClipboard, Transfer>();
        var backend = (Transfer)clipboard;
        var settings = new FrameletSettings();
        await using var shelf = new ClipboardShelf(clipboard, settings, directory, () => backend.Stamp, () => backend.IsPrivate);
        shelf.Configure();
        backend.WriteFailures = 2;
        var text = Clip.Plain("one");
        var write = await shelf.WriteAsync(text, default);
        check(backend.Writes == 3 && backend.Accepted == 1 && shelf.History.Items.Count == 1 && await shelf.MatchesAsync(write, default),
            "transient clipboard contention retries acquisition and records one accepted item");
        using var pixels = PixelChecks.Pattern(1600, 950);
        var picture = Clip.Picture(pixels);
        var photo = await shelf.WriteAsync(picture, default);
        check(await shelf.MatchesAsync(photo, default) && backend.Readbacks == 0,
            "the exact in-process image transfer verifies without a second native read or pixel decode");
        backend.ReadFailures = 2;
        check(await shelf.MatchesAsync(photo, default) && backend.ReadFailures == 0 && backend.Readbacks == 0,
            "temporary read contention settles without rewriting or re-decoding an image");
        backend.Published = new DataTransfer();
        backend.ReadText = "another clipboard owner";
        check(!await shelf.MatchesAsync(photo, default) && backend.Readbacks == 1,
            "another transfer with the same change counter cannot impersonate the selected image");
        backend.WriteFailures = 1;
        var interrupted = shelf.WriteAsync(text, default);
        var attempts = backend.Writes;
        backend.Stamp++;
        try { await interrupted; check(false, "clipboard owner changed during retry"); }
        catch (UserNotice) { check(backend.Writes == attempts && backend.Accepted == 2, "retry never overwrites a newer external clipboard owner"); }
        backend.Pause = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = shelf.WriteAsync(text, default);
        var second = shelf.WriteAsync(Clip.Plain("two"), default);
        check(!first.IsCompleted && !second.IsCompleted && backend.Writes == attempts + 1, "simultaneous selections serialize OS writes");
        backend.Pause.SetResult();
        var one = await first;
        var two = await second;
        check(!shelf.IsCurrent(one) && await shelf.MatchesAsync(two, default) && backend.Accepted == 4,
            "the latest selection owns the final clipboard receipt");
        backend.WriteFailures = 10;
        using var cancel = new CancellationTokenSource();
        var canceled = shelf.WriteAsync(text, cancel.Token);
        cancel.Cancel();
        try { await canceled; check(false, "a canceled write must stop"); }
        catch (OperationCanceledException) { check(backend.Accepted == 4, "cancel stops a busy clipboard retry without a delayed write"); }
        backend.WriteFailures = 0;
        var final = await shelf.WriteAsync(text, default);
        check(await shelf.MatchesAsync(final, default), "a canceled write cannot strand the clipboard gate");
        backend.OnlyNative = true;
        backend.EmptyReads = 2;
        backend.ReadText = text.Text;
        var reads = backend.Readbacks;
        check(await shelf.MatchesAsync(final, default) && backend.Readbacks - reads == 3,
            "native-only clipboard adapters can settle delayed formats without a second write");
        backend.ReadText = "changed";
        reads = backend.Readbacks;
        check(!await shelf.MatchesAsync(final, default) && backend.Readbacks == reads + 1,
            "different nonempty clipboard contents terminate retries immediately");

        // Simulate a clipboard manager replacing our transfer without a reliable change counter.
        // Native apps may paste a richer representation even when the first text or bitmap matches.
        var lines = await shelf.WriteAsync(Clip.Plain("coast\nsky"), default);
        backend.ReadText = "coast\r\nsky";
        backend.AddFormat = item => item.Set(DataFormat.CreateStringPlatformFormat("text/plain;charset=utf-8"), backend.ReadText);
        check(await shelf.MatchesAsync(lines, default), "plain system aliases and native line endings preserve the selected text");
        backend.IsPrivate = true;
        check(!await shelf.MatchesAsync(lines, default), "a platform privacy marker overrides identical clipboard text");
        backend.IsPrivate = false;
        foreach (var name in new[] { "org.nspasteboard.ConcealedType", "HTML Format", "public.rtf", "text/html", "text/uri-list", "FileContents", "image/png" })
        {
            backend.AddFormat = item => item.Set(DataFormat.CreateBytesPlatformFormat(name), new byte[] { 1 });
            check(!await shelf.MatchesAsync(lines, default), $"a competing {name} representation cannot pass as plain text");
        }
        backend.AddFormat = item => item.Set(DataFormat.File, () => throw new InvalidOperationException("Never open the competing file."));
        check(!await shelf.MatchesAsync(lines, default), "a matching path cannot authorize pasting a file");
        using var bitmap = Pixels.ToAvalonia(pixels);
        backend.AddFormat = item => item.SetBitmap(bitmap);
        check(!await shelf.MatchesAsync(lines, default), "a matching caption cannot authorize pasting a picture");
        backend.AddFormat = null;
        backend.SecondItem = true;
        check(!await shelf.MatchesAsync(lines, default), "a matching first text cannot authorize a second clipboard item");
        backend.SecondItem = false;
        backend.ReadText = null;
        backend.AddFormat = item => item.Set(DataFormat.Text, () => { backend.IsPrivate = true; return lines.Item.Text!; });
        check(!await shelf.MatchesAsync(lines, default), "a privacy change during native readback cancels the paste");
        backend.IsPrivate = false;
        var image = await shelf.WriteAsync(picture, default);
        backend.AddFormat = item =>
        {
            item.SetBitmap(bitmap);
            item.Set(DataFormat.CreateBytesPlatformFormat("image/png"), picture.Png!);
            item.Set(DataFormat.CreateBytesPlatformFormat("CF_DIBV5"), new byte[] { 1 });
        };
        check(await shelf.MatchesAsync(image, default), "native PNG and DIB aliases keep a pixel-identical bitmap eligible");
        backend.ReadText = "another representation";
        check(!await shelf.MatchesAsync(image, default), "a matching bitmap cannot authorize pasting unrelated text");
        backend.OnlyNative = false;
        backend.IsPrivate = true;
        check(!await shelf.MatchesAsync(image, default), "an OS privacy change also invalidates the borrowed in-process transfer");
    }

    public class Transfer : DispatchProxy
    {
        public long Stamp = 1;
        public int WriteFailures, ReadFailures, Writes, Accepted, Readbacks, EmptyReads;
        public bool OnlyNative, IsPrivate, SecondItem;
        public Action<DataTransferItem>? AddFormat;
        public string? ReadText;
        public TaskCompletionSource? Pause;
        public IAsyncDataTransfer? Published;

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            switch (method?.Name)
            {
                case nameof(IClipboard.SetDataAsync): return SetAsync((IAsyncDataTransfer)args![0]!);
                case nameof(IClipboard.TryGetInProcessDataAsync):
                    if (OnlyNative) throw new NotSupportedException();
                    if (ReadFailures > 0) { ReadFailures--; throw new IOException(); }
                    return Task.FromResult(Published);
                case nameof(IClipboard.TryGetDataAsync):
                    Readbacks++;
                    var data = new DataTransfer();
                    if (EmptyReads > 0) EmptyReads--;
                    else if (ReadText is not null || AddFormat is not null)
                    {
                        var item = new DataTransferItem();
                        if (ReadText is not null) item.SetText(ReadText);
                        AddFormat?.Invoke(item);
                        data.Add(item);
                        if (SecondItem) data.Add(DataTransferItem.CreateText("extra item"));
                    }
                    return Task.FromResult<IAsyncDataTransfer?>(data);
                default: throw new NotSupportedException();
            }
        }

        private async Task SetAsync(IAsyncDataTransfer value)
        {
            Writes++;
            if (WriteFailures > 0) { WriteFailures--; throw new IOException(); }
            if (Pause is not null) await Pause.Task;
            Accepted++;
            Stamp++;
            Published = value;
        }
    }
}
