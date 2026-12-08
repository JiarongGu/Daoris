using Daoris.Kernel;

namespace Daoris.Map;

/// <summary>What a repository offers or relies on: a kind from the workspace's list and a key (`npm/shop-client`, `image/shop-api`). Kind and key compare ignoring case, here and wherever a surface is a key.</summary>
public sealed record Surface(string Kind, string Key)
{
    public bool Equals(Surface? other) => other is not null && string.Equals(Kind, other.Kind, StringComparison.OrdinalIgnoreCase) && string.Equals(Key, other.Key, StringComparison.OrdinalIgnoreCase);
    public override int GetHashCode() => HashCode.Combine(Kind.ToLowerInvariant(), Key.ToLowerInvariant());
}

public enum Side { Provides, Consumes }

/// <summary>Where a half was read: the repository, the file's path and line, the commit read, the file's blob id and the source (`declared`, or the reader's name). Locations only, never contents.
/// Stale: the file's blob at the line's tip is no longer the one read.</summary>
public sealed record Evidence(RepoId Repo, string Path, int Line, string Commit, string Blob, string Source)
{
    public bool Stale { get; init; }
}

/// <summary>One side of a dependency, reported alone by a reader.</summary>
public sealed record Half(Side Side, Surface Surface, Evidence Evidence);

/// <summary>The kind of evidence behind an edge, strongest first: a correction's, a repository's own declaration, two halves read from files. `Inferred` is for a looser rule a later reader may add; no starter reader makes one.</summary>
public enum Rung { Pinned, Declared, Resolved, Inferred }

public enum EdgeStatus { Found, Suppressed, Pinned, PinnedNoEvidence, Added }

/// <summary>Consumer to provider through the provider's surface.</summary>
public sealed record EdgeKey(RepoId Consumer, RepoId Provider, Surface Surface);

/// <summary>An edge as it stands: found by analysis, or only a correction's (no evidence). Reason is the last correction's reason.</summary>
public sealed record Edge(EdgeKey Key, Rung Rung, EdgeStatus Status, IReadOnlyList<Evidence> Consumed, IReadOnlyList<Evidence> Provided, string? Reason)
{
    public bool Evidenced => Consumed.Count > 0 && Provided.Count > 0;
}

/// <summary>A consume that several repositories provide: shown with its candidates, joined to none of them.</summary>
public sealed record Ambiguity(Half Consume, IReadOnlyList<RepoId> Candidates);

public enum CorrectionAct { Add, Suppress, Pin, Restore }

/// <summary>A correction of an edge, kept as a fact with who and why; never an edit of what analysis found. Its `Act` and the values are stored, by name.</summary>
public sealed record Correction(CorrectionAct Act, EdgeKey Edge, string Reason, string By);

/// <summary>A file a reader claimed and could not read (or a thing it saw and could not use), and why.</summary>
public sealed record Refused(string Path, string Why);

/// <summary>What was read of a repository: the commit and when, each reader and the files it read, the files it could not read, what a reader saw and could not use, the file types no reader understands (a count each) and
/// the files skipped under excluded paths. Moved: the line stands elsewhere than where it was read, so a refresh is due. Failure: the last refresh could not read it, and why (scrubbed of machine paths).</summary>
public sealed record Covered(RepoId Repo, string Commit, DateTimeOffset At, IReadOnlyDictionary<string, int> Readers, IReadOnlyList<Refused> Unreadable, IReadOnlyDictionary<string, int> Unread,
    int Excluded, IReadOnlyList<Refused> Notes, bool Moved, string? Failure);
