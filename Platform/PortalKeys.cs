using Avalonia.Input;
using Avalonia.Threading;
using Tmds.DBus.Protocol;
using static Posyra.Framelet.Platform.DesktopPortal;

namespace Posyra.Framelet.Platform;

/// <summary>A Wayland desktop grants a subset of requested bindings and owns the final accelerator choice.</summary>
internal sealed class PortalKeys : IDisposable
{
    private const string Api = "org.freedesktop.portal.GlobalShortcuts";
    private readonly DBusConnection _bus = new(DBusAddress.Session ?? throw new PlatformNotSupportedException("No session bus."));
    private IDisposable? _signal;
    private volatile bool _isDisposed;

    public async Task<HashSet<string>> RegisterAsync(Dictionary<string, (Key Key, string Title, Action Callback)> actions, CancellationToken token)
    {
        await _bus.ConnectAsync().AsTask().WaitAsync(token).ConfigureAwait(false);
        var created = await RequestAsync(null, actions, token).ConfigureAwait(false);
        var session = created["session_handle"].GetString();
        var signal = await _bus.AddMatchAsync(new MatchRule
        {
            Sender = Destination, Path = PortalPath, Type = MessageType.Signal, Interface = Api, Member = "Activated"
        }, static (message, _) =>
        {
            var reader = message.GetBodyReader();
            return (Session: reader.ReadObjectPath().ToString(), Action: reader.ReadString());
        }, notice =>
        {
            if (_isDisposed || !notice.HasValue || notice.Value.Session != session || !actions.TryGetValue(notice.Value.Action, out var binding)) return;
            Dispatcher.UIThread.Post(binding.Callback);
        }, emitOnCapturedContext: false, flags: ObserverFlags.None, state: null).ConfigureAwait(false);
        _signal = signal;
        if (_isDisposed) { signal.Dispose(); token.ThrowIfCancellationRequested(); }
        var bound = await RequestAsync(session, actions, token).ConfigureAwait(false);
        var granted = new HashSet<string>(StringComparer.Ordinal);
        if (bound.TryGetValue("shortcuts", out var entries))
            for (var i = 0; i < entries.Count; i++) granted.Add(entries.GetItem(i).GetItem(0).GetString());
        return granted;
    }

    private Task<Dictionary<string, VariantValue>> RequestAsync(string? session,
        Dictionary<string, (Key Key, string Title, Action Callback)> actions, CancellationToken token)
    {
        return DesktopPortal.SendAsync(_bus, nonce => Request(session, actions, nonce), token);
    }

    private MessageBuffer Request(string? session, Dictionary<string, (Key Key, string Title, Action Callback)> actions, string nonce)
    {
        using var writer = _bus.GetMessageWriter();
        writer.WriteMethodCallHeader(destination: Destination, path: PortalPath, @interface: Api,
            member: session is null ? "CreateSession" : "BindShortcuts", signature: session is null ? "a{sv}" : "oa(sa{sv})sa{sv}");
        var options = new Dictionary<string, VariantValue> { ["handle_token"] = nonce };
        if (session is null) options["session_handle_token"] = nonce;
        else
        {
            writer.WriteObjectPath(session);
            var list = writer.WriteArrayStart(DBusType.Struct);
            foreach (var (id, binding) in actions)
            {
                writer.WriteStructureStart();
                writer.WriteString(id);
                writer.WriteDictionary(new Dictionary<string, VariantValue>
                {
                    ["description"] = "Framelet · " + binding.Title, ["preferred_trigger"] = binding.Key.ToString()
                });
            }
            writer.WriteArrayEnd(list);
            writer.WriteString(string.Empty);
        }
        writer.WriteDictionary(options);
        return writer.CreateMessage();
    }

    public void Dispose()
    {
        if (_isDisposed) return;
        _isDisposed = true;
        _signal?.Dispose();
        // Disconnecting the dedicated session bus owner drops all of its pending requests and grants.
        _bus.Dispose();
    }
}
