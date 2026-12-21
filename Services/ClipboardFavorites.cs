using System.Text;
using Posyra.Framelet.Core;

namespace Posyra.Framelet.Services;

/// <summary>One independently replaceable file per explicit favorite. Never reconcile against the visible history.</summary>
internal sealed class ClipboardFavorites(string dataDirectory)
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private readonly string _directory = Path.Combine(dataDirectory, "clipboard-favorites");
    private const UnixFileMode Owner = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    public void Save(Clip clip)
    {
        if (clip.Text is { Length: > Clip.MaxTextLength } || clip.Bytes > FrameletSettings.MaxClipboardMB * 1024L * 1024L)
            throw new InvalidDataException();
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(_directory);
        else Directory.CreateDirectory(_directory, Owner | UnixFileMode.UserExecute);
        CheckDirectory();
        var path = PathFor(clip);
        var stage = Path.Combine(_directory, $".{Guid.NewGuid():N}.tmp");
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = Owner;
        try
        {
            using (var file = new FileStream(stage, options))
            {
                file.Write(clip.Png ?? Utf8.GetBytes(clip.Text ?? throw new InvalidDataException()));
                file.Flush(flushToDisk: true);
            }
            File.SetLastWriteTimeUtc(stage, clip.Time.UtcDateTime);
            File.Move(stage, path, overwrite: true);
        }
        finally { File.Delete(stage); }
    }

    public void Delete(Clip clip)
    {
        if (CheckDirectory()) File.Delete(PathFor(clip));
    }

    public Clip ReadOriginal(Clip item, CancellationToken token)
    {
        if (!item.NeedsOriginal) return item;
        if (!CheckDirectory()) throw new FileNotFoundException();
        var png = Read(new FileInfo(PathFor(item)), FrameletSettings.MaxClipboardMB * 1024 * 1024, token);
        if (Clip.PictureId(png) != item.Id) throw new InvalidDataException();
        return item with { Png = png };
    }

    public (List<Clip> Items, bool HasErrors) Load(CancellationToken token, bool images = true, bool text = true, bool filter = false)
    {
        var items = new List<Clip>();
        if (!CheckDirectory()) return (items, false);
        var failed = false;
        foreach (var file in new DirectoryInfo(_directory).EnumerateFiles())
        {
            token.ThrowIfCancellationRequested();
            var id = Path.GetFileNameWithoutExtension(file.Name);
            if (!IsId(id) || file.Name != FileName(id) || !(id[0] == 'i' ? images : text)) continue;
            try
            {
                var time = new DateTimeOffset(file.LastWriteTimeUtc).ToLocalTime();
                var limit = id[0] == 't' ? Utf8.GetMaxByteCount(Clip.MaxTextLength) : FrameletSettings.MaxClipboardMB * 1024 * 1024;
                var data = Read(file, limit, token);
                if (id[0] == 'i') items.Add(Clip.FromSavedPng(data, id, time, token) with { Png = null });
                else
                {
                    var value = Utf8.GetString(data);
                    if (value.Length > Clip.MaxTextLength || string.IsNullOrWhiteSpace(value)) throw new InvalidDataException();
                    if (filter && ClipPrivacy.LooksSensitive(value)) continue;
                    var clip = Clip.Plain(value, time);
                    if (clip.Id != id) throw new InvalidDataException();
                    items.Add(clip);
                }
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or DecoderFallbackException)
            {
                // Leave unreadable entries untouched. A later star of the same content can repair one file.
                failed = true;
            }
        }
        items.Sort((left, right) => right.Time.CompareTo(left.Time));
        return (items, failed);
    }

    private static byte[] Read(FileInfo file, int limit, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if ((file.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException();
        // A preview may still be finishing as the user removes the entry on Windows.
        using var input = file.Open(FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        var length = input.Length;
        if (length < 1 || length > limit) throw new InvalidDataException();
        var data = GC.AllocateUninitializedArray<byte>((int)length);
        for (var offset = 0; offset < data.Length;)
        {
            token.ThrowIfCancellationRequested();
            var count = Math.Min(1024 * 1024, data.Length - offset);
            input.ReadExactly(data.AsSpan(offset, count));
            offset += count;
        }
        return data;
    }

    private bool CheckDirectory()
    {
        try
        {
            var attributes = File.GetAttributes(_directory);
            if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != FileAttributes.Directory)
                throw new IOException("Unexpected clipboard favorites directory.");
            return true;
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { return false; }
    }

    private static bool IsId(string id) => id.Length == 65 && id[0] is 'i' or 't' && id.AsSpan(1).IndexOfAnyExcept("0123456789ABCDEF") < 0;
    private static string FileName(string id) => id + (id[0] == 'i' ? ".png" : ".txt");
    private string PathFor(Clip clip) => IsId(clip.Id) ? Path.Combine(_directory, FileName(clip.Id)) : throw new InvalidDataException();
}
