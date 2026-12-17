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

/// <summary>The kind of evidence behind an edge, strongest first: a correction's, a repository's own declaration, two halves read from files. `Inferred` is for a looser rule a later reader may add; no starter reader makes one.</summary>
public enum Rung { Pinned, Declared, Resolved, Inferred }

public enum EdgeStatus { Found, Suppressed, Pinned, PinnedNoEvidence, Added }

/// <summary>Consumer to provider through the provider's surface.</summary>
public sealed record EdgeKey(string Consumer, string Provider, Surface Surface);

/// <summary>An edge with both halves where available and its corrections in record order.</summary>
public sealed record Edge(EdgeKey Key, Rung Rung, EdgeStatus Status, IReadOnlyList<Evidence> Consumed, IReadOnlyList<Evidence> Provided, IReadOnlyList<Correction> History)
{
    public bool Stale => Consumed.Concat(Provided).Any(e => e.Stale);

    public IEnumerable<string> Actions()
    {
        if (Rung != Rung.Pinned) yield return "pin";
        if (Status != EdgeStatus.Suppressed && Consumed.Count > 0) yield return "reject";
        if (History.LastOrDefault() is { Act: not CorrectionAct.Restore }) yield return "restore";
    }
}

/// <summary>A consume that several repositories provide: shown with its candidates, joined to none of them.</summary>
public sealed record Ambiguity(Half Consume, IReadOnlyList<string> Candidates);

public enum CorrectionAct { Add, Reject, Pin, Restore }

/// <summary>A correction of an edge, kept as a fact with who and why; never an edit of what analysis found. Its `Act` and the values are stored, by name.</summary>
public sealed record Correction(CorrectionAct Act, EdgeKey Edge, string Reason, string By);

/// <summary>A file a reader claimed and could not read (or a thing it saw and could not use), and why.</summary>
public sealed record FileIssue(string Path, string Why);

/// <summary>What was read of a repository: the commit and when, each reader and the files it read, the files it could not read, what a reader saw and could not use, the file types no reader understands (a count each) and
/// the files skipped under excluded paths. No commit means no completed analysis.</summary>
public sealed record Covered(string Repo, string? Commit, DateTimeOffset? At, IReadOnlyDictionary<string, int> Readers, IReadOnlyList<FileIssue> Unreadable, IReadOnlyDictionary<string, int> Unread,
    int Excluded, IReadOnlyList<FileIssue> Notes, string? Failure)
{
    public bool Analysed => Commit is not null;
}

public sealed record MapReport(string Repository, Covered Coverage, IReadOnlyList<Edge> Uses, IReadOnlyList<Edge> UsedBy,
    IReadOnlyList<Half> Unmatched, IReadOnlyList<Ambiguity> Ambiguous, IReadOnlyList<string> Affected,
    IReadOnlyList<Surface> Surfaces, IReadOnlyList<string> Kinds, IReadOnlyList<string> Others);
