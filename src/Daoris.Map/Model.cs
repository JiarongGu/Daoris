using Daoris.Kernel;

namespace Daoris.Map;

/// <summary>What a repository offers or relies on: a kind from the workspace's list and a key (`npm/shop-client`, `image/shop-api`). Keys compare ignoring case.</summary>
public sealed record Surface(string Kind, string Key);

public enum Side { Provides, Consumes }

/// <summary>Where a half was read: the repository, the file's path and line, the commit read, the file's blob id and the source (`declared`, or the reader's name). Locations only, never contents.
/// Stale: the file's blob at the line's tip is no longer the one read.</summary>
public sealed record Evidence(RepoId Repo, string Path, int Line, string Commit, string Blob, string Source)
{
    public bool Stale { get; init; }
}

/// <summary>One side of a dependency, reported alone by a reader.</summary>
public sealed record Half(Side Side, Surface Surface, Evidence Evidence);

/// <summary>The kind of evidence behind an edge, strongest first: the owner's, a repository's own declaration, two exact halves read from files, a looser name rule.</summary>
public enum Rung { Pinned, Declared, Resolved, Inferred }

public enum EdgeStatus { Found, Suppressed, Pinned, PinnedNoEvidence, Added }

/// <summary>Consumer to provider through the provider's surface.</summary>
public sealed record EdgeKey(RepoId Consumer, RepoId Provider, Surface Surface);

/// <summary>An edge as it stands: found by analysis, or only the owner's (no evidence). Reason is the owner's last word on it.</summary>
public sealed record Edge(EdgeKey Key, Rung Rung, EdgeStatus Status, IReadOnlyList<Evidence> Consumed, IReadOnlyList<Evidence> Provided, string? Reason)
{
    public bool Evidenced => Consumed.Count > 0 && Provided.Count > 0;
}

public enum Act { Add, Suppress, Pin, Restore }

/// <summary>The owner's correction of an edge, kept as a fact with who and why; never an edit of what analysis found.</summary>
public sealed record Correction(Act Act, EdgeKey Edge, string Reason, string By);

/// <summary>A file a reader claimed and could not read, and why.</summary>
public sealed record Refused(string Path, string Why);

/// <summary>What was read of a repository: the commit and when, each reader and the files it read, the files it could not read and the file types no reader understands (a count each).</summary>
public sealed record Covered(RepoId Repo, string Commit, DateTimeOffset At, IReadOnlyDictionary<string, int> Readers, IReadOnlyList<Refused> Unreadable, IReadOnlyDictionary<string, int> Unread);
