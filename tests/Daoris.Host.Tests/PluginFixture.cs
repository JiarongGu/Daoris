using System.Text.Json;
using Daoris.Extension;
using Daoris.Hal;
using Daoris.Kernel;

namespace Daoris.Host.Tests;

/// <summary>A home whose installed plugins a test writes in place, without an assembly.</summary>
public abstract class PluginFixture : HostFixture
{
    private protected static readonly Service Garden = new("garden", [], ["act.garden@1"], []);

    // An installed plugin without an assembly: the name of its folder finds its parts.
    private protected readonly Dictionary<string, IExtension[]> plugins = [];

    private protected HostRuntime WithPlugins() => WithDriver(policy.Backoff, new Extensions(home)
    {
        Inspect = folder => new(Path.GetFileName(folder), "1.0.0", "it.dll", "", NativePlugin.Extended(plugins[Path.GetFileName(folder)].Select(p => p.GetType()))),
        Open = file => plugins[Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(file)))!],
    });

    private protected async Task<string> Place(string name, params IExtension[] parts)
    {
        plugins[name] = parts;
        var folder = FilePath.Parse($"/plugins/{name}");
        await files.CreateFolderAsync(folder);
        await files.WriteWholeAsync(folder / "it.dll", Guid.NewGuid().ToByteArray());
        return folder.Text;
    }

    private protected async Task Install(string name, params IExtension[] parts)
    {
        host = WithPlugins();
        await host.Extensions.InstallAsync(await Place(name, parts));
    }

    private protected async Task<ExtensionEntry[]> Listed() => [.. JsonSerializer.Deserialize<ExtensionList>(
        (await Written(ExtensionProtocol.Listed)).Message.Body, Views.Messages.Json)!.Extensions];

    private protected static string Shape(ExtensionEntry e) => $"{e.Name} {e.State} {string.Join(' ', e.Parts.Select(p => p.Name is null ? p.Contract : $"{p.Contract}/{p.Name}"))}".TrimEnd();

    private protected async Task Joined(string group) { while ((await Written(Kinds.GroupJoin)).Message.Subject != group) { } }
}
