using Everywhere.Chat;
using Everywhere.Configuration;
using Everywhere.I18N;
using Everywhere.Storage;
using Microsoft.Extensions.DependencyInjection;
using Posyra.Framelet.Core;
using static Posyra.Framelet.Core.Tr;

namespace Posyra.Framelet.Services;

/// <summary>The exact composer that requested an annotation, including an in-progress message edit.</summary>
internal sealed record DraftDestination(ChatNavigationSnapshot Navigation, ChatInputDraft Draft)
{
    public static DraftDestination Capture(IChatContextManager chats)
    {
        var snapshot = chats.CaptureNavigationSnapshot();
        return new(snapshot, snapshot.Context.Input.ActiveDraft);
    }

    public void Check(IChatContextManager chats, PersistentState state)
    {
        var now = chats.CaptureNavigationSnapshot();
        if (Navigation.WasSwitching || now.WasSwitching || now.Version != Navigation.Version ||
            now.Context != Navigation.Context || now.Context.Data.IsDisposed || now.Context.Data.Metadata.IsArchived ||
            !ReferenceEquals(now.Context.Input.ActiveDraft, Draft))
            throw new UserNotice(Of("对话或编辑目标已改变，未添加附件。请在目标对话中重试。",
                "The chat or edit changed. Nothing was attached. Try again in the intended chat."));
        if (Draft.AttachmentsSource.Count >= state.MaxChatAttachmentCount)
            throw new UserNotice(Of("当前草稿的附件已满，请先移除一个附件。", "The draft is full. Remove an attachment first."));
    }

    public async Task AppendAsync(IServiceProvider services, Clip image, int limit, CancellationToken token, Func<bool>? canAttach = null)
    {
        var chats = services.GetRequiredService<IChatContextManager>();
        var state = services.GetRequiredService<PersistentState>();
        Check(chats, state);
        var bytes = await Task.Run(() => AskEverywhere.Prepare(image, limit), token);
        using var stream = new MemoryStream(bytes, writable: false);
        var blob = await services.GetRequiredService<IBlobStorage>().StorageBlobAsync(stream, "image/png", cancellationToken: token);
        token.ThrowIfCancellationRequested();
        Check(chats, state);
        if (canAttach is not null)
        {
            if (!canAttach()) return;
            if (Draft.AttachmentsSource.Items.OfType<FileAttachment>().Any(f => f.Sha256 == blob.Sha256))
                throw new UserNotice(Of("草稿中已有这张图片。", "This image is already attached."));
        }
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
