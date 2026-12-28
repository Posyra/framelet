using Posyra.Framelet.Core;
using static Posyra.Framelet.Core.Tr;

namespace Posyra.Framelet.Services;

internal sealed partial class ClipboardShelf
{
    public Task FavoritesReady { get; private set; } = Task.CompletedTask;
    public bool HasFavoriteError => _loadFailed || _error != FavoriteError.None;
    public string? FavoriteStatus => _error switch
    {
        FavoriteError.Save => Of("收藏保存失败，请检查权限和磁盘空间", "Couldn’t save. Check permissions and space."),
        FavoriteError.Delete => Of("未能删除本机收藏，请重试", "Couldn’t remove the saved copy. Try again."),
        _ when _loadFailed => Of("部分收藏无法读取，请检查本机文件", "Some favorites could not be read."),
        _ when _changes.Count > 0 => Of("正在更新本机收藏…", "Updating favorites…"),
        _ when _loading is not null => Of("正在读取本机收藏…", "Loading favorites…"),
        _ => null
    };

    private readonly ClipboardFavorites _favorites = new(dataDirectory);
    private readonly Dictionary<string, FavoriteChange> _changes = new(StringComparer.Ordinal);
    private (bool Images, bool Text, bool Filter) _visible;
    private CancellationTokenSource? _loading;
    private bool _loadFailed;
    private FavoriteError _error;

    private bool CanRemember(Clip item) => IsEnabled && (item.Kind == ClipKind.Image ? settings.CanRememberImages :
        settings.CanRememberText && item.Text is { Length: <= Clip.MaxTextLength } text &&
        (!settings.IsPrivateFilterEnabled || !ClipPrivacy.LooksSensitive(text)));

    private void ConfigureFavorites()
    {
        var visible = (Images: IsEnabled && settings.CanRememberImages, Text: IsEnabled && settings.CanRememberText,
            Filter: settings.IsPrivateFilterEnabled);
        if (_visible == visible) return;
        _visible = visible;
        _loading?.Cancel();
        History.RemoveWhere(item => !CanRemember(item));
        if (!visible.Images && !visible.Text) return;
        _loading = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        FavoritesReady = RestoreAsync(FavoritesReady, _loading);
    }

    private async Task RestoreAsync(Task previous, CancellationTokenSource read)
    {
        try
        {
            await previous;
            var token = read.Token;
            token.ThrowIfCancellationRequested();
            var options = _visible;
            var (items, hasErrors) = await Task.Run(() => _favorites.Load(token, options.Images, options.Text, options.Filter), token);
            token.ThrowIfCancellationRequested();
            _loadFailed = hasErrors;
            History.RestoreFavorites(items.Where(CanRemember));
        }
        catch (OperationCanceledException) when (read.IsCancellationRequested) { }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException) { _loadFailed = true; }
        finally
        {
            read.Dispose();
            if (_loading == read)
            {
                _loading = null;
                if (!_isDisposed) StatusChanged?.Invoke();
            }
        }
    }

    public void ToggleStar(Clip item) => ChangeFavorite(item, false);
    public void Forget(Clip item) => ChangeFavorite(item, true);

    public bool CanAttach(Clip item) => !_isDisposed && CanRemember(item) && History.Items.Any(current => current.Id == item.Id);

    public Task<Clip> OriginalAsync(Clip item, CancellationToken token) => item.NeedsOriginal
        ? Task.Run(() => _favorites.ReadOriginal(item, token), token) : Task.FromResult(item);

    private void ChangeFavorite(Clip item, bool remove)
    {
        if (_isDisposed || !CanRemember(item) || !History.Items.Any(current => current.Id == item.Id)) return;
        var pending = _changes.GetValueOrDefault(item.Id);
        if (pending is { Remove: true }) return;
        var starred = pending?.Save ?? History.IsStarred(item);
        if (remove && !starred && pending is null && _loading is null)
        {
            History.Forget(item.Id);
            return;
        }
        // Rapid toggles share a single read, even if the first operation already deleted the file.
        var original = remove ? Task.FromResult(item) : pending?.Original ?? OriginalAsync(item, CancellationToken.None);
        var change = new FavoriteChange(original, !remove && !starred, remove);
        _changes[item.Id] = change;
        _error = FavoriteError.None;
        FavoritesReady = ApplyAsync(FavoritesReady, item.Id, change);
        StatusChanged?.Invoke();
    }

    // Serialize disk changes with startup and filter reads. Do not acknowledge a star or a deletion
    // until the file operation succeeds. Accepted edits finish even if the picker closes or the mod unloads.
    private async Task ApplyAsync(Task previous, string id, FavoriteChange change)
    {
        await previous;
        try
        {
            var item = await change.Original;
            if (change.Save) await Task.Run(() => _favorites.Save(item));
            else await Task.Run(() => _favorites.Delete(item));
            if (_isDisposed || !CanRemember(item)) return;
            if (change.Remove) History.Forget(item.Id);
            else if (change.Save) History.RestoreFavorites([item]);
            else History.Unstar(item);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.EncoderFallbackException)
        {
            _error = change.Save ? FavoriteError.Save : FavoriteError.Delete;
        }
        finally
        {
            if (ReferenceEquals(_changes[id], change)) _changes.Remove(id);
            if (!_isDisposed) StatusChanged?.Invoke();
        }
    }

    private sealed record FavoriteChange(Task<Clip> Original, bool Save, bool Remove);
    private enum FavoriteError { None, Save, Delete }
}
