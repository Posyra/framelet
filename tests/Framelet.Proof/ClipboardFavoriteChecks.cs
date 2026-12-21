using Posyra.Framelet.Core;
using Posyra.Framelet.Services;

namespace Posyra.Framelet.Proof;

internal static class ClipboardFavoriteChecks
{
    public static void Storage(Action<bool, string> check)
    {
        var root = Directory.CreateTempSubdirectory("framelet-favorites-");
        var directory = Path.Combine(root.FullName, "clipboard-favorites");
        try
        {
            var store = new ClipboardFavorites(root.FullName);
            check(store.Load(default) is { Items.Count: 0, HasErrors: false } && !Directory.Exists(directory),
                "an empty profile does not create a clipboard archive");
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
            check(items[1].Png!.AsSpan().SequenceEqual(picture.Png) && items[1].Thumbnail!.AsSpan().SequenceEqual(picture.Thumbnail) &&
                items[0].Png!.AsSpan().SequenceEqual(page.Png) && items[0].PagePreview!.AsSpan().SequenceEqual(page.PagePreview),
                "the original PNG bytes, ordinary thumbnail and banded page preview survive a restart");
            using var reopened = items[0].Open(22);
            check(reopened.GetPixelSpan().SequenceEqual(tall.GetPixelSpan()), "the restored scrolling image opens at full resolution");
            var unrelated = Path.Combine(directory, "notes.txt");
            File.WriteAllText(unrelated, "unrelated");
            var bad = Path.Combine(directory, note.Id + ".txt");
            File.WriteAllText(bad, "replaced");
            var badImage = Path.Combine(directory, picture.Id + ".png");
            File.WriteAllBytes(badImage, [1, 2, 3]);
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
