using Everywhere.Chat;
using Everywhere.Configuration;
using Everywhere.I18N;
using Everywhere.Storage;
using Microsoft.Extensions.DependencyInjection;
using Posyra.Framelet.Core;
using static Posyra.Framelet.Core.Tr;

namespace Posyra.Framelet.Services;

/// <summary>The exact composer that requested an annotation, including an in-progress message edit.</summary>
internal sealed record DraftDestination(ChatNavigationSnapshot Navigation, ChatInputDraft Draft,
    Guid? EditNodeId, ChatMessageNode Tail, int TailIndex)
{
    public static DraftDestination Capture(IChatContextManager chats)
    {
        var snapshot = chats.CaptureNavigationSnapshot();
        var path = snapshot.Context.Data.SelectedNodes;
        var input = snapshot.Context.Input;
        return new(snapshot, input.ActiveDraft, input.Edit?.NodeId, path[^1], path.Count - 1);
    }

    public bool IsCurrent(IChatContextManager chats)
    {
        if (Navigation.WasSwitching || chats.CaptureNavigationSnapshot() != Navigation) return false;
        var context = Navigation.Context;
        if (context.Data.IsDisposed || context.Data.Metadata.IsArchived || context.Input.Edit?.NodeId != EditNodeId ||
            !ReferenceEquals(context.Input.ActiveDraft, Draft)) return false;
        // Streaming, tool output and inline steers can extend the same turn. A different
        // branch, a newer turn or a retargeted edit must not inherit a pending attachment.
        var path = context.Data.SelectedNodes;
        return path.Count > TailIndex && path[TailIndex] == Tail && path[^1].Turn == Tail.Turn;
    }

    public void Check(IChatContextManager chats, PersistentState state)
    {
        if (!IsCurrent(chats))
            throw new UserNotice(Of("对话、分支或编辑目标已改变，未添加附件。请在目标对话中重试。",
                "The chat, branch or edit changed. Nothing was attached. Try again in the intended chat."));
        if (Draft.AttachmentsSource.Count >= state.MaxChatAttachmentCount)
            throw new UserNotice(Of("当前草稿的附件已满，请先移除一个附件。", "The draft is full. Remove an attachment first."));
    }

    public async Task AppendAsync(IServiceProvider services, Clip image, int limit, CancellationToken token, Func<bool> canAttach, bool skipDuplicate = false)
    {
        var chats = services.GetRequiredService<IChatContextManager>();
        var state = services.GetRequiredService<PersistentState>();
        Check(chats, state);
        var bytes = await Task.Run(() => AskEverywhere.Prepare(image, limit), token);
        await AddPngAsync(services, bytes, token, canAttach, skipDuplicate);
    }

    public Task PasteImageAsync(IServiceProvider services, byte[] png, CancellationToken token, Func<bool> current,
        Func<CancellationToken, Task<bool>> verifyContent)
    {
        if (png.Length > BlobStorage.MaximumCopiedBlobSizeInBytes)
            throw new UserNotice(Of("图片超过附件大小上限，请先缩小图片。", "The image exceeds the attachment limit. Resize it first."));
        return AddPngAsync(services, png, token, current, true, verifyContent);
    }

    private async Task AddPngAsync(IServiceProvider services, byte[] bytes, CancellationToken token, Func<bool> canAttach,
        bool skipDuplicate, Func<CancellationToken, Task<bool>>? verifyContent = null)
    {
        var chats = services.GetRequiredService<IChatContextManager>();
        var state = services.GetRequiredService<PersistentState>();
        token.ThrowIfCancellationRequested();
        Check(chats, state);
        if (!canAttach()) throw new UserNotice(Of("附件已不可用，请重新选择。", "This attachment is no longer available. Choose again."));
        // Hashing a memory stream and opening the host's SQLite connection can both
        // complete synchronously. Keep those operations off the input dispatcher.
        var storage = services.GetRequiredService<IBlobStorage>();
        using var stream = new MemoryStream(bytes, writable: false);
        var blob = await Task.Run(() => storage.StorageBlobAsync(stream, "image/png", cancellationToken: token), token);
        token.ThrowIfCancellationRequested();
        if (verifyContent is not null && (!canAttach() || !await verifyContent(token).WaitAsync(token)))
            throw new UserNotice(Of("粘贴目标或剪贴板已改变，未添加图片。", "The destination or clipboard changed. No image was added."));
        token.ThrowIfCancellationRequested();
        Check(chats, state);
        if (!canAttach()) throw new UserNotice(Of("附件已不可用，请重新选择。", "This attachment is no longer available. Choose again."));
        if (skipDuplicate && Draft.AttachmentsSource.Items.OfType<FileAttachment>().Any(f => f.Sha256 == blob.Sha256))
            throw new UserNotice(Of("草稿中已有这张图片。", "This image is already attached."));
        // The draft stays entirely host-owned. Never set its text, strategy or approval state.
        var file = new FileAttachment(new DirectLocaleKey(Title), blob.LocalPath, blob.Sha256, blob.MimeType);
        if (!Draft.TryAddAttachment(file, state.MaxChatAttachmentCount))
            throw new UserNotice(Of("当前草稿的附件已满，请先移除一个附件。", "The draft is full. Remove an attachment first."));
    }
}

internal sealed partial class FrameletSession
{
    public void CaptureAttachment(bool scroll)
    {
        if (IsCapturing || !Settings.ShowChatTools) return;
        Run(async token =>
        {
            var chats = _services.GetRequiredService<IChatContextManager>();
            var draft = DraftDestination.Capture(chats);
            draft.Check(chats, _services.GetRequiredService<PersistentState>());
            await CaptureAsync(scroll ? CaptureMode.Freeze : Settings.Capture, false, false, scroll,
                Settings.DelaySeconds, token, null, draft);
        });
    }
}
