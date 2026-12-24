using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;

namespace Daoris.Map;

/// <summary>What was read of a registered repository, as it stood registered then.</summary>
public sealed record Snapshot(Repository Repository, Covered Coverage, MapDeclaration Declaration, IReadOnlyList<string> Kinds, IReadOnlyList<FileRead> Files)
    : ProjectRead(Coverage, Declaration, Kinds, Files)
{
    // The record is read through the one constructor.
    internal static Snapshot Of(Repository repository, ProjectRead read) => new(repository, read.Coverage, read.Declaration, read.Kinds, read.Files);
}

/// <summary>One fold over registrations, snapshots and corrections, for Map, Work, Views and any other reader of the record. Give it every fact whose kind is in
/// <see cref="Watched"/>, in order. No question opens a repository.</summary>
public sealed class RepositoryMap
{
    public static readonly IReadOnlySet<string> Watched = new HashSet<string>
        { ConfigurationProtocol.Loaded, ConfigurationProtocol.Changed, MapProtocol.Scanned, MapProtocol.Corrected };

    internal Repository[] Registered { get; private set; } = [];
    internal Dictionary<string, Snapshot> Kept { get; } = [];
    readonly List<Correction> history = [];
    // By workspace. A missing one denotes the unnamed workspace, never a wildcard.
    readonly Dictionary<string, ProjectMap> maps = [];

    /// <summary>Whether the fact changed anything here.</summary>
    public bool Apply(Message message)
    {
        switch (message.Kind)
        {
            case ConfigurationProtocol.Loaded or ConfigurationProtocol.Changed:
                var body = JsonElement.Parse(message.Body);
                if (!body.TryGetProperty("repositories", out var listing)) return false;
                var next = listing.Deserialize<Repository[]>(MapProtocol.Json)!;
                if (Registered.SequenceEqual(next)) return false;
                Registered = next;
                foreach (var name in Kept.Keys.ToArray())
                    if (!next.Contains(Kept[name].Repository)) Kept.Remove(name);
                break;
            case MapProtocol.Scanned:
                foreach (var snapshot in JsonSerializer.Deserialize<Snapshot[]>(message.Body, MapProtocol.Json)!)
                    if (Registered.Contains(snapshot.Repository)) Kept[snapshot.Repository.Name] = snapshot;
                break;
            case MapProtocol.Corrected:
                history.Add(JsonSerializer.Deserialize<Correction>(message.Body, MapProtocol.Json)!);
                break;
            default: return false;
        }
        maps.Clear();
        return true;
    }

    public IEnumerable<string> Repositories => Registered.Select(r => r.Name);
    public Repository Registration(string name) => Registered.First(r => r.Name == name);

    internal bool InWorkspace(string name, IEnumerable<string> places)
    {
        if (Registered.FirstOrDefault(r => r.Name == name) is not { } repo) return false;
        var workspace = places.FirstOrDefault(p => p.StartsWith(Scope.Workspace("").Name, StringComparison.Ordinal));
        return workspace == (repo.Workspace is null ? null : Scope.Workspace(repo.Workspace).Name);
    }

    /// <summary>Whom a change reaches, for a request about a repository of that workspace. None for a repository that is not there.</summary>
    public MapReport? Impact(string name, string? workspace, string brief) =>
        InWorkspace(name, new Place(workspace).Names) ? Full(name, brief) : null;

    /// <summary>One page of a repository's dependencies, as the door answers it. <see cref="Full"/> has all of them.</summary>
    public MapReport? Report(string name, string? brief = null, int page = 0, int locationPage = 0) =>
        Full(name, brief)?.Slice(page, _ => locationPage);

    public MapReport ForList(string name, int page, Func<EdgeKey, int> locations) =>
        Full(name)!.Slice(page, locations, includeSurfaces: false);

    public MapReport? Full(string name, string? brief = null)
    {
        if (Registered.FirstOrDefault(r => r.Name == name) is not { } repo) return null;
        if (!maps.TryGetValue(repo.Workspace ?? "", out var map))
            maps[repo.Workspace ?? ""] = map = new(Registered.Where(r => r.Workspace == repo.Workspace)
                .Select(r => Kept.GetValueOrDefault(r.Name) ?? ProjectRead.None(r.Name)), history);
        return map.Report(name, brief);
    }
}
