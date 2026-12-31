using Microsoft.Extensions.DependencyInjection;
using Posyra.Framelet;
using Posyra.Framelet.Proof;
using Avalonia.Threading;
using Everywhere.Modding.Testing;

var output = Path.GetFullPath(args.Length > 0 ? args[0] : "proof-out");
Directory.CreateDirectory(output);
var profile = Directory.CreateTempSubdirectory("framelet-proof-");
Environment.SetEnvironmentVariable("EVERYWHERE_DATA_DIR", Path.Combine(profile.FullName, "data"));
Environment.SetEnvironmentVariable("EVERYWHERE_USER_DIR", Path.Combine(profile.FullName, "user"));
Environment.SetEnvironmentVariable("EVERYWHERE_CACHE_DIR", Path.Combine(profile.FullName, "cache"));
var checks = 0;
var failures = 0;
void Check(bool isOk, string name)
{
    checks++;
    Console.WriteLine((isOk ? "PASS  " : "FAIL  ") + name);
    if (!isOk)
    {
        failures++;
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true")
            Console.WriteLine("::error title=Framelet proof::" + name.Replace("%", "%25").Replace("\r", "%0D").Replace("\n", "%0A"));
    }
}

try
{
    if (args.Contains("--native-mac") || args.Contains("--native-desktop") || args.Contains("--native-overlay") || args.Contains("--native-layers"))
    {
        if (args.Contains("--native-layers")) LayerChecks.Run(Check);
        else if (args.Contains("--native-overlay")) OverlayChecks.Run(Check);
        else if (args.Contains("--native-mac")) MacShortcutChecks.Run(Check);
        else DesktopChecks.Run(Check);
        Console.WriteLine($"{checks} desktop checks, {failures} failures");
        return failures == 0 ? 0 : 1;
    }
    var version = typeof(FrameletMod).Assembly.GetName().Version?.ToString(3);
    var zip = Path.GetFullPath(Environment.GetEnvironmentVariable("FRAMELET_PROOF_PACKAGE") ??
        $"bin/Release/net11.0/{HostChecks.Id}-{version}.zip");
    if (args.Contains("--upgrade-only"))
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("FRAMELET_UPGRADE_PACKAGE")))
            throw new InvalidOperationException("Choose an earlier Framelet release with FRAMELET_UPGRADE_PACKAGE.");
        PackageChecks.Run(zip, version, Check);
        await BundleChecks.RunAsync(zip, Check);
        Console.WriteLine($"{checks} upgrade checks, {failures} failures");
        return failures == 0 ? 0 : 1;
    }
    if (args.Contains("--integration") || args.Contains("--bundle")) PackageChecks.Run(zip, version, Check);
    await using var desktop = new OfflineDesktop();
    await ModTestHost.RunAsync(async host =>
    {
        Check(host.Mods.IsAvailable("everywhere.api"), "the SDK stages and activates the bundled Everywhere API");
        Check(Dispatcher.UIThread.CheckAccess(), "isolated Everywhere UI thread");
        if (args.Contains("--chat-scroll")) { ChatScrollChecks.Run(Check); return; }
        if (args.Contains("--walkthrough")) { await Walkthrough.RecordAsync(host, output, Check); return; }
        if (args.Contains("--gigapage")) { LongPageChecks.Storage(Check, true); return; }
        if (args.Contains("--large-file")) { await LongPageChecks.LargeFileAsync(host.DataDirectory, Check); return; }
        if (args.Contains("--long-editor")) { await LongEditorChecks.RunAsync(host, output, Check); return; }
        if (args.Contains("--page")) { PageRenderChecks.Run(Check); return; }
        if (args.Contains("--long")) { LongPageChecks.Storage(Check); return; }
        if (args.Contains("--layout")) { ScrollLayoutChecks.Run(Check); return; }
        if (args.Contains("--overview")) { await OverviewChecks.RunAsync(host, output, Check); return; }
        if (args.Contains("--canvas")) { await CanvasChecks.RunAsync(host, output, Check); return; }
        if (args.Contains("--scroll")) { await ScrollChecks.RunAsync(host, output, Check); return; }
        if (args.Contains("--pin")) { await PinChecks.RunAsync(host, output, Check); return; }
        if (args.Contains("--hub")) { await HubChecks.RunAsync(host, output, Check); return; }
        if (args.Contains("--editor")) { await EditorChecks.RunAsync(host, output, Check); return; }
        if (args.Contains("--clipboard")) { await ClipboardChecks.RunAsync(host.DataDirectory, Check); return; }
        if (args.Contains("--picker-bench")) { await PickerBenchmark.RunAsync(host, output, Check); return; }
        if (args.Contains("--picker")) { await PickerChecks.RunAsync(host, output, Check); return; }
        if (args.Contains("--vision"))
        {
            await HandoffChecks.RunAsync(host, Check);
            await VisionChecks.RunAsync(host, Check);
            return;
        }
        await ThemeChecks.RunAsync(host, Check);
        if (args.Contains("--theme")) return;
        await desktop.CheckAsync(host, Check);
        await CaptureVisibilityChecks.RunAsync(host, desktop, Check);
        if (args.Contains("--lifetime")) { await HostChecks.RunAsync(host, zip, output, Check); return; }
        if (args.Contains("--capture")) return;
        PixelChecks.Run(Check);
        MarkChecks.Run(Check);
        if (args.Contains("--pixels")) return;
        StitchChecks.Run(Check);
        if (args.Contains("--stitch-stress")) { ScrollingFixtures.Stress(Check); return; }
        if (args.Contains("--stitch")) return;
        ShortcutChecks.Run(Check);
        await ClipboardChecks.RunAsync(host.DataDirectory, Check);
        Renders.Icon(output, Check);
        await AppearanceChecks.RunAsync(host, Check);
        await PickerChecks.RunAsync(host, output, Check);
        await CanvasChecks.RunAsync(host, output, Check);
        await EditorChecks.RunAsync(host, output, Check);
        await LongEditorChecks.RunAsync(host, output, Check);
        await OverviewChecks.RunAsync(host, output, Check);
        await PinChecks.RunAsync(host, output, Check);
        await ScrollChecks.RunAsync(host, output, Check);
        await HandoffChecks.RunAsync(host, Check);
        await VisionChecks.RunAsync(host, Check);
        await HubChecks.RunAsync(host, output, Check);
        await host.DrainUIAsync();
        if (args.Contains("--integration")) await HostChecks.RunAsync(host, zip, output, Check);
    }, new ModTestHostOptions
    {
        IsOnlyDevMods = true,
        ConfigureServices = services => services.AddSingleton<Everywhere.Interop.IScreenSelectionService, FixturePicker>()
            .AddSingleton(_ => desktop.CreateVisualService())
            .AddSingleton<Everywhere.Harness.IModelSessionFactory, OfflineVision>()
    });
    if (args.Contains("--bundle")) await BundleChecks.RunAsync(zip, Check);
}
catch (Exception ex) when (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true")
{
    // Expose a useful location even when a timeout aborts before Check() can
    // report an assertion. No profile paths, provider messages or input data.
    var failure = ex.GetBaseException();
    var frames = new System.Diagnostics.StackTrace(failure, true).GetFrames();
    var sites = frames.Where(frame => frame.GetFileLineNumber() > 0 &&
            frame.GetMethod()?.DeclaringType?.Assembly == typeof(Program).Assembly)
        .Select(frame => $"{Path.GetFileName(frame.GetFileName())} line {frame.GetFileLineNumber()}").Take(4);
    Console.WriteLine($"::error title=Framelet proof::{failure.GetType().Name} after {checks} checks at {string.Join(", ", sites)}");
    throw;
}
finally
{
    try { profile.Delete(true); } catch (IOException) { }
}
if (failures == 0 && args.Contains("--examples")) Renders.PublishExamples(output);
Console.WriteLine($"{checks} checks, {failures} failures");
return failures == 0 ? 0 : 1;
