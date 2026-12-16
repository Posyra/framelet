using System.Text.Json;
using System.Text.Json.Nodes;
using Everywhere.Common;
using Everywhere.Configuration;
using Everywhere.Configuration.Engine;
using Everywhere.Modding.Abstractions;
using Posyra.Framelet.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Posyra.Framelet;

internal sealed class SettingsRegistration : IAsyncDisposable
{
    private readonly SettingsEngine<FrameletSettings> _engine;
    private readonly Lock _gate = new();
    private IAsyncDisposable? _page;
    private Task? _disposal;

    private SettingsRegistration(SettingsEngine<FrameletSettings> engine) => _engine = engine;

    public FrameletSettings Settings => _engine.Settings;

    public static async Task<SettingsRegistration> OpenAsync(IModContext context, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var registry = context.Services.GetRequiredService<IModSettingsRegistry>();
        var json = new FrameletSettingsJsonSerializerContext(new JsonSerializerOptions { WriteIndented = true });
        var engine = await context.OpenSettingsAsync(
            new FrameletSettings(), new SemanticVersion(1), json.Options, new FrameletSettingsDescriptors(),
            cancellationToken: token).ConfigureAwait(false);

        var registration = new SettingsRegistration(engine);
        try
        {
            token.ThrowIfCancellationRequested();
            // The engine starts observing after loading. Commit defaults and any values clamped by the setters.
            var loaded = engine.Storage.CreateSnapshot();
            // 1.0 and 1.1 persisted Explain even when the user never touched the setting.
            // Migrate once. Keep non-default recipes and deliberately configured templates.
            const string promptRevision = "QuestionDefaultsRevision";
            var migrate = !loaded.ContainsKey(promptRevision);
            if (migrate && engine.Settings.DefaultRecipe == Recipe.Explain && string.IsNullOrWhiteSpace(engine.Settings.CustomQuestion))
                engine.Settings.DefaultRecipe = Recipe.Custom;
            // 1.4.0 wrote true even for untouched installs. Apply the new default once,
            // then honor the user's choice, including an explicit request to hide Chatlet.
            const string captureRevision = "ChatletCaptureRevision";
            var migrateCapture = !loaded.ContainsKey(captureRevision);
            if (migrateCapture) engine.Settings.ShouldHideChatlet = false;
            // Earlier versions materialized Mint even when the user never touched it.
            // Migrate only the default pair, once. All explicit overrides remain available.
            const string paletteRevision = "ClientPaletteRevision";
            var migratePalette = !loaded.ContainsKey(paletteRevision);
            if (migratePalette && engine.Settings is { Theme: ThemeChoice.System, Palette: PaletteChoice.Mint })
                engine.Settings.Palette = PaletteChoice.Everywhere;
            var accepted = JsonSerializer.SerializeToNode(engine.Settings, json.FrameletSettings)!.AsObject();
            if (migrate || migrateCapture || migratePalette || accepted.Any(property => !JsonNode.DeepEquals(property.Value, loaded[property.Key])))
            {
                engine.Storage.Edit(root =>
                {
                    if (migrate) root[promptRevision] = 1;
                    if (migrateCapture) root[captureRevision] = 1;
                    if (migratePalette) root[paletteRevision] = 1;
                    foreach (var (key, value) in accepted)
                        root[key] = value?.DeepClone();
                }, signalChange: true);
            }

            // The host calls this factory on the UI thread only when the Mod Details page is opened.
            registration._page = registry.Register(context, () =>
            {
                var items = engine.Settings.SettingsItems;
                foreach (var group in items.OfType<SettingsGroupItem>()) group.HeaderKey = group.GroupKey;
                return items;
            });
            context.Register(registration);
            return registration;
        }
        catch
        {
            await registration.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    public ValueTask DisposeAsync()
    {
        lock (_gate)
            return new ValueTask(_disposal ??= CloseAsync());
    }

    private async Task CloseAsync()
    {
        try
        {
            // The native handle detaches open editors on unload and skips the dispatcher on process exit.
            if (_page is not null) await _page.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            await _engine.DisposeAsync().ConfigureAwait(false);
        }
    }
}
