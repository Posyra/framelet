using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Everywhere.Views;

namespace Posyra.Framelet.Ui;

/// <summary>One disposable observer per mod activation. A palette never owns an application or a window.</summary>
internal sealed class ClientTheme : IDisposable
{
    private static readonly List<WeakReference<Kit>> Palettes = [];
    private readonly Application? _app = Application.Current;
    private readonly AppearanceManager? _manager = Manager;
    private bool _queued, _disposed;

    private static AppearanceManager? Manager
    {
        get
        {
            try { return AppearanceManager.Shared; }
            catch (InvalidOperationException) { return null; } // Standalone preview without the host dictionaries.
        }
    }

    public static bool Dark => Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
    public static Color? Accent => Manager?.EffectiveAccentColor;

    public ClientTheme()
    {
        if (_app is null) return;
        _app.ActualThemeVariantChanged += Queue;
        ((IResourceHost)_app).ResourcesChanged += ResourcesChanged;
        if (_manager is not null) _manager.AccentColorChanged += AccentChanged;
    }

    public static void Track(Kit kit)
    {
        if (Palettes.Count >= 16) Palettes.RemoveAll(entry => !entry.TryGetTarget(out _));
        Palettes.Add(new WeakReference<Kit>(kit));
    }

    private void ResourcesChanged(object? sender, ResourcesChangedEventArgs e) => Queue(sender, EventArgs.Empty);
    private void AccentChanged(object? sender, Color color) => Queue(sender, EventArgs.Empty);

    private void Queue(object? sender, EventArgs e)
    {
        if (_disposed) return;
        if (!Dispatcher.UIThread.CheckAccess()) { Dispatcher.UIThread.Post(() => Queue(null, EventArgs.Empty)); return; }
        if (_queued) return;
        _queued = true;
        // A theme or global accent edit publishes several dictionaries. Resolve them
        // together before painting and leave selection, composition and popups intact.
        Dispatcher.UIThread.Post(() =>
        {
            _queued = false;
            if (_disposed) return;
            for (var i = Palettes.Count - 1; i >= 0; i--)
            {
                if (Palettes[i].TryGetTarget(out var kit)) kit.SyncTheme();
                else Palettes.RemoveAt(i);
            }
        }, DispatcherPriority.Render);
    }

    public void Dispose()
    {
        if (_disposed || _app is null) return;
        _disposed = true;
        _app.ActualThemeVariantChanged -= Queue;
        ((IResourceHost)_app).ResourcesChanged -= ResourcesChanged;
        if (_manager is not null) _manager.AccentColorChanged -= AccentChanged;
    }

    internal static Color Read(string key, ThemeVariant variant, Color fallback)
    {
        if (Application.Current?.TryGetResource(key, variant, out var value) != true) return fallback;
        return value switch
        {
            Color color => color,
            ISolidColorBrush brush => Color.FromArgb((byte)Math.Round(brush.Opacity * brush.Color.A), brush.Color.R, brush.Color.G, brush.Color.B),
            _ => fallback
        };
    }
}
