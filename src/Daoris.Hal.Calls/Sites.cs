using System.Text.Json.Serialization;

namespace Daoris.Hal.Protocol;

/// <summary>Another system on this machine that a start can name in its `site`, by the id a setting keeps and the name a person reads.</summary>
public sealed record ProgramSite(string Id, string Name);

/// <summary>The system Daoris runs on, by name, and the others beside it (`proc.sites@1`).</summary>
public sealed record ProgramSites(string Here, IReadOnlyList<ProgramSite> Others);

/// <summary>One folder both systems reach: as Daoris names it, and as the site does.</summary>
public sealed record SharedFolder(string Host, string Site);

/// <summary>How a site names what Daoris names, read with the site's own environment. Every record, setting and message keeps Daoris's spelling.
/// A path is put in the site's where it is handed to a program there, and taken back where that program reports one.</summary>
public sealed record SitePaths(string Id, string Home, IReadOnlyList<SharedFolder> Roots)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Name { get; init; }
    /// <summary>What a person is told it is, since its id says nothing to them.</summary>
    [JsonIgnore] public string Called => Name ?? Id;

    /// <summary>The path as a program at the site opens it, or none where the site does not reach it.</summary>
    public string? ToSite(string path) => Roots.Select(root => Under(path, root.Host, StringComparison.OrdinalIgnoreCase) is { } rest
        ? Joined(root.Site, rest) : null).FirstOrDefault(found => found is not null);

    /// <summary>The path a program at the site names, as Daoris opens it. One that is not whole is left as it is.</summary>
    public string ToHost(string path) => !path.StartsWith('/') ? path
        : Roots.Where(root => Under(path, root.Site, StringComparison.Ordinal) is not null).MaxBy(root => root.Site.Length) is { } holding
            ? Joined(holding.Host, Under(path, holding.Site, StringComparison.Ordinal)!) : path;

    /// <summary>`~` and `~/…` as a shell there reads them. Its owner writes a home so, and no program expands it.</summary>
    public string Expand(string value) => value == "~" ? Home : value.StartsWith("~/", StringComparison.Ordinal) ? Home.TrimEnd('/') + value[1..] : value;

    // A root is given without its last separator, so a name that only begins alike is not under it.
    static string? Under(string path, string root, StringComparison names) => !path.StartsWith(root, names) ? null
        : path.Length == root.Length ? "" : path[root.Length] == '/' ? path[(root.Length + 1)..] : null;

    static string Joined(string root, string rest) => rest.Length == 0 && root.Length > 0 && !root.EndsWith(':') ? root : $"{root}/{rest}";
}
