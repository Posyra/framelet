using Avalonia.Controls;
using Avalonia.Interactivity;
using CommunityToolkit.Mvvm.Messaging;
using Everywhere.Modding.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using Posyra.Framelet.Services;
using Posyra.Framelet.Views;

namespace Posyra.Framelet.Proof;

/// <summary>Observe the lease at acquisition, before the frozen editor has opened.</summary>
internal static class CaptureVisibilityChecks
{
    public static async Task RunAsync(IModTestContext host, OfflineDesktop desktop, Action<bool, string> check)
    {
        var settings = new FrameletSettings { Motion = MotionChoice.Off };
        await using var session = new FrameletSession(host.Services, settings, host.DataDirectory, default, NullLogger.Instance);
        var receiver = new object();
        string? active = null;
        string? sampled = null;
        var releases = 0;
        Window? editor = null;
        using var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
        {
            if (window is EditorWindow) editor = window;
        }, RoutingStrategies.Direct, true);
        WeakReferenceMessenger.Default.Register<object, Tuple<string, Action<IDisposable>>, string>(receiver, ChatletBridge.Conceal,
            (_, message) =>
            {
                active = message.Item1;
                message.Item2(new Lease(() => { releases++; active = null; }));
            });
        desktop.Sampling = () => sampled = Volatile.Read(ref active);
        try
        {
            check(!settings.ShouldHideChatlet, "a new Framelet profile includes both Chatlet surfaces");
            foreach (var hide in new[] { false, true })
            {
                settings.ShouldHideChatlet = hide;
                sampled = null;
                var before = releases;
                session.Capture(CaptureMode.Freeze, false);
                await AppearanceChecks.UntilAsync(host, () => !session.IsCapturing);
                check(sampled == (hide ? "framelet.capture" : "framelet.capture.visible") && editor?.IsVisible == true,
                    $"the selected Chatlet visibility is in effect while acquiring actual host pixels (hide={hide})");
                check(releases == before + 1 && active is null, "the capture releases Chatlet exactly once before editing");
                editor?.Close();
                editor = null;
            }
        }
        finally
        {
            desktop.Sampling = null;
            WeakReferenceMessenger.Default.UnregisterAll(receiver);
            editor?.Close();
        }
        check(ChatletBridge.BeginCapture(false) is null && ChatletBridge.BeginCapture(true) is null,
            "with no companion both capture choices proceed without a lease");
    }

    private sealed class Lease(Action release) : IDisposable
    {
        public void Dispose() => release();
    }
}
