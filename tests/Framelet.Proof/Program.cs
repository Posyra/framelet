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
    if (!isOk) failures++;
}

try
{
    await ModTestHost.RunAsync(async host =>
    {
        Check(Dispatcher.UIThread.CheckAccess(), "isolated EveryWhere UI thread");
        PixelChecks.Run(Check);
        Renders.Icon(output, Check);
        await host.DrainUIAsync();
    });
}
finally
{
    try { profile.Delete(true); } catch (IOException) { }
}
Console.WriteLine($"{checks} checks, {failures} failures");
return failures == 0 ? 0 : 1;
