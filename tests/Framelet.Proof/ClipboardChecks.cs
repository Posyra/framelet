using Avalonia.Controls;
using Avalonia.Input.Platform;
using Posyra.Framelet.Core;
using Posyra.Framelet.Services;
using SkiaSharp;

namespace Posyra.Framelet.Proof;

internal static class ClipboardChecks
{
    public static async Task RunAsync(string directory, Action<bool, string> check)
    {
        ClipboardFavoriteChecks.Storage(check);
        await ClipboardTransferChecks.RunAsync(directory, check);
        var now = DateTimeOffset.Now;
        var list = new ClipList();
        list.Configure(2, 32, TimeSpan.FromMinutes(3), now);
        var first = Clip.Plain("first", now);
        var second = Clip.Plain("second", now.AddSeconds(10));
        list.Remember(first);
        list.Remember(second);
        list.RestoreFavorites([first]);
        list.Remember(first with { Time = now.AddSeconds(20) });
        check(list.IsStarred(first), "a repeated copy retains its favorite marker");
        check(list.Items is [{ Text: "first" }, { Text: "second" }] && list.Bytes == 22, "duplicate copies promote in place and charge memory once");
        check(!list.Remember(Clip.Plain(new string('a', 17))) && list.Items.Count == 2, "one oversized entry cannot evict the list");
        list.Remember(Clip.Plain("longer text", now.AddSeconds(40)));
        check(list.Bytes == 32 && list.Items.Count == 2 && list.Items[1] == (first with { Time = now.AddSeconds(20) }), "the byte budget still evicts the oldest ordinary entry");
        list.RestoreFavorites([second, first]);
        check(list.Items is [{ Text: "longer text" }, var promoted, { Text: "second" }] && promoted.Time == now.AddSeconds(20) &&
            list.StarCount == 2 && list.Bytes == 44, "restored favorites merge behind a newer copy without charging a duplicate");
        list.Configure(1, 22, TimeSpan.FromMinutes(3), now);
        list.Prune(now.AddMinutes(3).AddSeconds(25));
        check(list.Items.Count == 3 && list.IsStarred(first) && list.IsStarred(second), "starred entries survive age, count and byte limits without using ordinary slots");
        list.Prune(now.AddMinutes(4));
        check(list.Items is [{ Text: "first" }, { Text: "second" }] && list.Bytes == 22, "retention still expires ordinary entries behind and ahead of favorites");
        list.Configure(1, 8, TimeSpan.Zero, now);
        list.Remember(Clip.Plain("ok"));
        check(list.Remember(first) && list.StarCount == 2 && list.Bytes == 26, "a saved copy can be promoted even under a smaller memory budget");
        list.Unstar(first);
        check(list.Items is [{ Text: "ok" }, { Text: "second" }] && list.StarCount == 1 && list.Bytes == 16, "unfavoriting an oversized item preserves other ordinary entries");
        list.Forget(second.Id);
        check(list.Items.Count == 1 && list.StarCount == 0 && list.Bytes == 4, "forget releases both membership and storage accounting");
        check(Clip.Plain("#f75").Kind == ClipKind.Color && Clip.Plain("rgb(42, 71, 255)").Color == new SKColor(42,71,255) &&
            Clip.Plain("#Q6AB3").Kind == ClipKind.Text, "HEX and RGB colors pin as swatches, ordinary notes remain text");
        var note = Clip.Plain("line 1\n第二行\n\t🚋");
        using var noteBitmap = note.Open(23);
        using var swatch = Clip.Plain("#347abc").Open(23);
        check(noteBitmap.Height > 100 && swatch.GetPixel(10, 10) == new SKColor(52,122,188), "multiline note rendering and swatch color are correct");
        check(ClipPrivacy.IsExcludedFormat("org.nspasteboard.ConcealedType") && ClipPrivacy.IsExcludedFormat("application/x-kde-passwordManagerHint") &&
            ClipPrivacy.IsExcludedFormat("ExcludeClipboardContentFromMonitorProcessing"), "platform history-exclusion and concealment hints are honored");
        check(ClipPrivacy.LooksSensitive("651204") && ClipPrivacy.LooksSensitive("verification code for demo") &&
            !ClipPrivacy.LooksSensitive("A short ordinary clipboard note") && !ClipPrivacy.LooksSensitive("#12AB46"), "heuristics exclude codes without losing plain text and swatches");
        var window = new Window();
        window.Show();
        try
        {
            var clipboard = window.Clipboard ?? throw new InvalidOperationException("No isolated clipboard.");
            await ClipboardFavoriteChecks.LifetimeAsync(clipboard, Path.Combine(directory, "favorite-lifetime"), check);
            var sequence = 1L;
            var isExcluded = false;
            var settings = new FrameletSettings();
            await clipboard.SetTextAsync("Before startup");
            await using var shelf = new ClipboardShelf(clipboard, settings, directory, () => sequence, () => isExcluded);
            shelf.Start();
            await shelf.RefreshAsync();
            check(shelf.History.Items.Count == 0, "startup does not collect preexisting clipboard data");
            async Task CopyAsync(string text)
            {
                await clipboard.SetTextAsync(text);
                sequence++;
                await shelf.RefreshAsync();
            }
            await CopyAsync("First text");
            await CopyAsync("#39B69C");
            await CopyAsync("468201");
            isExcluded = true;
            await CopyAsync("Hidden by platform");
            isExcluded = false;
            check(shelf.History.Items is [{ Kind: ClipKind.Color }, { Text: "First text" }], "history observes text and colors, skips sensitive and excluded items");
            shelf.SetPaused(true);
            await CopyAsync("Copied while paused");
            shelf.SetPaused(false);
            await shelf.RefreshAsync();
            check(shelf.History.Items.Count == 2 && (await shelf.LatestAsync(default))?.Text == "Copied while paused", "F3 reads the current clipboard independently of paused history");
            var selected = shelf.History.Items.Last();
            var selectedWrite = await shelf.WriteAsync(selected, default);
            check(await clipboard.TryGetTextAsync() == "First text" && shelf.History.Items[0].Id == selected.Id, "history selection writes exactly the chosen text");
            check(await shelf.MatchesAsync(selectedWrite, default), "verified text paste matches the selected record");
            await clipboard.SetTextAsync("Changed by the owner");
            check(!await shelf.MatchesAsync(selectedWrite, default), "clipboard readback detects conflicting text even with an unchanged OS counter");
            using var pixels = PixelChecks.Pattern(41, 33);
            var picture = Clip.Picture(pixels);
            var imageWrite = await shelf.WriteAsync(picture, default);
            check(!shelf.IsCurrent(selectedWrite) && await shelf.MatchesAsync(imageWrite, default), "new clipboard write supersedes the previous paste and matches the image");
            var latest = await shelf.LatestAsync(default);
            check(latest?.Id == picture.Id && shelf.History.Items[0].Kind == ClipKind.Image, "image pin and history share a lossless PNG round trip");
            check((await shelf.LatestAsync(default))?.Id == picture.Id, "repeated F3 reads leave clipboard ownership intact");
            using var other = PixelChecks.Pattern(41, 33, 1);
            using var otherImage = Pixels.ToAvalonia(other);
            await clipboard.SetBitmapAsync(otherImage);
            check(!await shelf.MatchesAsync(imageWrite, default), "a same-size replacement image cannot pass as the selection");
            sequence++;
            check(!shelf.IsCurrent(imageWrite), "an OS clipboard sequence change invalidates pending paste");
            settings.CanRememberImages = false;
            shelf.Configure();
            check(shelf.History.Items.All(c => c.Kind != ClipKind.Image), "disabling an entry type forgets its existing contents");
            shelf.Clear();
            await shelf.RefreshAsync();
            check(shelf.History.Items.Count == 0 && shelf.History.Bytes == 0, "clear does not immediately recollect the old clipboard");
            await CopyAsync("One final entry");
            settings.IsClipboardEnabled = false;
            shelf.Configure();
            check(shelf.History.Items.Count == 0 && (await shelf.LatestAsync(default))?.Text == "One final entry", "turning off monitoring clears history without changing the current clipboard");
        }
        finally { window.Close(); }
    }
}
