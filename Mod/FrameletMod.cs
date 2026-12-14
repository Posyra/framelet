using Everywhere.I18N;
using Everywhere.Modding.Abstractions;

namespace Posyra.Framelet;

/// <summary>Everywhere module entry. The host owns the lifetime of registered locale providers.</summary>
public sealed class FrameletMod : IMod, IAsyncDisposable
{
    private SettingsRegistration? _registration;

    public async ValueTask InitializeAsync(IModContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        context.Register(LocaleManager.RegisterProvider(typeof(FrameletMod).Assembly,
            static () => new ResourceManagerLocaleResourceProvider("Posyra.Framelet.I18N.Strings", typeof(FrameletMod).Assembly)));
        _registration = await SettingsRegistration.OpenAsync(context, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        if (_registration is not null) await _registration.DisposeAsync().ConfigureAwait(false);
        _registration = null;
    }
}
