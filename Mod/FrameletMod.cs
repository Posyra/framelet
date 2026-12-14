using Everywhere.I18N;
using Everywhere.Modding.Abstractions;

namespace Posyra.Framelet;

/// <summary>Everywhere module entry. The host owns the lifetime of registered locale providers.</summary>
public sealed class FrameletMod : IMod
{
    public ValueTask InitializeAsync(IModContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        context.Register(LocaleManager.RegisterProvider(typeof(FrameletMod).Assembly,
            static () => new ResourceManagerLocaleResourceProvider("Posyra.Framelet.I18N.Strings", typeof(FrameletMod).Assembly)));
        return ValueTask.CompletedTask;
    }
}
