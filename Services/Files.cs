using System.Globalization;
using Posyra.Framelet.Core;

namespace Posyra.Framelet.Services;

internal static class Files
{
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

    public static string Stem(string pattern, Clip image, DateTimeOffset time)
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

    public static byte[] Encode(Clip clip, SaveFormat format, int quality)
    {
        if (clip.Png is not { } png) throw new InvalidDataException("A flattened image is required.");
        if (format == SaveFormat.Png) return png;
        using var bitmap = Pixels.Decode(png);
        return Pixels.Encode(bitmap, format == SaveFormat.Jpeg ? OutputFormat.Jpeg : OutputFormat.Webp, quality);
    }

    public static Task<string> QuickSaveAsync(Clip clip, FrameletSettings settings, CancellationToken token)
    {
        var format = settings.Format;
        var quality = settings.Quality;
        var folder = Folder(settings.SaveDirectory);
        var name = Stem(settings.FilePattern, clip, DateTimeOffset.Now);
        return Task.Run(async () =>
        {
            var bytes = Encode(clip, format, quality);
            Directory.CreateDirectory(folder);
            // File.Move(overwrite: false) can race on platforms without an atomic no-replace rename.
            // Claim the actual output with CREATE_NEW / O_EXCL before a single byte is written.
            for (var n = 0; n < 10_000; n++)
            {
                token.ThrowIfCancellationRequested();
                var basename = n == 0 ? name : $"{name} ({n})";
                var path = Path.Combine(folder, $"{basename}.{Suffix(format)}");
                FileStream stream;
                try { stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous); }
                catch (IOException) when (File.Exists(path)) { continue; }
                try
                {
                    await using (stream.ConfigureAwait(false)) await stream.WriteAsync(bytes, token).ConfigureAwait(false);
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
