using System.Text.Json;
using Daoris.Copies;
using LibGit2Sharp;

namespace Daoris.Delivery;

public sealed record Gate(string Name, string Run, bool Heavy, int? Minutes);
public sealed record Readers(IReadOnlyList<string> Families, int? Minutes);

/// <summary>What a repository's `daoris.json` says of its delivery. Where `delivery` is absent: the line `main`, no push, no
/// readers and no generated paths (`delivery.generated`: globs that take the line's copy at a merge). `delivery.route`
/// (`<plugin>/<route>`) lands through a plugin's route rather than by a merge of Delivery's own.</summary>
public sealed record Declaration(string Line, bool Push, IReadOnlyList<Gate> Gates, Readers? Readers, PathGlobs Generated, string? Route = null)
{
    public const string File = "daoris.json";

    static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    sealed record Root(IReadOnlyList<Gate>? Gates, Section? Delivery);
    sealed record Section(string? Line, bool Push, Readers? Readers, IReadOnlyList<string>? Generated, string? Route);

    /// <summary>The requirements a candidate must pass, by name: each gate, then the reader where readers are declared. The owner is a requirement only where the home's risk record
    /// puts the landing to them (judged from the change's paths where it is known), never by this declaration.</summary>
    public IReadOnlyList<Need> Requirements => [.. Gates.Select(g => new Need(g.Name)), .. Readers is null ? [] : new[] { new Need("reader", Review: true) }];

    public static Declaration Parse(string? json)
    {
        var root = string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<Root>(json, Options);
        var delivery = root?.Delivery;
        return new Declaration(string.IsNullOrWhiteSpace(delivery?.Line) ? "main" : delivery.Line, delivery?.Push ?? false, root?.Gates ?? [],
            delivery?.Readers, PathGlobs.Parse(delivery?.Generated ?? []), string.IsNullOrWhiteSpace(delivery?.Route) ? null : delivery.Route);
    }

    /// <summary>The declaration at the head of the repository's main checkout.</summary>
    public static Declaration At(string mainPath) => Parse(Committed(mainPath));

    /// <summary>The text of the declaration committed at the head of the main checkout; null where none is committed.</summary>
    public static string? Committed(string mainPath)
    {
        using var repo = new Repository(mainPath);
        return (repo.Head.Tip?[File]?.Target as Blob)?.GetContentText();
    }
}
