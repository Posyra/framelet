using System.Reflection;
using System.Runtime.Loader;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Platform;
using Avalonia.Threading;
using Everywhere.Interop;

namespace Posyra.Framelet.Platform;

/// <summary>One prepared, non-activating editor route for the lifetime of a history picker.</summary>
internal sealed class PickerInput(Window window, IWindowHelper helper, Action lost) : IDisposable
{
    private IWindowInputCapture? _lease;
    private bool _prepared;
    private bool _disposed;
    public IWindowInputCapture? Capture => _lease;
    public bool IsComposing => _lease?.IsComposing == true;
    public bool IsDelegated => _lease?.IsActive == true;

    public static IWindowImpl CreateWindow(bool usePanel)
    {
        if (usePanel && OperatingSystem.IsMacOS())
        {
            // Avalonia.Native is shipped only in macOS hosts. Resolve the host's public factory
            // here so the single Linux-built ZIP has no platform-specific assembly reference.
            try
            {
                var native = AssemblyLoadContext.Default.LoadFromAssemblyName(new AssemblyName("Avalonia.Native"));
                var factory = native.GetType("Avalonia.Native.AvaloniaNativeWindowFactory", throwOnError: true)!;
                var options = native.GetType("Avalonia.Native.AvaloniaNativePanelOptions", throwOnError: true)!;
                var settings = Activator.CreateInstance(options);
                if (options.GetProperty("IsNonActivating") is { CanWrite: true } property)
                {
                    property.SetValue(settings, true);
                    if (factory.GetMethod("CreatePanel", [options])?.Invoke(null, [settings]) is IWindowImpl panel) return panel;
                }
            }
            catch (Exception error) when (error is not OutOfMemoryException) { /* Ordinary window fallback below. */ }
        }
        return PlatformManager.CreateWindow();
    }

    // Windows' first CoreWindow must be created before the interaction requesting capture.
    // Use a never-shown peer at idle. No keyboard input, search control or clipboard is accessed.
    public static void PrepareWindowsHost(IWindowHelper helper)
    {
        if (!OperatingSystem.IsWindows()) return;
        var peer = new Window { ShowActivated = false, ShowInTaskbar = false };
        try
        {
            helper.SetWindowProperties(peer, WindowInputMode.NonActivatingTextInput);
            helper.TryPrepareInput(peer);
        }
        catch (Exception error) when (error is not OutOfMemoryException) { /* Optional platform support. */ }
        finally { peer.Close(); }
    }

    public void Prepare()
    {
        Dispatcher.UIThread.VerifyAccess();
        try
        {
            helper.SetWindowProperties(window, WindowInputMode.NonActivatingTextInput, layer: WindowLayer.Overlay);
            _prepared = helper.TryPrepareInput(window);
        }
        catch (Exception error) when (error is not OutOfMemoryException) { _prepared = false; }
        window.ShowActivated = !_prepared;
        if (!_prepared) RestoreNormalInput();
    }

    public void Begin(Func<bool> focus)
    {
        if (_disposed || !window.IsVisible) return;
        if (_prepared)
        {
            try
            {
                window.UpdateLayout();
                _lease = helper.TryCaptureInput(window);
                if (_lease is { IsActive: true } capture)
                {
                    capture.Lost += Lost;
                    if (focus() && IsDelegated) return;
                }
            }
            catch (Exception error) when (error is not OutOfMemoryException) { /* Restore the ordinary IME. */ }
            Release();
            window.FocusManager?.Focus(null);
            RestoreNormalInput();
            _prepared = false;
        }
        if (!window.IsActive) helper.BringToForeground(window);
        focus();
    }

    private void RestoreNormalInput()
    {
        try { helper.SetWindowProperties(window, WindowInputMode.Normal); }
        catch (Exception error) when (error is not OutOfMemoryException) { window.Focusable = true; }
    }

    private void Lost(object? sender, EventArgs args)
    {
        if (_disposed || sender != _lease) return;
        Release();
        lost();
    }

    private void Release()
    {
        if (_lease is not { } lease) return;
        _lease = null;
        lease.Lost -= Lost;
        lease.Dispose();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Release();
    }
}
