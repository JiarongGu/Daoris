using System.Text.Json;
using Daoris.Copies;
using LibGit2Sharp;

namespace Daoris.Delivery;

/// <summary>A check of a result: a command run in the candidate's copy (`Run`, keyed by the tree) or a role whose seat reads the change (`Role`, keyed by the
/// change); exactly one of the two is set.</summary>
public sealed record Check(string Name, string? Run, string? Role, bool Heavy, int? Minutes);

/// <summary>A declaration Daoris will not read: the old form, or a check that is neither a command nor a role. Its message says what to do.</summary>
public sealed class DeclarationRefused(string message) : Exception(message);

/// <summary>What a repository's `daoris.json` says of its delivery. Where `delivery` is absent: the line `main`, no push, no
/// checks and no generated paths (`delivery.generated`: globs that take the line's copy at a merge). `delivery.route`
/// (`<plugin>/<route>`) lands through a plugin's route rather than by a merge of Delivery's own.</summary>
public sealed record Declaration(string Line, bool Push, IReadOnlyList<Check> Checks, PathGlobs Generated, string? Route = null)
{
    public const string File = "daoris.json";

    static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    // Gates and Readers are read only to refuse the old form.
    sealed record Root(IReadOnlyList<Check>? Checks, JsonElement? Gates, Section? Delivery);
    sealed record Section(string? Line, bool Push, JsonElement? Readers, IReadOnlyList<string>? Generated, string? Route);

    /// <summary>The requirements a candidate must pass, by name: each check, a reading of the change where its role is named. The owner is a requirement only where the home's risk record
    /// puts the landing to them (judged from the change's paths where it is known), never by this declaration.</summary>
    public IReadOnlyList<Need> Requirements => [.. Checks.Select(c => new Need(c.Name, Review: c.Role is not null))];

    public static Declaration Parse(string? json)
    {
        var root = string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<Root>(json, Options);
        var delivery = root?.Delivery;
        if (root?.Gates is not null || delivery?.Readers is not null)
            throw new DeclarationRefused("daoris.json is in the old form (gates, delivery.readers): run `daoris apply`, or apply the repository's set-up, to rewrite it as one `checks` list.");
        if (root?.Checks?.Any(c => c is null) == true) throw new DeclarationRefused("daoris.json: a check is empty (null); give it a name and one of run and role, or remove it.");
        if (root?.Checks?.GroupBy(c => c.Name).FirstOrDefault(g => g.Count() > 1) is { } twice)
            throw new DeclarationRefused($"daoris.json: the check \"{twice.Key}\" is declared twice; one check has one name.");
        if (root?.Checks?.FirstOrDefault(c => string.IsNullOrWhiteSpace(c.Name) || string.IsNullOrWhiteSpace(c.Run) == string.IsNullOrWhiteSpace(c.Role)) is { } bad)
            throw new DeclarationRefused($"daoris.json: the check \"{bad.Name}\" must set exactly one of run and role.");
        return new Declaration(string.IsNullOrWhiteSpace(delivery?.Line) ? "main" : delivery.Line, delivery?.Push ?? false, root?.Checks ?? [],
            PathGlobs.Parse(delivery?.Generated ?? []), string.IsNullOrWhiteSpace(delivery?.Route) ? null : delivery.Route);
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
