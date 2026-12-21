using Avalonia.Input.Platform;
using Posyra.Framelet.Core;
using Posyra.Framelet.Services;

namespace Posyra.Framelet.Proof;

internal static class ClipboardFavoriteChecks
{
    public static async Task LifetimeAsync(IClipboard clipboard, string root, Action<bool, string> check)
    {
        var directory = Path.Combine(root, "clipboard-favorites");
        var settings = new FrameletSettings { ClipboardMinutes = 0, IsPrivateFilterEnabled = false };
        var time = DateTimeOffset.Now.AddDays(-10);
        var note = Clip.Plain("Coast\n港口 ⚓", time);
        var color = Clip.Plain("#39B69C", time.AddMinutes(1));
        using var pixels = PixelChecks.Pattern(720, 350);
        var picture = Clip.Picture(pixels, time.AddMinutes(2));
        var syntheticCode = Clip.Plain("102984", time.AddMinutes(3));
        var ordinary = Clip.Plain("keep this only in memory");
        ClipboardShelf Open()
        {
            var shelf = new ClipboardShelf(clipboard, settings, root, () => 1, () => false);
            shelf.Start();
            return shelf;
        }
        await clipboard.SetTextAsync("untouched live clipboard");
        await using (var shelf = Open())
        {
            await shelf.FavoritesReady;
            foreach (var clip in new[] { note, color, picture, syntheticCode, ordinary }) shelf.History.Remember(clip);
            check(!Directory.Exists(directory), "normal collection writes no clipboard files");
            shelf.ToggleStar(note);
            await shelf.FavoritesReady;
            check(shelf.History.IsStarred(note) && Directory.GetFiles(directory).Length == 1 &&
                File.ReadAllText(Directory.GetFiles(directory).Single()) == note.Text, "starring saves only the selected item before exit");
            shelf.ToggleStar(picture);
            shelf.ToggleStar(color);
            shelf.ToggleStar(syntheticCode);
        }
        check(Directory.GetFiles(directory).Length == 4, "immediate unload drains all accepted favorite edits");
        settings.ClipboardMinutes = 1;
        settings.ClipboardCount = 1;
        settings.IsPrivateFilterEnabled = true;
        await using (var shelf = Open())
        {
            shelf.History.Remember(note with { Time = DateTimeOffset.Now });
            await shelf.FavoritesReady;
            check(shelf.History.Items is [var newest, { Kind: ClipKind.Image }, { Kind: ClipKind.Color }] && newest.Id == note.Id &&
                newest.Time > time && shelf.History.StarCount == 3 && await clipboard.TryGetTextAsync() == "untouched live clipboard",
                "restart merges a live duplicate, honors privacy and restores old favorites without replacing the system clipboard");
            shelf.History.Remember(ordinary);
            shelf.History.Remember(Clip.Plain("newer"));
            shelf.History.Prune(DateTimeOffset.Now.AddMonths(1));
            shelf.SetPaused(true);
            shelf.Clear();
            check(shelf.History.Items.Count == 3 && shelf.History.StarCount == 3 && Directory.GetFiles(directory).Length == 4,
                "normal eviction, pause and clear preserve visible and hidden favorites");
            var plainWrite = await shelf.WriteAsync(shelf.History.Items.Single(item => item.Id == note.Id), default);
            check(await shelf.MatchesAsync(plainWrite, default) && await clipboard.TryGetTextAsync() == note.Text, "restored text can be copied while history is paused");
            var pictureWrite = await shelf.WriteAsync(shelf.History.Items.Single(item => item.Id == picture.Id), default);
            check(await shelf.MatchesAsync(pictureWrite, default) && (await shelf.LatestAsync(default))?.Id == picture.Id,
                "restored PNG can be copied and verified against the isolated clipboard");
            settings.CanRememberImages = false;
            shelf.Configure();
            await shelf.FavoritesReady;
            check(shelf.History.StarCount == 2 && shelf.History.Items.All(item => item.Kind != ClipKind.Image),
                "disabling an image type hides its favorites without deleting the files");
            settings.IsPrivateFilterEnabled = false;
            settings.CanRememberImages = true;
            shelf.Configure();
            settings.IsClipboardEnabled = false;
            shelf.Configure();
            await shelf.FavoritesReady;
            check(shelf.History.Items.Count == 0 && Directory.GetFiles(directory).Length == 4,
                "disabling history invalidates a pending read and releases all visible records");
            settings.IsClipboardEnabled = true;
            shelf.Configure();
            await shelf.FavoritesReady;
            check(shelf.History.StarCount == 4 && shelf.History.IsStarred(syntheticCode), "reenabling restores favorites hidden by previous settings");
            var original = shelf.History.Items.Single(item => item.Id == picture.Id);
            await shelf.WriteAsync(original, default);
            check(shelf.History.Items[0].NeedsOriginal && shelf.History.Items[0].Id == picture.Id,
                "copying a saved image promotes it without pinning its full PNG in the list");
            shelf.ToggleStar(original);
            shelf.ToggleStar(original);
            await shelf.FavoritesReady;
            check(shelf.History.IsStarred(picture) && !shelf.HasFavoriteError && shelf.History.Items[0].NeedsOriginal &&
                (await shelf.OriginalAsync(shelf.History.Items[0], default)).Png!.AsSpan().SequenceEqual(picture.Png),
                "a rapid unstar and restar shares the original across the intervening file deletion");
            shelf.ToggleStar(shelf.History.Items[0]);
            await shelf.FavoritesReady;
            check(!shelf.History.IsStarred(picture) && shelf.History.Items[0].Png!.AsSpan().SequenceEqual(picture.Png) &&
                !Directory.EnumerateFiles(directory, "*.png").Any(), "unstarring a recent image restores an independent in-memory original");
            shelf.ToggleStar(shelf.History.Items[0]);
            await shelf.FavoritesReady;
            await shelf.WriteAsync(note, default);
            shelf.ToggleStar(note);
            shelf.Forget(picture);
            await shelf.FavoritesReady;
            check(shelf.History.Items.Any(item => item.Id == note.Id) && !shelf.History.IsStarred(note) &&
                shelf.History.Items.All(item => item.Id != picture.Id) && Directory.GetFiles(directory).Length == 2,
                "unstar removes the disk copy but keeps a recent item in memory, delete removes both");
            shelf.ToggleStar(color);
            shelf.ToggleStar(color);
            shelf.ToggleStar(color);
            shelf.Forget(syntheticCode);
        }
        await using (var shelf = Open())
        {
            await shelf.FavoritesReady;
            check(shelf.History.Items.Count == 0 && !Directory.EnumerateFiles(directory).Any(),
                "rapid toggles followed by unload persist the final intent without resurrecting deleted entries");
            Directory.Delete(directory);
            File.WriteAllText(directory, "blocked");
            shelf.History.Remember(ordinary);
            shelf.ToggleStar(ordinary);
            await shelf.FavoritesReady;
            check(shelf.HasFavoriteError && !shelf.History.IsStarred(ordinary) && shelf.History.Items.Single() == ordinary,
                "a failed save reports an error and never presents a memory-only item as saved");
            File.Delete(directory);
            shelf.ToggleStar(ordinary);
            await shelf.FavoritesReady;
            check(!shelf.HasFavoriteError && shelf.History.IsStarred(ordinary), "an explicit retry recovers after storage is repaired");
            var holding = directory + "-held";
            Directory.Move(directory, holding);
            File.WriteAllText(directory, "blocked");
            shelf.Forget(ordinary);
            await shelf.FavoritesReady;
            check(shelf.HasFavoriteError && shelf.History.IsStarred(ordinary), "failed removal keeps the favorite visible for retry");
            File.Delete(directory);
            Directory.Move(holding, directory);
            shelf.Forget(ordinary);
            await shelf.FavoritesReady;
            check(!shelf.HasFavoriteError && shelf.History.Items.Count == 0 && !Directory.EnumerateFiles(directory).Any(),
                "retrying a failed deletion removes the exact saved copy");
        }
    }

