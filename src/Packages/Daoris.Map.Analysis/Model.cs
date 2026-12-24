namespace Daoris.Map;

/// <summary>What a repository offers or relies on: a kind from the workspace's list and a key (`npm/shop-client`, `image/shop-api`). Kind and key compare ignoring case, here and wherever a surface is a key.</summary>
public sealed record Surface(string Kind, string Key)
{
    internal string? Problem()
    {
        if (!Kind.Equals("package", StringComparison.OrdinalIgnoreCase)) return null;
        var slash = Key.IndexOf('/');
        return slash > 0 && Key[..slash].All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_') &&
            !string.IsNullOrWhiteSpace(Key[(slash + 1)..])
            ? null : "A package key needs an ecosystem prefix and a name, for example npm/kit or nuget/Kit.";
    }

    public bool Equals(Surface? other) => other is not null && string.Equals(Kind, other.Kind, StringComparison.OrdinalIgnoreCase) && string.Equals(Key, other.Key, StringComparison.OrdinalIgnoreCase);
    public override int GetHashCode() => HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(Kind), StringComparer.OrdinalIgnoreCase.GetHashCode(Key));
}

public enum Side { Provides, Consumes }

/// <summary>Where a half was read: the repository, the file's path and line, the commit read, the file's blob id and the source (`declared`, or the reader's name). Locations only, never contents.
/// Stale means the last refresh could not confirm this evidence.</summary>
public sealed record Evidence(string Repo, string Path, int Line, string Commit, string Blob, string Source)
{
    public bool Stale { get; init; }
}

/// <summary>One side of a dependency, reported alone by a reader.</summary>
public sealed record Half(Side Side, Surface Surface, Evidence Evidence);

/// <summary>Evidence in descending strength from a correction to a declaration to two halves read from files.</summary>
public enum Rung { Pinned, Declared, Resolved }

public enum EdgeStatus { Found, Suppressed, Pinned, PinnedNoEvidence, Added }

/// <summary>Consumer to provider through the provider's surface.</summary>
public sealed record EdgeKey(string Consumer, string Provider, Surface Surface);

/// <summary>An edge with both halves where available and its corrections in record order.</summary>
public sealed record Edge(EdgeKey Key, Rung Rung, EdgeStatus Status, IReadOnlyList<Evidence> Consumed, IReadOnlyList<Evidence> Provided, IReadOnlyList<Correction> History)
{
    // A later page can have evidence on only one side. Keep the full edge's status and actions.
    public bool Stale { get; } = Consumed.Concat(Provided).Any(e => e.Stale);
    public bool HasEvidence { get; } = Consumed.Count != 0;
    public int LocationPage { get; init; }
    public int LocationPages { get; } = MapReport.CountPages(Math.Max(Consumed.Count, Provided.Count));

    public IEnumerable<string> Actions()
    {
        if (Rung != Rung.Pinned) yield return "pin";
        if (Status != EdgeStatus.Suppressed && HasEvidence) yield return "reject";
        if (History.LastOrDefault() is { Act: not CorrectionAct.Restore }) yield return "restore";
    }
}

/// <summary>A consume that several repositories provide: shown with its candidates, joined to none of them.</summary>
public sealed record Ambiguity(Half Consume, IReadOnlyList<string> Candidates);

public enum CorrectionAct { Add, Reject, Pin, Restore }

/// <summary>A correction of an edge, kept as a fact with who, the seat of a root correction (note 53) and why; never an edit of what analysis found. Its `Act` and the values are stored, by name.</summary>
public sealed record Correction(CorrectionAct Act, EdgeKey Edge, string Reason, string By, string? Seat = null);

/// <summary>A file a reader claimed and could not read (or a thing it saw and could not use), and why.</summary>
public sealed record FileIssue(string Path, string Why);

/// <summary>What was read of a repository: the commit and when, each reader and the files it read, the files it could not read, what a reader saw and could not use, the file types no reader understands (a count each) and
/// the files skipped under excluded paths. No commit means no completed analysis.</summary>
public sealed record Covered(string Repo, string? Commit, DateTimeOffset? At, IReadOnlyDictionary<string, int> Readers, IReadOnlyList<FileIssue> Unreadable, IReadOnlyDictionary<string, int> Unread,
    int Excluded, IReadOnlyList<FileIssue> Notes, string? Failure)
{
    public bool Analysed => Commit is not null;
}

/// <summary>What one file said when it was read, kept with its id and its reader's version so that it is read again only when one of them is another.</summary>
public sealed record FileRead(string Path, string Blob, string Reader, int Version, IReadOnlyList<Found> Found, string? Failure, IReadOnlyList<string> Notes);

