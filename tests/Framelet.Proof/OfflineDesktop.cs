using System.IO.Pipelines;
using System.Reflection;
using Avalonia;
using Avalonia.Platform;
using Everywhere.Automation;
using Everywhere.Interop;
using Everywhere.Modding.Testing;
using Microsoft.Extensions.DependencyInjection;
using Posyra.Framelet.Core;
using Posyra.Framelet.Services;
using SkiaSharp;
using Everywhere.ProcessIsolation.Automation;
using Everywhere.ProcessIsolation.Rpc;

namespace Posyra.Framelet.Proof;

/// <summary>
/// The Mod SDK runs without a desktop automation process. Use the real AutomationHostSession
/// over two memory-only pipes so default capture exercises the full anchor and bitmap protocol.
/// This fixture never connects to another process and never requests a user's desktop.
/// </summary>
internal sealed class OfflineDesktop : IAsyncDisposable, IVisualElementBackend
{
    private readonly AutomationHostSession _automation;
    private readonly RpcConnection _client, _server;

    public OfflineDesktop()
    {
        var inbound = new Pipe();
        var outbound = new Pipe();
        var fixture = new RpcConnectionOptions { RequireHandshake = false };
        _server = new RpcConnection(new Duplex(inbound.Reader.AsStream(), outbound.Writer.AsStream()), true, fixture);
        _client = new RpcConnection(new Duplex(outbound.Reader.AsStream(), inbound.Writer.AsStream()), false, fixture);
        _automation = new AutomationHostSession(this);
        _automation.Bind(_server);
        _server.Start();
        _client.Start();
    }

