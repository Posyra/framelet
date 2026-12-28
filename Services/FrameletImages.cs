using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using Everywhere.AI;
using Everywhere.Chat;
using Everywhere.Harness;
using Everywhere.I18N;
using Everywhere.Storage;
using MonoMod.RuntimeDetour;
using AI = Microsoft.Extensions.AI;
using Capture = System.Func<Everywhere.AI.IPromptRenderer, string, System.Collections.Generic.IReadOnlyList<Everywhere.Chat.ChatMessage>,
    Everywhere.AI.Modalities, System.Collections.Generic.IReadOnlySet<Everywhere.Chat.ChatImageOccurrence>?, Everywhere.Chat.ChatContext?,
    string?, bool, Everywhere.Chat.IModAttachmentRegistry?, System.Threading.CancellationToken,
    System.Threading.Tasks.ValueTask<Everywhere.Harness.ChatModelInput>>;

namespace Posyra.Framelet.Services;

/// <summary>
/// The host projects a user FileAttachment as a file reference, even for vision assistants.
/// Supply pixels only for marked Framelet turns in the selected conversational path. The
/// host still owns admission, history selection, provider dialects, tools and all output.
/// </summary>
internal sealed class FrameletImages : IDisposable
{
    public const string Description = "Framelet annotated selection";
    private readonly Hook _hook;
    private readonly IBlobStorage _blobs;
    private readonly FrameletSettings _settings;
    private static readonly ConditionalWeakTable<FileAttachment, WeakReference<ChatImage>> Prepared = new();

    public FrameletImages(IBlobStorage blobs, FrameletSettings settings)
    {
        _blobs = blobs;
        _settings = settings;
        Capture target = ChatHistoryBuilder.CaptureModelInputAsync;
        _hook = new Hook(target.Method, (Func<Capture, IPromptRenderer, string, IReadOnlyList<ChatMessage>, Modalities,
            IReadOnlySet<ChatImageOccurrence>?, ChatContext?, string?, bool, IModAttachmentRegistry?, CancellationToken, ValueTask<ChatModelInput>>)Project);
    }

    public static void Remember(FileAttachment attachment, ChatImage image) => Prepared.Add(attachment, new(image));

    private ValueTask<ChatModelInput> Project(Capture next, IPromptRenderer renderer, string systemPrompt,
        IReadOnlyList<ChatMessage> selected, Modalities modalities, IReadOnlySet<ChatImageOccurrence>? omitted,
        ChatContext? context, string? dialect, bool toolBlocks, IModAttachmentRegistry? attachments, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        // Leave auxiliary requests, other attachment types, offloaded images and text-only
        // assistants exactly as they were. Never hold the detour trampoline across an await.
        List<Selection>? images = null;
        ChatMessage[]? projection = null;
        if (context is RootChatContext { GenerationContext: { IsConversationTurn: true, CurrentAssistantNode: { Turn: { } turn } active } } &&
            modalities.HasFlag(Modalities.Image) && selected.Count > 0 && selected[^1].Owner == active)
        {
            var remaining = _settings.RecentChatImages;
            for (var i = selected.Count - 1; i >= 0; --i)
            {
                if (selected[i] is not UserChatMessage { Owner: { } owner, Attachments: [FileAttachment
                    { Description: Description, MimeType: "image/png", HeaderKey: DirectLocaleKey { Key: "Framelet" or "帧贴" } } file] } message ||
                    message.GetType() != typeof(UserChatMessage)) continue;
                var current = owner.Turn == turn;
                if (!current && remaining-- <= 0) break;
                var occurrence = new ChatImageOccurrence(owner.Id, -1, 0);
                if (omitted?.Contains(occurrence) == true) continue;
                // A per-projection nonce maps exactly one user turn to one image, even after
                // intervening tool results, identical prompts, or a compressed history prefix.
                var key = Guid.NewGuid().ToString("N");
                projection ??= selected.ToArray();
                projection[i] = new UserChatMessage(key, Array.Empty<ChatAttachment>());
                (images ??= []).Add(new(key, file, message.Content, current, occurrence));
            }
        }
        var input = next(renderer, systemPrompt, projection ?? selected, modalities, omitted, context, dialect, toolBlocks, attachments, token);
        return images is null ? input : CompleteAsync(input, images, token);
    }

    private sealed record Selection(string Key, FileAttachment File, string Prompt, bool Current, ChatImageOccurrence Occurrence);

    private async ValueTask<ChatModelInput> CompleteAsync(ValueTask<ChatModelInput> pending, List<Selection> images, CancellationToken token)
    {
        var input = await pending.ConfigureAwait(false);
        var sent = new List<ChatImageOccurrence>(input.SentImages);
        for (var i = images.Count - 1; i >= 0; --i)
        {
            token.ThrowIfCancellationRequested();
            var item = images[i];
            var turn = input.History.Single(m => m.Role == AI.ChatRole.User && m.Contents is [AI.TextContent text] && text.Text == item.Key);
            turn.Contents.Clear();
            try
            {
                var file = item.File;
                if (!Prepared.TryGetValue(file, out var weak) || !weak.TryGetTarget(out var image))
                {
                    image = await ReadSnapshotAsync(file.Sha256, token).ConfigureAwait(false);
                    Prepared.AddOrUpdate(file, new(image));
                }
                turn.Contents.Add(new AI.DataContent(image.Bytes, image.MimeType));
                sent.Add(item.Occurrence);
            }
            catch (Exception error) when (!item.Current && error is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                turn.Contents.Add(new AI.TextContent("[Previous Framelet image unavailable]"));
            }
            turn.Contents.Add(new AI.TextContent(item.Prompt));
        }
        return new ChatModelInput(input.History, sent.ToArray());
    }

    // Never open a path supplied by an imported chat. Only use the host-managed immutable
    // snapshot, verifying its digest before reconstructing pixels for a subsequent turn.
    private async Task<ChatImage> ReadSnapshotAsync(string sha256, CancellationToken token)
    {
        if (sha256.Length != 64 || !sha256.All(char.IsAsciiHexDigit)) throw new InvalidDataException();
        var blob = await _blobs.QueryBlobAsync(sha256, token).ConfigureAwait(false);
        if (blob is null || BlobStorage.ResolveSnapshotPath(blob, "image/png") is not { } path) throw new FileNotFoundException();
        await using var source = File.OpenRead(path);
        if (source.Length is <= 0 or > BlobStorage.MaximumCopiedBlobSizeInBytes)
            throw new InvalidDataException();
        var digest = await SHA256.HashDataAsync(source, token).ConfigureAwait(false);
        if (!sha256.Equals(Convert.ToHexStringLower(digest), StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException();
        return await Task.Run(() => ChatImage.Read(path), token).ConfigureAwait(false);
    }

    public void Dispose() => _hook.Dispose();
}