/// <summary>What was read of one project, whole: enough to match it again and to go on from. Keep it, and give it to the next <see cref="ProjectAnalysis"/>.</summary>
public record ProjectRead(Covered Coverage, MapDeclaration Declaration, IReadOnlyList<string> Kinds, IReadOnlyList<FileRead> Files)
{
    /// <summary>A project nothing was read of yet.</summary>
    public static ProjectRead None(string project) =>
        new(new(project, null, null, new Dictionary<string, int>(), [], new Dictionary<string, int>(), 0, [], null), MapDeclaration.Empty, [], []);

    internal IEnumerable<Half> Halves => Files.SelectMany(file => file.Found.Select(f => new Half(f.Side, f.Surface,
        new(Coverage.Repo, file.Path, f.Line, Coverage.Commit!, file.Blob, file.Reader) { Stale = Coverage.Failure is not null })));
}

/// <summary>One project's dependencies in both directions, with what could not be joined and what was not read.</summary>
public sealed record MapReport(string Repository, Covered Coverage, IReadOnlyList<Edge> Uses, IReadOnlyList<Edge> UsedBy,
    IReadOnlyList<Half> Unmatched, IReadOnlyList<Ambiguity> Ambiguous, IReadOnlyList<string> Affected,
    IReadOnlyList<Surface> Surfaces, IReadOnlyList<string> Kinds, IReadOnlyList<string> Others)
{
    const int Size = 20;
    public int Page { get; init; }
    public int Pages { get; init; } = 1;

    internal IEnumerable<Edge> SelectedEdges(HashSet<Surface> surfaces) =>
        Uses.Concat(UsedBy).Where(edge => edge.Status != EdgeStatus.Suppressed && surfaces.Contains(edge.Key.Surface));

    public MapReport EvidencePage(int page, Func<EdgeKey, int> locations) =>
        (this with { Uses = [.. SelectedEdges([.. Surfaces])], UsedBy = [], Unmatched = [], Ambiguous = [] })
            .Slice(page, locations, includeSurfaces: false);

    /// <summary>Why this correction of an edge from this project cannot be made here, or null where it can.</summary>
    public string? Refusal(EdgeKey edge, CorrectionAct act)
    {
        if (edge.Surface.Problem() is { } problem) return problem;
        if (!Others.Contains(edge.Provider)) return "Name another repository in this workspace.";
        if (act != CorrectionAct.Restore && !Kinds.Contains(edge.Surface.Kind, StringComparer.OrdinalIgnoreCase)) return "Use a workspace surface kind.";
        var prior = Uses.FirstOrDefault(e => e.Key == edge);
        return (prior is null ? act == CorrectionAct.Add : prior.Actions().Contains(act.ToString().ToLowerInvariant())) ? null : "This correction is not available.";
    }

    internal static int CountPages(int count) => 1 + Math.Max(0, count - 1) / Size;
    static IEnumerable<T> Part<T>(IReadOnlyList<T> list, int page) => list.Skip(page * Size).Take(Size);

    /// <summary>One page of every list, and of each edge the page of its locations. What a brief selects is selected before paging, and a page past the end is the last.</summary>
    public MapReport Slice(int page, Func<EdgeKey, int> locations, bool includeSurfaces = true)
    {
        var pages = CountPages(new[] { Uses.Count, UsedBy.Count, Unmatched.Count, Ambiguous.Count,
            Coverage.Unreadable.Count, Coverage.Notes.Count, includeSurfaces ? Surfaces.Count : 0 }.Max());
        page = Math.Clamp(page, 0, pages - 1);
        Edge SliceEdge(Edge edge)
        {
            if (edge.LocationPages == 1) return edge;
            int at = Math.Clamp(locations(edge.Key), 0, edge.LocationPages - 1);
            return edge with { LocationPage = at, Consumed = [.. Part(edge.Consumed, at)], Provided = [.. Part(edge.Provided, at)] };
        }
        return this with
        {
            Page = page, Pages = pages,
            Uses = [.. Part(Uses, page).Select(SliceEdge)], UsedBy = [.. Part(UsedBy, page).Select(SliceEdge)],
            Unmatched = [.. Part(Unmatched, page)], Ambiguous = [.. Part(Ambiguous, page)],
            Surfaces = includeSurfaces ? [.. Part(Surfaces, page)] : [],
            Coverage = Coverage with { Unreadable = [.. Part(Coverage.Unreadable, page)], Notes = [.. Part(Coverage.Notes, page)] },
        };
    }
}
