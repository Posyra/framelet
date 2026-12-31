using System.Runtime.Loader;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Messaging;
using Everywhere.Chat;
using Everywhere.I18N;
using Everywhere.Messages;
using Everywhere.Modding.Abstractions;
using Everywhere.Mods.Api;
using Everywhere.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Posyra.Framelet.Services;
using Posyra.Framelet.Ui;
using Posyra.Framelet.Views;

namespace Posyra.Framelet;

/// <summary>One desktop session, one navigation item and one native settings registration per activation.</summary>
public sealed class FrameletMod : IMod, IAsyncDisposable
{
    private IModContext? _context;
    private SettingsRegistration? _registration;
    private FrameletSession? _session;
    private ChatTools? _chat;
    private IDisposable? _sidebarInset;
    private Hub? _hub;
    private ShowcaseMount? _showcase;
    private IAsyncDisposable? _route;
    private IClassicDesktopStyleApplicationLifetime? _desktop;
    private Task? _shutdown;

    public async ValueTask InitializeAsync(IModContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _context = context;
        context.Register(LocaleManager.RegisterProvider(typeof(FrameletMod).Assembly,
            static () => new ResourceManagerLocaleResourceProvider("Posyra.Framelet.I18N.Strings", typeof(FrameletMod).Assembly)));
        _registration = await SettingsRegistration.OpenAsync(context, cancellationToken).ConfigureAwait(false);
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            using var framework = AssemblyLoadContext.EnterContextualReflection(null);
            cancellationToken.ThrowIfCancellationRequested();
            var services = context.Services;
            var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(context.ModId);
            _session = new FrameletSession(services, _registration.Settings, context.DataDirectory, context.Stopping, logger);
            var registry = services.GetRequiredService<IModAttachmentRegistry>();
            var handler = new HistoryAttachment();
            context.Register(registry.Register(context, handler));
            _session.Start(registry.GetTypeId(context, handler.LocalTypeId));
            if (EverywhereApi.TryGetChat(out var chat))
            {
                _chat = new ChatTools(chat, _session);
                _chat.Start();
                _sidebarInset = SidebarHeaderInset.Attach(chat, AttachmentSidebar.TabId);
            }
            if (services.GetService<MainViewModel>() is { } main)
            {
                _hub = new Hub(context.ModId, _session, () => main.NavigateTo(MainViewNavigateMessage.ToMod(context.ModId)));
                _route = main.RegisterNavigationItem(_hub);
                _showcase = new ShowcaseMount(context, logger, _registration.Settings);
            }
            WeakReferenceMessenger.Default.Register<FrameletMod, LocaleChangedMessage>(this,
                static (mod, _) => Dispatcher.UIThread.Post(() =>
                {
                    mod._hub?.Rebuild();
                    mod._showcase?.Relocalize();
                }));
            _desktop = Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
            if (_desktop is not null) _desktop.Exit += Exit;
        });
    }

    private void Exit(object? sender, ControlledApplicationLifetimeExitEventArgs args)
    {
        // Native leases and timers must be released while the desktop dispatcher is still alive.
        _shutdown ??= StopDesktopAsync(true);
    }

    private async Task StopDesktopAsync(bool exiting)
    {
        using var framework = AssemblyLoadContext.EnterContextualReflection(null);
        if (_desktop is not null) _desktop.Exit -= Exit;
        _desktop = null;
        WeakReferenceMessenger.Default.UnregisterAll(this);
        _sidebarInset?.Dispose();
        _sidebarInset = null;
        _chat?.Dispose();
        _chat = null;
        _hub?.Dispose();
        _hub = null;
        try
        {
            if (_session is not null) await _session.DisposeAsync();
        }
        finally
        {
            _session = null;
            if (_showcase is not null) await _showcase.DisposeAsync();
            _showcase = null;
            if (!exiting && _route is not null) await _route.DisposeAsync();
            _route = null;
            Brand.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_context is not { } context) return;
        _context = null;
        try
        {
            var exiting = context.StopReason == ModStopReason.Exit;
            if (!exiting || Dispatcher.UIThread.CheckAccess())
                await Dispatcher.UIThread.InvokeAsync(() => _shutdown ??= StopDesktopAsync(exiting));
            else if (_shutdown is { IsCompleted: true } completed) await completed.ConfigureAwait(false);
        }
        finally
        {
            if (_registration is not null) await _registration.DisposeAsync().ConfigureAwait(false);
            _registration = null;
        }
    }
}
