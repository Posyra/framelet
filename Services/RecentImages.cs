using System.Globalization;
using System.Security.Cryptography;
using Posyra.Framelet.Core;

namespace Posyra.Framelet.Services;

/// <summary>Only finalized screenshot pixels can enter this store. Clipboard entries have a separate, memory-only owner.</summary>
internal sealed class RecentImages(string dataDirectory, FrameletSettings settings) : IAsyncDisposable
{
    public ClipList History { get; } = new();
    public bool HasStorageError { get; private set; }
    public event Action? StorageChanged;

    private readonly string _directory = Path.Combine(dataDirectory, "recent");
    private Task _writer = Task.CompletedTask;
    private bool _isDirty;
    private bool _isSaving;
    private bool _hasStarted;
    private bool _wasPersistent;
    private bool _loading;
    private int _revision;
    private bool _isDisposed;

    public async Task LoadAsync(CancellationToken token)
    {
        if (_hasStarted) return;
        _hasStarted = true;
        Configure();
        History.Changed += OnChanged;
        var revision = _revision;
        var now = DateTimeOffset.Now;
        var count = settings.HistoryLimit;
        var age = TimeSpan.FromDays(settings.HistoryDays);
        var bytes = settings.HistoryMegabytes * 1024L * 1024L;
        if (_wasPersistent && count > 0)
        {
            _loading = true;
            try
            {
                var saved = await Task.Run(() => Load(now, age, count, bytes, token), token);
                token.ThrowIfCancellationRequested();
                if (_isDisposed) return;
                if (_wasPersistent && revision == _revision) History.RestoreOlder(saved, DateTimeOffset.Now);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                // A read failure is not an empty archive. Do not reconcile away unread records.
                SetError(true);
                return;
            }
            finally { _loading = false; }
        }
        if (!_isDisposed && (_wasPersistent || Directory.Exists(_directory))) QueueSync();
    }

    public void Configure()
    {
        var wasEnabled = _wasPersistent;
        _wasPersistent = settings.CanPersistHistory && settings.HistoryLimit != 0;
        if (_wasPersistent != wasEnabled) _revision++;
        History.Configure(settings.HistoryLimit, settings.HistoryMegabytes * 1024L * 1024L, TimeSpan.FromDays(settings.HistoryDays), DateTimeOffset.Now);
        if (_hasStarted && wasEnabled && !_wasPersistent) QueueSync();
        else if (!wasEnabled && _wasPersistent && History.Items.Count > 0) QueueSync();
    }

    public void Clear()
    {
        // Invalidate a pending read even if the on-screen list is still empty.
        _revision++;
        History.Clear();
        if (_wasPersistent && _loading) QueueSync();
    }

    private void OnChanged()
    {
        if (_wasPersistent && !_loading) QueueSync();
    }

    private void QueueSync()
    {
        _isDirty = true;
        if (!_isSaving) _writer = SaveLoopAsync();
    }

    private async Task SaveLoopAsync()
    {
        _isSaving = true;
        try
        {
            while (_isDirty)
            {
                _isDirty = false;
                var wanted = _wasPersistent ? History.Items.Where(c => c.Png is not null).ToArray() : [];
                try
                {
                    await Task.Run(() => Reconcile(wanted));
                    SetError(false);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    SetError(true);
                }
            }
        }
        finally { _isSaving = false; }
    }

    private void SetError(bool value)
    {
        if (HasStorageError == value) return;
        HasStorageError = value;
        StorageChanged?.Invoke();
    }

    private List<Clip> Load(DateTimeOffset now, TimeSpan age, int count, long budget, CancellationToken token)
    {
        var list = new List<Clip>();
        foreach (var (file, time) in Enumerate().OrderByDescending(item => item.Time))
        {
            token.ThrowIfCancellationRequested();
            if (list.Count >= count || now - time >= age || time > now.AddMinutes(5) || file.Length > budget || file.Length > Array.MaxLength) continue;
            try
            {
                var bytes = File.ReadAllBytes(file.FullName);
                var hash = Convert.ToHexString(SHA256.HashData(bytes));
                if (!file.Name.EndsWith($"-{hash}.png", StringComparison.Ordinal)) continue;
                using var pixels = Files.IsStreamedPage(bytes, bytes.Length, out var size) ?
                    PagePng.Open(bytes, size, token) : Pixels.Decode(bytes);
                var entry = Clip.Picture(pixels, time, token);
                if (entry.Bytes > budget) continue;
                budget -= entry.Bytes;
                list.Add(entry);
            }
            catch (Exception ex) when (ex is InvalidDataException or FileNotFoundException or EndOfStreamException) { }
        }
        return list;
    }

    private IEnumerable<(FileInfo File, DateTimeOffset Time)> Enumerate()
    {
        var folder = new DirectoryInfo(_directory);
        if (!folder.Exists) yield break;
        if ((folder.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("Unexpected history link.");
        foreach (var file in folder.EnumerateFiles("frame-*.png"))
        {
            if ((file.Attributes & FileAttributes.ReparsePoint) != 0) continue;
            var parts = Path.GetFileNameWithoutExtension(file.Name).Split('-');
            if (parts.Length != 3 || parts[0] != "frame" || parts[2].Length != 64 || !parts[2].All(char.IsAsciiHexDigit) ||
                !DateTimeOffset.TryParseExact(parts[1], "yyyyMMddHHmmssfffffff", CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var date)) continue;
            yield return (file, date.ToLocalTime());
        }
    }

    private void Reconcile(Clip[] wanted)
    {
        if (wanted.Length > 0) Directory.CreateDirectory(_directory);
        var files = wanted.ToDictionary(c => $"frame-{c.Time.UtcDateTime.ToString("yyyyMMddHHmmssfffffff", CultureInfo.InvariantCulture)}-{c.Id[1..]}.png", StringComparer.Ordinal);
        foreach (var (file, _) in Enumerate())
        {
            if (files.Remove(file.Name)) continue;
            file.Delete();
        }
        foreach (var (name, clip) in files)
        {
            if (clip.Png is not { } data) continue;
            var stage = Path.Combine(_directory, $".{Guid.NewGuid():N}.tmp");
            try
            {
                var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
                if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
                using (var stream = new FileStream(stage, options)) stream.Write(data);
                File.Move(stage, Path.Combine(_directory, name), false);
            }
            finally { File.Delete(stage); }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_isDisposed) return;
        _isDisposed = true;
        History.Changed -= OnChanged;
        await _writer;
        History.Clear();
        StorageChanged = null;
    }
}
