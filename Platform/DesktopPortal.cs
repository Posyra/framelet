using Posyra.Framelet.Core;
using SkiaSharp;
using Tmds.DBus.Protocol;

namespace Posyra.Framelet.Platform;

/// <summary>Wait for the response signal on the caller's unique request path before issuing the portal method.</summary>
internal static class DesktopPortal
{
    public const string Destination = "org.freedesktop.portal.Desktop";
    public const string PortalPath = "/org/freedesktop/portal/desktop";
    public static bool IsWayland => OperatingSystem.IsLinux() && (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")) ||
        string.Equals(Environment.GetEnvironmentVariable("XDG_SESSION_TYPE"), "wayland", StringComparison.OrdinalIgnoreCase));

    public static async Task<Dictionary<string, VariantValue>> SendAsync(DBusConnection bus, Func<string, MessageBuffer> request, CancellationToken token)
    {
        var nonce = "framelet_" + Guid.NewGuid().ToString("N");
        var client = bus.UniqueName?.TrimStart(':').Replace('.', '_') ?? throw new InvalidOperationException("Missing bus name.");
        var reply = new TaskCompletionSource<Dictionary<string, VariantValue>>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var subscription = await bus.AddMatchAsync(new MatchRule
        {
            Type = MessageType.Signal, Path = $"{PortalPath}/request/{client}/{nonce}", Sender = Destination,
            Interface = "org.freedesktop.portal.Request", Member = "Response"
        }, static (message, _) =>
        {
            var reader = message.GetBodyReader();
            return (Status: reader.ReadUInt32(), Data: reader.ReadDictionaryOfStringToVariantValue());
        }, result =>
        {
            if (result.IsCompletion) reply.TrySetException(new IOException("The portal connection closed."));
            else if (result.HasValue && result.Value.Status == 0) reply.TrySetResult(result.Value.Data);
            else reply.TrySetException(new UnauthorizedAccessException("Desktop declined the request."));
        }, emitOnCapturedContext: false, flags: ObserverFlags.EmitOnConnectionClosed | ObserverFlags.EmitOnReaderFailed, state: null).ConfigureAwait(false);
        await bus.CallMethodAsync(request(nonce)).WaitAsync(token).ConfigureAwait(false);
        return await reply.Task.WaitAsync(token).ConfigureAwait(false);
    }

    public static async Task<SKBitmap?> ScreenshotAsync(CancellationToken token)
    {
        using var bus = new DBusConnection(DBusAddress.Session ?? throw new NotSupportedException("No session bus."));
        await bus.ConnectAsync().AsTask().WaitAsync(token).ConfigureAwait(false);
        try
        {
            var answer = await SendAsync(bus, nonce =>
            {
                using var message = bus.GetMessageWriter();
                message.WriteMethodCallHeader(destination: Destination, path: PortalPath, @interface: "org.freedesktop.portal.Screenshot",
                    member: "Screenshot", signature: "sa{sv}");
                message.WriteString(string.Empty);
                message.WriteDictionary(new Dictionary<string, VariantValue> { ["handle_token"] = nonce, ["interactive"] = true });
                return message.CreateMessage();
            }, token).ConfigureAwait(false);
            if (!answer.TryGetValue("uri", out var entry) || !Uri.TryCreate(entry.GetString(), UriKind.Absolute, out var uri) ||
                !uri.IsFile || !string.IsNullOrEmpty(uri.Host)) throw new InvalidDataException("No local screenshot was provided.");
            await using var file = File.OpenRead(uri.LocalPath);
            if (file.Length is < 1 or > Pixels.MaxBytes) throw new InvalidDataException("Oversized screenshot.");
            var bytes = new byte[(int)file.Length];
            await file.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
            return Pixels.Decode(bytes);
        }
        catch (UnauthorizedAccessException) { return null; }
    }
}
