// Adapted for Framelet from Posyra/context-insight under Apache-2.0.
using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;

namespace Posyra.Framelet.Proof;

internal static class PackageChecks
{
    public const string ModId = HostChecks.Id;

    public static void Run(string path, string? version, Action<bool, string> check)
    {
        using var zip = ZipFile.OpenRead(path);
        var files = zip.Entries.Select(e => e.FullName).ToHashSet(StringComparer.Ordinal);
        using var source = zip.GetEntry("mod.json")!.Open();
        using var json = JsonDocument.Parse(source);
        var root = json.RootElement;
        var mod = root.GetProperty("entry");
        var dependencies = mod.GetProperty("dependencies").EnumerateArray().ToArray();
        var api = dependencies.Single(d => !d.GetProperty("isOptional").GetBoolean());
        check(api.GetProperty("id").GetString() == "everywhere.api" &&
            api.GetProperty("version").GetString() == "[1.2.0,2.0.0-0)" &&
            api.GetProperty("assemblies").EnumerateArray().Single().GetString() == "Everywhere.Mods.Api" &&
            mod.GetProperty("hostVersion").GetString() == "[1.0.0-canary.20261231.46,2.0.0)",
            "the package requires Canary 46 and the built-in Everywhere API 1.2 sidebar contract");
        check(root.GetProperty("id").GetString() == ModId && root.GetProperty("version").GetString() == version &&
            mod.GetProperty("$type").GetString() == "universal" && mod.GetProperty("framework").GetString() == "net11.0" &&
            files.Contains(root.GetProperty("icon").GetString()!) && files.Contains(root.GetProperty("license").GetProperty("file").GetString()!),
            "package manifest declares a portable build and resolves its icon and license");
        check(zip.GetEntry("NOTICE") is { Length: > 100 }, "package includes project and source credits");
        const string author = "[Posyra](https://github.com/Posyra)";
        const string repository = "https://github.com/Posyra/framelet";
        check(root.GetProperty("author").GetString() == "Posyra" &&
            root.GetProperty("repository").GetProperty("url").GetString() == repository &&
            root.GetProperty("homepage").GetString() == repository + "#readme",
            "the author, repository and homepage identify the Posyra project");
        check(mod.GetProperty("type").GetString() == typeof(FrameletMod).FullName &&
            mod.GetProperty("assembly").GetString() == typeof(FrameletMod).Assembly.GetName().Name + ".dll" &&
            typeof(FrameletMod).Namespace == "Posyra.Framelet",
            "the package entry resolves to the declared Posyra namespace and assembly");
        var readme = root.GetProperty("readme");
        foreach (var (language, heading) in new[] { ("en", "# Framelet"), ("zh-hans", "# 帧贴") })
        {
            var entry = zip.GetEntry(readme.GetProperty(language).GetString()!);
            using var reader = entry is null ? null : new StreamReader(entry.Open());
            var guide = reader?.ReadToEnd();
            check(guide?.StartsWith(heading, StringComparison.Ordinal) == true && guide.Contains(author, StringComparison.Ordinal) &&
                !guide.Replace(author, string.Empty, StringComparison.Ordinal).Contains("](") &&
                !guide.Contains("<img", StringComparison.OrdinalIgnoreCase) && guide.Contains("Shift+F3") && guide.Contains("Ctrl+Shift+V") && guide.Contains("Everywhere"),
                $"{language} package guide credits Posyra and has no local links or HTML");
        }
        check(files.Where(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)).ToHashSet().SetEquals(
            ["Framelet.dll", "zh-Hans/Framelet.resources.dll"]), "package includes no host, platform or third-party DLLs");
        var examples = new[] { "home", "select", "editor", "ask", "pin", "clipboard" }
            .SelectMany(name => new[] { name + ".png", name + ".zh-Hans.png" }).Append("intro.png").Append("intro-dark.png");
        check(examples.All(name => zip.GetEntry("docs/images/" + name) is { Length: > 1024 }),
            "offline package contains both theme headers and all six examples in both languages");
        var resources = Names("Framelet.dll");
        check(new[] { "Capture", "Ask", "Pin" }.All(name => resources.Contains($"Posyra.Framelet.Workspace.{name}.svg")) &&
            !files.Any(file => file.EndsWith(".mp4") || file.EndsWith(".bgra")), "the mod embeds all three vectors and excludes the demonstration recording");
        check(resources.Contains("Posyra.Framelet.I18N.Strings.resources") && resources.Contains("Posyra.Framelet.Icon.svg") &&
            Names("zh-Hans/Framelet.resources.dll").Contains("Posyra.Framelet.I18N.Strings.zh-Hans.resources"),
            "compiled English and Chinese resource names match the host locale provider in the final ZIP");

        HashSet<string> Names(string file)
        {
            using var entry = zip.GetEntry(file)!.Open();
            using var contents = new MemoryStream();
            entry.CopyTo(contents);
            contents.Position = 0;
            using var pe = new PEReader(contents);
            check(!pe.ReadDebugDirectory().Any(e => e.Type is DebugDirectoryEntryType.CodeView or DebugDirectoryEntryType.EmbeddedPortablePdb),
                $"{file} publishes no local symbol paths or embedded debug sources");
            var metadata = pe.GetMetadataReader();
            if (file == "Framelet.dll")
            {
                var portal = metadata.AssemblyReferences.Select(metadata.GetAssemblyReference)
                    .Single(r => metadata.GetString(r.Name) == "Tmds.DBus.Protocol");
                check(portal.Version == new Version(0, 94, 1, 0),
                    "the universal assembly targets the common desktop portal ABI, including non-Linux hosts");
            }
            return metadata.ManifestResources.Select(handle => metadata.GetString(metadata.GetManifestResource(handle).Name))
                .ToHashSet(StringComparer.Ordinal);
        }
    }
}
