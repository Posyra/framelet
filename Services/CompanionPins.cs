using System.Runtime.Loader;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Messaging;
using Everywhere.Chat;
using Everywhere.Views;
using Microsoft.Extensions.DependencyInjection;
using Posyra.Framelet.Core;
using static Posyra.Framelet.Core.Tr;

namespace Posyra.Framelet.Services;

internal sealed partial class FrameletSession
{
    private bool CanPinFromChat => Dispatcher.UIThread.CheckAccess() && !_isStopping && !_lifetime.IsCancellationRequested &&
        Settings.AllowCompanionPins && Settings.CanPinText;

    private void RegisterPins()
    {
        WeakReferenceMessenger.Default.Register<FrameletSession, Tuple<Guid, Guid, Action>, string>(this,
            "posyra.framelet/pin-reply/v1", static (session, request) => session.PinAnswer(request.Item1, request.Item2, request.Item3));
        WeakReferenceMessenger.Default.Register<FrameletSession, Tuple<Guid, long, long, bool, Action>, string>(this,
            "posyra.framelet/pin-usage/v1", static (session, request) =>
                session.PinReading(request.Item1, request.Item2, request.Item3, request.Item4, request.Item5));
    }

    public void PinVisibleAnswer(TurnFooterPresentationRow row)
    {
        if (!CanPinFromChat || !Settings.ShowChatTools) return;
        var current = _services.GetRequiredService<IChatContextManager>().Current;
        if (current.Data.IsDisposed || current.Presentation.GetUserTurnNode(row) is not { } node ||
            current.Data.SelectedTurns.FirstOrDefault(t => t.UserNode == node) is not { } turn) return;
        if (row.State.IsBusy || !TryPinAnswer(current, turn, static () => { }))
            Tell(Of("这条回答还没有可固定的正文。", "This reply has no finished text to pin yet."));
    }

    // The sender identifies a turn. Resolve just the final, visible answer from the active
    // native projection. Never put draft text, reasoning or serialized tool output on the bus.
    private void PinAnswer(Guid chat, Guid turn, Action accepted)
    {
        if (!CanPinFromChat || !Settings.AllowChatletActions) return;
        var current = _services.GetRequiredService<IChatContextManager>().Current;
        if (current.Data.IsDisposed || current.Data.Metadata.Id != chat || current.IsBusy ||
            current.Data.SelectedTurns.FirstOrDefault(t => t.Id == turn) is not { } selected) return;
        TryPinAnswer(current, selected, accepted);
    }

    private bool TryPinAnswer(RootChatContext current, ChatTurn selected, Action accepted)
    {
        var projection = current.Presentation;
        var text = string.Join("\n\n", projection.Rows.OfType<AssistantTextOutputPresentationRow>()
            .Where(row => row.IsFinal && projection.GetUserTurnNode(row) == selected.UserNode)
            .Select(row => row.TextSpan.Content).Where(value => !string.IsNullOrWhiteSpace(value)));
        if (string.IsNullOrWhiteSpace(text)) return false;
        OpenNote(text, accepted);
        return true;
    }

    private void PinReading(Guid chat, long used, long capacity, bool reported, Action accepted)
    {
        if (!CanPinFromChat || used < 0 || capacity < 0 || _services.GetRequiredService<IChatContextManager>().Current.Data.Metadata.Id != chat) return;
        var ratio = capacity > 0 ? $"  ·  {(double)used / capacity:P1}" : "";
        var numbers = capacity > 0 ? $"{used:N0} / {capacity:N0}" : $"{used:N0}";
        var source = reported ? Of("服务商上报", "Reported") : Of("估算", "Estimated");
        OpenNote(Of("上下文占用", "Context usage") + ratio + "\n" + numbers + " tokens\n" + source + $"  ·  {DateTimeOffset.Now:HH:mm}", accepted);
    }

    private void OpenNote(string text, Action accepted)
    {
        using var scope = AssemblyLoadContext.EnterContextualReflection(null);
        Run(token => Board.AddAsync(Clip.Plain(text), token));
        accepted();
    }
}
