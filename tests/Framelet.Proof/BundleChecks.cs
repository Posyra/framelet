// Adapted for Framelet from Posyra/context-insight under Apache-2.0.
using System.Text.Json.Nodes;
using Everywhere.Modding.Abstractions;
using Everywhere.Modding.DevHost;
using Everywhere.Modding.Testing;
using Everywhere.ProcessIsolation.ModDevHost;
using Everywhere.Views;
using Posyra.Framelet.Core;
using Posyra.Framelet.Services;
using static Posyra.Framelet.Proof.PackageChecks;

namespace Posyra.Framelet.Proof;

/// <summary>Launches the installed platform executable with a disposable profile and no desktop side effects.</summary>
internal static class BundleChecks
{
    public static async Task RunAsync(string zip, Action<bool, string> check)
    {
        var folder = Path.GetDirectoryName(typeof(MainView).Assembly.Location)!;
        var executable = Environment.GetEnvironmentVariable("FRAMELET_HOST_EXECUTABLE") ?? (OperatingSystem.IsMacOS()
            ? Path.GetFullPath(Path.Combine(folder, "..", "MacOS", "Everywhere"))
            : Path.Combine(folder, OperatingSystem.IsWindows() ? "Everywhere.exe" : "Everywhere"));
        if (!File.Exists(executable)) throw new FileNotFoundException("Set FRAMELET_HOST_EXECUTABLE to a built host executable.", executable);
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var token = limit.Token;
        await using var service = new ModDevHostService();
        var previous = Environment.GetEnvironmentVariable("FRAMELET_UPGRADE_PACKAGE");
        var upgrade = !string.IsNullOrWhiteSpace(previous);
        var session = await service.LaunchAsync(new ModDevHostLaunchOptions
        {
            HostExecutablePath = executable, OnlyDevMods = true, IsHeadless = true,
            StartupTimeout = TimeSpan.FromSeconds(50), DevModPaths =
            [
                .. HostAssemblyBootstrap.GetStagedModPathsFromAssembly(typeof(BundleChecks).Assembly),
                upgrade ? previous! : zip
            ]
        }, token);
        var status = await session.GetStatusAsync(token);
        check(status.Mods.Any(m => m.Id == "everywhere.api" && m.State == ModState.Active),
            "platform dev host activates the official API in isolation");
        check(status.IsReady && status.IsHeadless && status.Mods.Any(m => m.Id == ModId && m.State == ModState.Active),
            $"platform dev host activates the packaged plugin ({status.Mods.FirstOrDefault(m => m.Id == ModId)?.Version})");
        if (upgrade)
        {
            // Exercise the old release's real persisted settings in this disposable profile.
            var settingsFile = Path.Combine(session.ProfileDirectory, "user", "mods-data", ModId, "settings.json");
            var pause = await session.SetModEnabledAsync(ModId, false, cancellationToken: token);
            if (!pause.IsSuccess || !File.Exists(settingsFile)) throw new InvalidOperationException("Old profile is missing mod settings.");
            // Seed the preview's documented on-disk layout, independently of any live clipboard.
            var favorites = new ClipboardFavorites(Path.GetDirectoryName(settingsFile)!);
            var swatch = Clip.Plain("#18A4A1");
            using var pixels = PixelChecks.Pattern(136, 82);
            var picture = Clip.Picture(pixels);
            favorites.Save(swatch);
            favorites.Save(picture);
            var settings = JsonNode.Parse(await File.ReadAllTextAsync(settingsFile, token))!.AsObject();
            settings["CaptureKey"] = "Ctrl+Shift+F8";
            settings["PinOpacity"] = 73;
            settings["IsCompactClipboard"] = true;
            settings["CanPersistHistory"] = false;
            settings["FutureSetting"] = "preserved";
            await File.WriteAllTextAsync(settingsFile, settings.ToJsonString(), token);
            var resume = await session.SetModEnabledAsync(ModId, true, cancellationToken: token);
            check(resume.IsSuccess, "the prior installation loads non-default settings before the upgrade");
            var update = await session.ImportOrReloadModAsync(zip, token);
            var changed = await session.GetStatusAsync(token);
            var old = status.Mods.Single(m => m.Id == ModId).Version;
            var current = changed.Mods.Single(m => m.Id == ModId);
            check(update.IsSuccess && !changed.IsRestartRequired && current.State == ModState.Active && !Equals(current.Version, old),
                $"the native host upgrades the previous installation ({old} to {current.Version}, {update.Status})");
            foreach (var reason in update.Diagnostics) Console.WriteLine("      " + reason);
            // Saving normalized defaults is debounced by the host. Disable flushes the
            // settings engine before we inspect the durable result, without a timing guess.
            var flush = await session.SetModEnabledAsync(ModId, false, cancellationToken: token);
            check(flush.IsSuccess, "the updated mod closes its settings engine cleanly");
            var (loaded, hasErrors) = favorites.Load(token);
            var image = loaded.SingleOrDefault(item => item.Id == picture.Id);
            check(!hasErrors && loaded.Any(item => item.Text == swatch.Text) && image is not null &&
                favorites.ReadOriginal(image, token).Png!.AsSpan().SequenceEqual(picture.Png),
                "the upgrade retains saved color and original PNG bytes independently of in-memory history");
            var migrated = JsonNode.Parse(await File.ReadAllTextAsync(settingsFile, token))!.AsObject();
            check(migrated["Palette"]?.GetValue<int>() == (int)Posyra.Framelet.Services.PaletteChoice.Everywhere &&
                migrated["ClientPaletteRevision"]?.GetValue<int>() == 1, "the old default color pair now follows the client");
            migrated["Palette"] = (int)Posyra.Framelet.Services.PaletteChoice.Mint;
            check(migrated["CaptureKey"]?.GetValue<string>() == "Ctrl+Shift+F8" && migrated["PinOpacity"]?.GetValue<int>() == 73 &&
                migrated["IsCompactClipboard"]?.GetValue<bool>() == true && migrated["FutureSetting"]?.GetValue<string>() == "preserved" &&
                migrated["CanPersistHistory"]?.GetValue<bool>() == false, "upgrade retains custom shortcuts, pin opacity, row density, privacy and unknown fields");
            check(migrated["IsLightweightClipboard"]?.GetValue<bool>() == true && migrated["ShouldDismissClipboard"]?.GetValue<bool>() == true &&
                migrated["ClipboardPopupRows"]?.GetValue<int>() == 7 && migrated["ShadeOtherDisplays"]?.GetValue<bool>() == true,
                "upgrade fills the missing popup and display settings without a reset");
            check(migrated["ShouldHideChatlet"]?.GetValue<bool>() == false && migrated["ChatletCaptureRevision"]?.GetValue<int>() == 1,
                "the previous release's serialized capture default migrates to include Chatlet");
            migrated["ShouldHideChatlet"] = true;
            await File.WriteAllTextAsync(settingsFile, migrated.ToJsonString(), token);
            var restored = await session.SetModEnabledAsync(ModId, true, cancellationToken: token);
            check(restored.IsSuccess, "the upgraded profile reopens after flushing normalized settings");
            var persist = await session.SetModEnabledAsync(ModId, false, cancellationToken: token);
            var saved = JsonNode.Parse(await File.ReadAllTextAsync(settingsFile, token))!.AsObject();
            check(persist.IsSuccess && saved["Palette"]?.GetValue<int>() == (int)Posyra.Framelet.Services.PaletteChoice.Mint,
                "a later explicit Mint selection survives another restart");
            check(persist.IsSuccess && saved["ShouldHideChatlet"]?.GetValue<bool>() == true,
                "a later explicit hide choice is not reset on restart");
            await session.SetModEnabledAsync(ModId, true, cancellationToken: token);
        }
        var stop = await session.SetModEnabledAsync(ModId, false, cancellationToken: token);
        check(stop.IsSuccess && !(await session.GetStatusAsync(token)).IsRestartRequired,
            $"platform dev host releases the mod without restarting ({stop.Status})");
        var start = await session.SetModEnabledAsync(ModId, true, cancellationToken: token);
        check(start.IsSuccess && (await session.GetStatusAsync(token)).Mods.Any(m => m.Id == ModId && m.State == ModState.Active),
            $"platform dev host reactivates the mod ({start.Status})");
        var result = await session.UninstallModAsync(ModId, cancellationToken: token);
        var uninstalled = await session.GetStatusAsync(token);
        check(result.IsSuccess && !uninstalled.IsRestartRequired && uninstalled.Mods.All(m => m.Id != ModId),
            $"platform dev host uninstalls the mod cleanly ({result.Status})");
        foreach (var reason in stop.Diagnostics.Concat(start.Diagnostics).Concat(result.Diagnostics)) Console.WriteLine("      " + reason);
        await service.StopSessionAsync(session.SessionId, token);
        check(session.HasExited && !Directory.Exists(session.ProfileDirectory), "platform dev host exits and removes its isolated profile");
    }
}
