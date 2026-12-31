using System.Text.Json;
using Everywhere.Chat;
using Everywhere.Configuration;
using Posyra.Framelet.Services;
using Posyra.Framelet.Core;
using Everywhere.I18N;
using Everywhere.Modding.Testing;
using Everywhere.Views;
using Microsoft.Extensions.DependencyInjection;

namespace Posyra.Framelet.Proof;

internal static class HostChecks
{
    public const string Id = "posyra.framelet";

    public static async Task RunAsync(IModTestContext host, string zip, string output, Action<bool, string> check)
    {
        var file = Path.Combine(host.GetModDataDirectory(Id), "settings.json");
        await File.WriteAllTextAsync(file, """{"Version":"1.0.0","FutureOption":42,"ShouldHideChatlet":true,"MaxScrollFrames":2,"DefaultRecipe":0,"PinOpacity":1000,"UndoLimit":-9,"Theme":-1}""");
        var result = await host.ModManager.ImportZipAsync(zip);
        foreach (var diagnostic in result.Diagnostics) Console.WriteLine(diagnostic);
        check(host.Mods.IsAvailable(Id), $"real host imports and activates Release ZIP ({result.Status})");
        if (!host.Mods.IsAvailable(Id)) return;
        CheckSettings(host, check);
        var windows = await HubChecks.ExercisePackageAsync(host, check);
        var busyStop = await host.ModManager.SetEnabledAsync(Id, false);
        foreach (var diagnostic in busyStop.Diagnostics) Console.WriteLine(diagnostic);
        check(windows.Active == 0 && !host.ModManager.IsRestartRequired && busyStop.Diagnostics.Count == 0,
            $"active previews, pins and editors retire on disable ({windows.Active} remaining, {busyStop.Status})");
        var fresh = await host.ModManager.SetEnabledAsync(Id, true);
        check(host.Mods.IsAvailable(Id) && fresh.Diagnostics.Count == 0, "desktop actions are available again after a busy unload");
        if (!host.Mods.IsAvailable(Id)) return;
        await HubChecks.CheckRestoredFavoriteAsync(host, check);
        var ready = await host.ModManager.SetEnabledAsync(Id, false);
        var handlers = host.Services.GetRequiredService<IModAttachmentRegistry>();
        check(ready.Diagnostics.Count == 0 && !handlers.TryGetHandler(Id + ":clipboard", out _),
            "a hot disable removes the history attachment handler");
        var favorites = new ClipboardFavorites(host.GetModDataDirectory(Id));
        favorites.Save(Clip.Plain(ChatToolChecks.SelectedText));
        favorites.Save(Clip.Plain("#146C94"));
        using (var sample = PixelChecks.Pattern(190, 118)) favorites.Save(Clip.Picture(sample));
        var restarted = await host.ModManager.SetEnabledAsync(Id, true);
        check(restarted.Diagnostics.Count == 0 && handlers.TryGetHandler(Id + ":clipboard", out _),
            "a new activation can render restored clipboard attachments");
        using (HostViewServices.Install(host)) await ChatToolChecks.RunAsync(host, output, check);
        await ShowcaseChecks.RunAsync(host, output, check);
        var registry = host.Services.GetRequiredService<IModSettingsRegistry>();
        var stop = await host.ModManager.SetEnabledAsync(Id, false);
        foreach (var diagnostic in stop.Diagnostics) Console.WriteLine(diagnostic);
        check(!host.ModManager.IsRestartRequired && stop.Diagnostics.Count == 0 && registry.CreateView(Id) is null,
            $"release unloads and unhooks settings without restart ({stop.Status})");
        var start = await host.ModManager.SetEnabledAsync(Id, true);
        check(host.Mods.IsAvailable(Id) && start.Diagnostics.Count == 0, "re-enable re-registers the mod");
        var header = await SidebarHeaderChecks.OpenAsync(host, check);
        var again = await host.ModManager.SetEnabledAsync(Id, false);
        header.Dispose();
        check(!host.ModManager.IsRestartRequired && again.Diagnostics.Count == 0, "a second disable cycle releases the collectible context");
        using var persisted = JsonDocument.Parse(await File.ReadAllTextAsync(file));
        var data = persisted.RootElement;
        check(data.GetProperty("DefaultRecipe").GetInt32() == (int)Posyra.Framelet.Services.Recipe.Custom &&
            data.GetProperty("QuestionDefaultsRevision").GetInt32() == 1,
            "a persisted legacy Explain default migrates to the empty custom box exactly once");
        check(!data.GetProperty("ShouldHideChatlet").GetBoolean() && data.GetProperty("ChatletCaptureRevision").GetInt32() == 1,
            "the persisted Chatlet capture default migrates and survives multiple restarts");
        check(data.GetProperty("ClientPaletteRevision").GetInt32() == 1 && data.GetProperty("Palette").GetInt32() == (int)Posyra.Framelet.Services.PaletteChoice.Everywhere,
            "a fresh profile inherits the client accent after two unloads");
        check(data.GetProperty("FutureOption").GetInt32() == 42 && data.GetProperty("PinOpacity").GetInt32() == 100 &&
            data.GetProperty("UndoLimit").GetInt32() == 4 && data.GetProperty("Theme").GetInt32() == 0 &&
            data.GetProperty("IsLightweightClipboard").GetBoolean() && data.GetProperty("ShouldDismissClipboard").GetBoolean() &&
            !data.GetProperty("CanPersistHistory").GetBoolean(), "settings clamp invalid values, retain unknown fields and default to memory only");
    }

    private static void CheckSettings(IModTestContext host, Action<bool, string> check)
    {
        var registry = host.Services.GetRequiredService<IModSettingsRegistry>();
        var view = registry.CreateView(Id) as SettingsItemsControl;
        var groups = view?.ItemsSource?.OfType<SettingsGroupItem>().ToArray() ?? [];
        var items = groups.SelectMany(g => g.Children ?? []).ToArray();
        check(groups.Length == 9 && items.Length >= 89, $"native settings expose {items.Length} controls across {groups.Length} groups");
        check(items.All(i => i.HeaderKey is not DynamicLocaleKey { Key: "Framelet_MaxScrollFrames" }),
            "imported legacy capture counts have no effect on the native scroll settings");
        check(items.All(i => i.HeaderKey is DynamicLocaleKey { Key: string key } &&
            LocaleManager.TryGetString(key, LocaleName.ZhHans, out var zh) && !string.IsNullOrWhiteSpace(zh) &&
            LocaleManager.TryGetString(key, LocaleName.En, out var en) && !string.IsNullOrWhiteSpace(en)),
            "all native preference labels resolve through both language providers");
    }
}
