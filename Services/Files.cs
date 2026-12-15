using System.Globalization;
using Posyra.Framelet.Core;
using SkiaSharp;

namespace Posyra.Framelet.Services;

internal static class Files
{
    // Older releases encoded regular screenshots with the host codec. Even when
    // their dimensions now call for tiling, those archives can use any PNG filter.
    public static bool IsStreamedPage(ReadOnlySpan<byte> header, long length, out SKSizeI size) =>
        PagePng.ReadHeader(header, out size) &&
        (length > Pixels.MaxBytes || Math.Max(size.Width, size.Height) > Pixels.MaxEdge || (long)size.Width * size.Height > Pixels.MaxPixels);

    // Only explicit file picks or the mod's own validated history may use this path.
    public static async Task<SKBitmap> OpenAsync(Stream input, CancellationToken token)
    {
        if (!input.CanSeek || input.Length <= 0) throw new InvalidDataException("Image size unavailable.");
        if (input.Length >= 33)
        {
            var header = new byte[33];
            await input.ReadExactlyAsync(header, token);
            input.Position = 0;
            if (IsStreamedPage(header, input.Length, out var size))
                return await Task.Run(() => PagePng.Open(input, size, token), token);
        }
        if (input.Length > Pixels.MaxBytes) throw new InvalidDataException("Oversized external image.");
        var data = new byte[(int)input.Length];
        await input.ReadExactlyAsync(data, token);
        return await Task.Run(() => Pixels.Decode(data), token);
    }

    public static string Suffix(SaveFormat format) => format switch { SaveFormat.Jpeg => "jpg", SaveFormat.Webp => "webp", _ => "png" };

    public static string Folder(string configured)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            var folder = configured.Trim();
            if (!Path.IsPathFullyQualified(folder)) throw new UserNotice(Tr.Of("请在设置中填写绝对保存路径。", "Choose an absolute save folder in settings."));
            return Path.GetFullPath(folder);
        }
        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        if (pictures.Length == 0) pictures = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Pictures");
        return Path.Combine(pictures, "Framelet");
    }

    public static string Stem(string pattern, SaveImage image, DateTimeOffset time)
    {
        var name = pattern.Trim().Replace("{date}", time.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
            .Replace("{time}", time.ToString("HHmmss-fff", CultureInfo.InvariantCulture)).Replace("{width}", image.Width.ToString())
            .Replace("{height}", image.Height.ToString());
        name = new string(name.Where(c => !char.IsControl(c) && !"/\\:*?\"<>|".Contains(c)).Take(80).ToArray()).Trim(' ', '.');
        if (name.Length == 0) return "Framelet";
        if (char.IsHighSurrogate(name[^1])) name = name[..^1];
        var device = name.Split('.')[0].ToUpperInvariant();
        if (device is "CON" or "PRN" or "AUX" or "NUL" || device.Length == 4 && (device.StartsWith("COM") || device.StartsWith("LPT")) && char.IsDigit(device[3]))
            return "Framelet-" + name;
        return name;
    }

    public static Task<string> QuickSaveAsync(SaveImage clip, FrameletSettings settings, CancellationToken token)
    {
        var format = clip.Preferred(settings.Format);
        var quality = settings.Quality;
        var folder = Folder(settings.SaveDirectory);
        var name = Stem(settings.FilePattern, clip, DateTimeOffset.Now);
        return Task.Run(() =>
        {
            Directory.CreateDirectory(folder);
            // File.Move(overwrite: false) can race on platforms without an atomic no-replace rename.
            // Claim the actual output with CREATE_NEW / O_EXCL before a single byte is written.
            for (var n = 0; n < 10_000; n++)
            {
                token.ThrowIfCancellationRequested();
                var basename = n == 0 ? name : $"{name} ({n})";
                var path = Path.Combine(folder, $"{basename}.{Suffix(format)}");
                FileStream stream;
                try
                {
                    var access = clip.KeepPng(format) ? FileAccess.ReadWrite : FileAccess.Write;
                    try { stream = new FileStream(path, FileMode.CreateNew, access, FileShare.None, 65536, FileOptions.SequentialScan); }
                    catch (UnauthorizedAccessException) when (access == FileAccess.ReadWrite)
                    {
                        stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.SequentialScan);
                    }
                }
                catch (IOException) when (File.Exists(path)) { continue; }
                try
                {
                    using (stream) clip.Write(stream, format, quality, token);
                    return path;
                }
                catch
                {
                    File.Delete(path);
                    throw;
                }
            }
            throw new IOException("Unable to allocate a unique output name.");
        }, token);
    }
}