    public static void Storage(Action<bool, string> check)
    {
        var root = Directory.CreateTempSubdirectory("framelet-favorites-");
        var directory = Path.Combine(root.FullName, "clipboard-favorites");
        try
        {
            var store = new ClipboardFavorites(root.FullName);
            check(store.Load(default) is { Items.Count: 0, HasErrors: false } && !Directory.Exists(directory),
                "an empty profile does not create a clipboard archive");
            foreach (var (width, height) in new[] { (512, 32769), (65541, 11) })
            {
                using var surface = CaptureSurface.Create(width, height);
                surface.Erase(SkiaSharp.SKColors.CornflowerBlue);
                surface.Erase(SkiaSharp.SKColors.Coral, new(width / 2, height / 2, width, height));
                surface.SetImmutable();
                var source = Clip.Picture(surface);
                var restored = Clip.FromSavedPng(source.Png!, source.Id, source.Time, default);
                check(restored.PagePreview!.AsSpan().SequenceEqual(source.PagePreview) && restored.Width == width && restored.Height == height,
                    $"saved {width} × {height} page rebuilds the exact bounded preview");
            }
            var time = DateTimeOffset.Now.AddDays(-90);
            var note = Clip.Plain("  coast\r\n\t海岸 🚋\n\0end  ", time);
            var color = Clip.Plain("rgb(41, 137, 112)", time.AddSeconds(10));
            using var pixels = PixelChecks.Pattern(400, 205);
            var picture = Clip.Picture(pixels, time.AddSeconds(20));
            using var tall = PixelChecks.Pattern(17, 16_387);
            var page = Clip.Picture(tall, time.AddSeconds(30));
            foreach (var clip in new[] { picture, page, note, color, note }) store.Save(clip);
            var files = Directory.GetFiles(directory);
            check(files.Length == 4 && files.All(file => Path.GetExtension(file) is ".txt" or ".png"),
                "repeat saves replace just the matching record without leaving staged files");
            if (!OperatingSystem.IsWindows())
            {
                const UnixFileMode otherUsers = UnixFileMode.OtherRead | UnixFileMode.GroupRead | UnixFileMode.OtherWrite | UnixFileMode.GroupWrite;
                var permissions = File.GetUnixFileMode(directory);
                foreach (var file in files) permissions |= File.GetUnixFileMode(file);
                check((permissions & otherUsers) == 0, "the new archive directory and all files are private to the user");
            }
            var (items, errors) = new ClipboardFavorites(root.FullName).Load(default);
            check(!errors && items.Select(item => item.Id).SequenceEqual([page.Id, picture.Id, color.Id, note.Id]) &&
                items[3].Text == note.Text && items[2].Color == color.Color && items[2].Kind == ClipKind.Color,
                "a cold read restores newest-first order, exact multiline Unicode text and color semantics");
            var restoredPage = store.ReadOriginal(items[0], default);
            check(items[1].NeedsOriginal && items[0].NeedsOriginal && items[1].Bytes < picture.Bytes && items[0].Bytes < page.Bytes,
                "the favorites list releases original PNGs and retains display buffers only");
            check(store.ReadOriginal(items[1], default).Png!.AsSpan().SequenceEqual(picture.Png) && items[1].Thumbnail!.AsSpan().SequenceEqual(picture.Thumbnail) &&
                restoredPage.Png!.AsSpan().SequenceEqual(page.Png) && items[0].PagePreview!.AsSpan().SequenceEqual(page.PagePreview),
                "the original PNG bytes, ordinary thumbnail and banded page preview survive a restart");
            using var reopened = restoredPage.Open(22);
            check(reopened.GetPixelSpan().SequenceEqual(tall.GetPixelSpan()), "the restored scrolling image opens at full resolution");
            var unrelated = Path.Combine(directory, "notes.txt");
            File.WriteAllText(unrelated, "unrelated");
            var bad = Path.Combine(directory, note.Id + ".txt");
            File.WriteAllText(bad, "replaced");
            var badImage = Path.Combine(directory, picture.Id + ".png");
            File.WriteAllBytes(badImage, [1, 2, 3]);
            try { store.ReadOriginal(items[1], default); check(false, "changed image must not be handed off"); }
            catch (InvalidDataException) { check(true, "a file changed after loading cannot substitute a different image during copy or pin"); }
            var read = store.Load(default);
            check(read.HasErrors && read.Items.Select(item => item.Id).SequenceEqual([page.Id, color.Id]) && File.Exists(bad),
                "a mismatched text hash or broken PNG does not hide intact favorites or trigger destructive cleanup");
            store.Save(note);
            store.Delete(picture);
            store.Delete(color);
            store.Delete(page);
            check(store.Load(default) is { HasErrors: false, Items: [var recovered] } && recovered.Text == note.Text && File.Exists(unrelated),
                "explicit changes repair a single favorite and leave unrelated files alone");
            if (!OperatingSystem.IsWindows())
            {
                var link = Path.Combine(directory, color.Id + ".txt");
                File.CreateSymbolicLink(link, unrelated);
                check(store.Load(default) is { HasErrors: true, Items.Count: 1 }, "a clipboard favorite never follows a linked file");
                store.Delete(color);
                check(File.ReadAllText(unrelated) == "unrelated", "removing a linked entry leaves its target untouched");
                var alternate = Path.Combine(root.FullName, "other");
                Directory.Move(directory, alternate);
                Directory.CreateSymbolicLink(directory, alternate);
                try { store.Save(color); check(false, "linked folder must refuse writes"); }
                catch (IOException) { check(Directory.GetFiles(alternate).Length == 2, "a substituted favorites directory cannot redirect writes"); }
                Directory.Delete(directory);
            }
        }
        finally { root.Delete(true); }
    }
}
