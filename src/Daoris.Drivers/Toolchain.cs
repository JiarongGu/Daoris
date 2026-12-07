using Daoris.Kernel;

namespace Daoris.Drivers;

/// <summary>What `toolchain.json` records for one kind of agent: the package, the version, and where its program is (a path relative to the
/// home, or absolute). `Cli` is the agent's own command line program from the same install; `Previous` is the version kept for a rollback.</summary>
public sealed record ToolEntry(string Package, string Version, string Path, string? Cli = null, ToolEntry? Previous = null);

/// <summary>The programs the agents run, as the home records them (`toolchain.json`, one entry per kind). It is read at every call, so a
/// switch is seen by the next start of a running host. Installing and switching are `ToolchainUpdater`'s.</summary>
public sealed class Toolchain(string home)
{
    const string Record = "toolchain";

    readonly FileStore store = new(home);

    /// <summary>Where installs live: `toolchain/<kind>/<version>/` inside the home.</summary>
    public string Folder => System.IO.Path.Combine(home, "toolchain");

    public IReadOnlyDictionary<string, ToolEntry> All() => store.Read<Dictionary<string, ToolEntry>>(Record) ?? [];

    public ToolEntry? Entry(AgentId kind) => All().GetValueOrDefault(kind.Value);

    public string? Program(AgentId kind) => Entry(kind) is { } entry ? Full(entry.Path) : null;

    public string? Cli(AgentId kind) => Entry(kind)?.Cli is { } cli ? Full(cli) : null;

    internal string Full(string path) => System.IO.Path.GetFullPath(path, home);

    /// <summary>A path as the record keeps it: relative to the home where it lies inside, else as it is.</summary>
    internal string Kept(string path)
    {
        var relative = System.IO.Path.GetRelativePath(home, path);
        // Outside is a real parent step or another root; a name that merely begins with dots ("..odd") is inside.
        var outside = relative == ".." || relative.StartsWith("../", StringComparison.Ordinal) || relative.StartsWith("..\\", StringComparison.Ordinal)
            || System.IO.Path.IsPathRooted(relative);
        return outside ? path : relative.Replace('\\', '/');
    }

    internal void Set(AgentId kind, ToolEntry entry)
    {
        using var held = store.Lock(Record, TimeSpan.FromSeconds(10));
        var all = new Dictionary<string, ToolEntry>(All()) { [kind.Value] = entry };
        store.Write(Record, all);
    }
}
