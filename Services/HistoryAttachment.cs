using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Everywhere.Chat;
using Everywhere.Configuration;
using Everywhere.I18N;
using Microsoft.Extensions.DependencyInjection;
using Posyra.Framelet.Core;
using Posyra.Framelet.Ui;
using Posyra.Framelet.Views;
using Tabler.Avalonia;
using static Posyra.Framelet.Core.Tr;

namespace Posyra.Framelet.Services;

/// <summary>Only a deliberately selected value enters the draft. No history index, file or live clipboard reference survives.</summary>
internal sealed class HistoryAttachment : IModAttachmentHandler
{
    public string LocalTypeId => "clipboard";

    public static ModAttachment Create(string type, Clip item)
    {
        if (item.Kind == ClipKind.Image || item.Text is not { Length: > 0 and <= Clip.MaxTextLength } text || string.IsNullOrWhiteSpace(text))
            throw new UserNotice(Of("请选择有内容的记录。", "Choose a non-empty item."));
        var color = item.Kind == ClipKind.Color;
        var title = color ? text.Trim() : Of($"帧贴 · {text.Length:N0} 字符", $"Framelet · {text.Length:N0} characters");
        // The host's default model projection uses this same immutable snapshot with or
        // without a registered handler. Avoid duplicating up to 256k characters in JSON.
        return new ModAttachment(new DirectLocaleKey(title), type, color ? TablerIconKind.ColorSwatch : TablerIconKind.ClipboardText,
            fallbackPrompt: text, deduplicationKey: item.Id);
    }

    public Control? CreateContent(ModAttachment attachment, ModAttachmentViewContext viewContext)
    {
        if (attachment.PayloadVersion != 1 || attachment.FallbackPrompt is not { Length: > 0 and <= Clip.MaxTextLength } text)
            return null;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        if (Clip.TryColor(text, out var color))
            row.Children.Add(new Border { Width = 15, Height = 15, Background = Kit.Brush(color), CornerRadius = new CornerRadius(4) });
        else row.Children.Add(new TablerIcon { Kind = TablerIconKind.ClipboardText, Size = 15 });
        var length = Math.Min(text.Length, 96);
        if (length < text.Length && char.IsHighSurrogate(text[length - 1])) length--;
        var label = text[..length].ReplaceLineEndings(" ").Replace('\t', ' ').Trim();
        row.Children.Add(new TextBlock
        {
            Text = label.Length == 0 ? attachment.ToString() : label, FontSize = 12, MaxWidth = 126,
            TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center
        });
        return row.Named("HistoryAttachment");
    }
}

internal sealed partial class FrameletSession
{
    public bool CanAttachHistory => !_isStopping && Settings.ShowChatTools && Clipboard.IsEnabled && _historyType is not null;

    public void AttachHistory()
    {
        if (!CanAttachHistory || IsCapturing) return;
        Run(async token =>
        {
            var chats = _services.GetRequiredService<IChatContextManager>();
            var draft = DraftDestination.Capture(chats);
            draft.Check(chats, _services.GetRequiredService<PersistentState>());
            await ChooseAsync(ClipAction.Attach, false, token, draft);
        });
    }

    private async Task AddHistoryAsync(DraftDestination target, Clip item, CancellationToken token)
    {
        bool Current() => CanAttachHistory && Clipboard.CanAttach(item);
        if (!Current() || _historyType is not { } type) return;
        var chats = _services.GetRequiredService<IChatContextManager>();
        var state = _services.GetRequiredService<PersistentState>();
        target.Check(chats, state);
        if (item.Kind == ClipKind.Image)
        {
            var original = await Clipboard.OriginalAsync(item, token);
            token.ThrowIfCancellationRequested();
            if (Current()) await target.AppendAsync(_services, original, Settings.AiMaxSide, token, Current, skipDuplicate: true);
            return;
        }
        if (!target.Draft.TryAddAttachment(HistoryAttachment.Create(type, item), state.MaxChatAttachmentCount))
            throw new UserNotice(Of("草稿中已有这条记录。", "This item is already attached."));
    }
}