    public ChatVisualService CreateVisualService()
    {
        // This single constructor is internal in the pinned SDK. Keep the adapter in tests.
        var constructor = typeof(ChatVisualService).GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance)
            .Single(c => c.GetParameters() is [{ ParameterType.Name: "IHostConnectionSource" }]);
        var source = DispatchProxy.Create(constructor.GetParameters()[0].ParameterType, typeof(ConnectionSource));
        ((ConnectionSource)source).Client = _client;
        return (ChatVisualService)constructor.Invoke([source]);
    }

    private PixelRect _screen = new(-640, -30, 640, 360);
    private PixelRect _window = new(-620, 0, 500, 300);
    private bool _unavailable;
    private VisualElementLocator _lastScreen;
    private int _activeImages;
    public Action? Sampling { get; set; }
    private readonly List<VisualElementQueryRequest> _queries = [];

    public VisualElementQueryResult? Query(VisualElementRetention retention, VisualElementLocator locator,
        VisualElementResolution resolution = VisualElementResolution.Direct, VisualElementQueryRequest? request = null)
    {
        if (_unavailable) return null;
        if (resolution == VisualElementResolution.Screen) _lastScreen = locator;
        var element = retention.Context.GetIdentityMap<string>(StringComparer.Ordinal).GetOrAdd(retention,
            resolution.ToString(), (Backend: this, Screen: resolution == VisualElementResolution.Screen),
            static (id, state) => new Surface(id, state.Backend, state.Screen));
        return element.Query(request ?? VisualElementQueryRequest.Default);
    }

    private sealed class Surface(VisualElementIdentity id, OfflineDesktop backend, bool screen) : VisualElement(id, screen ? "display" : "window")
    {
        protected override VisualElementQueryResult QueryCore(VisualElementQueryRequest query)
        {
            backend._queries.Add(query);
            var area = screen ? backend._screen : backend._window;
            return new(this, new VisualElementSnapshot(null, null, null, null, null, false, area, null, null),
                VisualElementFields.Bounds, VisualElementFields.None, null);
        }
        protected override IVisualElementCursor CreateEnumeratorCore(VisualElementRelation relation, VisualElementQueryRequest request,
            int offset, CancellationToken token) => EmptyVisualElementEnumerator.Shared;
        protected override Task<IVisualElementCapture> CaptureCoreAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            backend.Sampling?.Invoke();
            Interlocked.Increment(ref backend._activeImages);
            return Task.FromResult<IVisualElementCapture>(new Capture(backend, backend._screen));
        }
        protected override void ReleaseCore() { }
    }

    private sealed class Capture(OfflineDesktop backend, PixelRect desktop) : IVisualElementCapture
    {
        private readonly SKBitmap _bitmap = PixelChecks.Pattern(1280, 720);
        public PixelRect Bounds => desktop;
        public PixelFormat Format => PixelFormat.Bgra8888;
        public AlphaFormat AlphaFormat => AlphaFormat.Premul;
        public nint Data => _bitmap.GetPixels();
        public PixelSize Size => new(_bitmap.Width, _bitmap.Height);
        public int Stride => _bitmap.RowBytes;
        public void Dispose() { _bitmap.Dispose(); Interlocked.Decrement(ref backend._activeImages); }
    }

    public async Task CheckAsync(IModTestContext host, Action<bool, string> check)
    {
        var visual = host.Services.GetRequiredService<ChatVisualService>();
        var picker = (FixturePicker)host.Services.GetRequiredService<IScreenSelectionService>();
        var grabber = new DesktopCapture(visual, picker);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var frame = await grabber.SelectAsync(CaptureMode.Freeze, true, timeout.Token) ?? throw new InvalidOperationException("No screen.");
        using var pixels = frame.Pixels;
        using var expected = PixelChecks.Pattern(1280, 720);
        check(frame.Desktop == _screen && pixels.GetPixelSpan().SequenceEqual(expected.GetPixelSpan()) && picker.Last is null,
            "F1 freeze obtains the entire high-DPI image through the actual host RPC capture stream");
        check(frame.WindowHint == new Box(40, 60, 1000, 600), "top-level window bounds convert to source pixels through the host");
        var click = new PixelPoint(-138, 151);
        var moved = await grabber.SelectAsync(CaptureMode.Freeze, false, timeout.Token, click);
        using (moved?.Pixels)
            check(moved?.Desktop == _screen && _lastScreen == VisualElementLocator.FromPoint(click),
                "display switches use the clicked screen point even if the pointer moves afterward");
        var selection = new Region(_screen, new(0, 0, 1280, 720), new(113, 90, 312, 166));
        using var repeated = await grabber.AgainAsync(selection, timeout.Token);
        check(repeated.Width == 312 && repeated.Height == 166 && repeated.GetPixel(0, 0) == expected.GetPixel(113, 90) &&
            repeated.GetPixel(311, 165) == expected.GetPixel(424, 255), "repeat-area capture preserves the exact selected source pixels");
        _screen = new(0, 0, 960, 540);
        try { using var changed = await grabber.AgainAsync(selection, timeout.Token); check(false, "display changed"); }
        catch (UserNotice) { check(true, "changing the display layout aborts repeat-area capture"); }
        check(_queries.Count >= 4 && _queries.All(q => q.RequestedFields == VisualElementFields.Bounds) && _activeImages == 0,
            "screen capture asks for geometry only and returns every owned buffer to the host");
        _unavailable = true;
        try
        {
            var fallback = await grabber.SelectAsync(CaptureMode.Freeze, false, timeout.Token);
            using var restored = fallback?.Pixels;
            var manual = await grabber.SelectAsync(CaptureMode.Freeze, true, timeout.Token);
            using var frameWithoutAnchor = manual?.Pixels;
            check(manual is { Desktop: null } && frameWithoutAnchor is not null,
                "scrolling falls back to user-selected frames when a stationary region is unavailable");
            check(picker.Last == ScreenSelectionMode.Free && fallback is { Desktop: null },
                "a desktop without a screen anchor uses the host's interactive region picker");
        }
        finally { _unavailable = false; _screen = new(0, 0, 1280, 720); _window = new(80, 60, 620, 470); }
    }

    void IDisposable.Dispose() { }
    public async ValueTask DisposeAsync()
    {
        await _client.DisposeAsync();
        await _server.DisposeAsync();
        await _automation.DisposeAsync();
    }

    public class ConnectionSource : DispatchProxy
    {
        public RpcConnection Client { get; set; } = null!;
        protected override object? Invoke(MethodInfo? method, object?[]? args) => method?.Name switch
        {
            "GetConnectionAsync" => ValueTask.FromResult(Client),
            _ => throw new NotSupportedException(method?.Name)
        };
    }

    private sealed class Duplex(Stream reader, Stream writer) : Stream
    {
        public override bool CanRead => true;
        public override bool CanWrite => true;
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => writer.Flush();
        public override Task FlushAsync(CancellationToken token) => writer.FlushAsync(token);
        public override int Read(byte[] buffer, int offset, int count) => reader.Read(buffer, offset, count);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default) => reader.ReadAsync(buffer, token);
        public override void Write(byte[] buffer, int offset, int count) => writer.Write(buffer, offset, count);
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken token = default) => writer.WriteAsync(buffer, token);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        protected override void Dispose(bool disposing)
        {
            if (disposing) { reader.Dispose(); writer.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
