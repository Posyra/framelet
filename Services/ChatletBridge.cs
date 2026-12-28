using System.Runtime.Loader;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Messaging;
using Everywhere.Messages;

namespace Posyra.Framelet.Services;

/// <summary>Optional rendezvous across isolated mod contexts. No pixels, file paths, or chat text on the bus.</summary>
internal static class ChatletBridge
{
    internal const string Actions = "posyra.framelet/actions/v1";
    internal const string Present = "posyra.chatlet/present/v1";
    internal const string Conceal = "posyra.chatlet/conceal/v1";

    internal static void Reveal(Guid chat, bool isDraft, ChatPresentation presentation)
    {
        // An admitted draft or turn is never retried when a presentation receiver fails.
        var accepted = false;
        var action = (isDraft ? "framelet.draft" : "framelet.ask") + (presentation switch
        {
            ChatPresentation.Bubble => ".bubble", ChatPresentation.Full => ".full",
            ChatPresentation.Capsule => ".capsule", _ => ""
        });
        try
        {
            using var scope = AssemblyLoadContext.EnterContextualReflection(null);
            WeakReferenceMessenger.Default.Send(Tuple.Create(chat, action, new Action(() => accepted = true)), Present);
        }
        catch (Exception error) when (error is not OutOfMemoryException) { /* Optional peer may be unloading. */ }
        if (!accepted) WeakReferenceMessenger.Default.Send(new CloakChatWindowMessage(false));
    }

    internal static IDisposable? BeginCapture(bool hide) => HoldBubble(hide ? "framelet.capture" : "framelet.capture.visible");
    internal static IDisposable? BeginHistory() => HoldBubble("framelet.history");

    private static IDisposable? HoldBubble(string intent)
    {
        IDisposable? lease = null;
        try
        {
            // The caller holds only a UI lifetime. No clipboard data or editor text crosses the bus.
            using var scope = AssemblyLoadContext.EnterContextualReflection(null);
            WeakReferenceMessenger.Default.Send(Tuple.Create(intent, new Action<IDisposable>(handle =>
            {
                if (lease is null) lease = handle;
                else handle.Dispose();
            })), Conceal);
        }
        catch (Exception error) when (error is not OutOfMemoryException) { /* The local action can still proceed. */ }
        return lease;
    }
}

internal sealed partial class FrameletSession
{
    // Restrict requests to existing UI entry points. Never accept a destination, prompt or a send operation.
    private void FromChatlet(string command, Action accepted)
    {
        if (!Dispatcher.UIThread.CheckAccess() || _isStopping || _lifetime.IsCancellationRequested) return;
        if (command == "can-pin-usage") { if (CanPinFromChat) accepted(); return; }
        if (!Settings.AllowChatletActions) return;
        if (command == "can-pin-reply") { if (CanPinFromChat) accepted(); return; }
        if (command == "probe") { accepted(); return; }
        if (command == "can-attach-history") { if (CanAttachHistory) accepted(); return; }
        if (command == "attach-history" && !CanAttachHistory) return;
        if (command == "can-attach") { if (Settings.ShowChatTools) accepted(); return; }
        if (command is "attach" or "attach-scroll" && !Settings.ShowChatTools) return;
        if (command == "can-repeat") { if (CanRepeat) accepted(); return; }
        if (IsCapturing || command is not ("ask" or "capture" or "scroll" or "clipboard" or "repeat" or "attach" or "attach-scroll" or "attach-history") ||
            command == "repeat" && !CanRepeat) return;
        using var scope = AssemblyLoadContext.EnterContextualReflection(null);
        switch (command)
        {
            case "ask": Capture(Settings.Capture, false, ask: true); break;
            case "attach": CaptureAttachment(false); break;
            case "attach-history": AttachHistory(); break;
            case "attach-scroll": CaptureAttachment(true); break;
            case "capture": Capture(Settings.Capture, false); break;
            case "scroll": Capture(CaptureMode.Freeze, false, scroll: true); break;
            case "clipboard": EditClipboard(); break;
            case "repeat": Run(token => RepeatAsync(false, token)); break;
        }
        accepted();
    }
}
