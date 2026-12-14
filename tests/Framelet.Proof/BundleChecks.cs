// Adapted for Framelet from Posyra/context-insight under Apache-2.0.
using Everywhere.Modding.Abstractions;
using Everywhere.Modding.DevHost;
using Everywhere.ProcessIsolation.ModDevHost;
using Everywhere.Views;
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
            StartupTimeout = TimeSpan.FromSeconds(50), DevModPaths = [upgrade ? previous! : zip]
        }, token);
        var status = await session.GetStatusAsync(token);
        check(status.IsReady && status.IsHeadless && status.Mods.Any(m => m.Id == ModId && m.State == ModState.Active),
            $"platform dev host activates the packaged plugin ({status.Mods.FirstOrDefault(m => m.Id == ModId)?.Version})");
        if (upgrade)
        {
            var update = await session.ImportOrReloadModAsync(zip, token);
            var changed = await session.GetStatusAsync(token);
            var old = status.Mods.Single(m => m.Id == ModId).Version;
            var current = changed.Mods.Single(m => m.Id == ModId);
            check(update.IsSuccess && !changed.IsRestartRequired && current.State == ModState.Active && !Equals(current.Version, old),
                $"the native host upgrades the previous installation ({old} to {current.Version}, {update.Status})");
            foreach (var reason in update.Diagnostics) Console.WriteLine("      " + reason);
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
