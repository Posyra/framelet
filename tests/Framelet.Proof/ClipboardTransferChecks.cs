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
        await using var shelf = new ClipboardShelf(clipboard, settings, directory, () => backend.Stamp, () => false);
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
    }

    public class Transfer : DispatchProxy
    {
        public long Stamp = 1;
        public int WriteFailures, ReadFailures, Writes, Accepted, Readbacks, EmptyReads;
        public bool OnlyNative;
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
                    else if (ReadText is not null)
                    {
                        var item = new DataTransferItem();
                        item.SetText(ReadText);
                        data.Add(item);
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
