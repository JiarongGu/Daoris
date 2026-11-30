using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Copies;

/// <summary>Where copies live and what bounds them. A repository is located by the caller; slots go under Root, one folder per
/// repository; each repository's fact log goes under State.</summary>
public sealed record CopiesOptions(Func<RepoId, string> Locate, string Root, string State, IClock? Clock = null)
{
    /// <summary>Most slots one repository may hold.</summary>
    public int Max { get; init; } = 3;
    /// <summary>Most bytes one repository's slots may hold before a new slot is made.</summary>
    public long ByteBudget { get; init; } = long.MaxValue;
    /// <summary>Free bytes the machine's drive must keep: no slot is made at or below it.</summary>
    public long DiskFloor { get; init; }
}

/// <summary>What the contract says when it will not act: the reason as words for the row and as English for the caller. No
/// library exception leaves the unit; each becomes this.</summary>
public sealed class CopyRefusedException(Words reason, string message) : Exception(message)
{
    /// <summary>The reason's key when a lease names a copy that is not held (already returned, say).</summary>
    public const string NotHeld = "copies.refused.held";

    public Words Reason { get; } = reason;
}

public sealed record RepoId(string Value);
public sealed record CopyRequest(RepoId Repo, string Branch, string Base, string Holder);
/// <summary>Path goes to the agent, never to a row.</summary>
public sealed record CopyLease(string Id, RepoId Repo, string Branch, string Path);
public sealed record SaveId(string Value);
public enum Landing { Landed, NotLanded, Unknown }
public sealed record Proof(Landing Answer, string How, string LineTip, IReadOnlyList<string> ConflictPaths);

public interface ICopies
{
    /// <summary>Waits in the repository's queue, its reason visible.</summary>
    Task<CopyLease> TakeAsync(CopyRequest request, CancellationToken ct);
    Task<SaveId> SaveAsync(CopyLease copy, CancellationToken ct);
    /// <summary>The commit the held copy's checkout stands on, read in-process; refuses a copy that is not held.</summary>
    Task<string> HeadOfAsync(CopyLease copy, CancellationToken ct);
    /// <summary>Saves first if anything is unsaved, then frees.</summary>
    Task ReturnAsync(CopyLease copy, CancellationToken ct);
    Task<CopyLease> RestoreAsync(SaveId save, string holder, CancellationToken ct);
    Task<Proof> IsOnAsync(RepoId repo, string candidate, string line, CancellationToken ct);
    /// <summary>Makes the candidate part of the line on the repository's main checkout, in-process: a fast-forward when the line is an
    /// ancestor, else a merge commit; nothing when the candidate is already an ancestor. Returns the line's tip. Refuses, changing nothing,
    /// on a conflict (its paths in the words), on uncommitted work in the checkout that holds the line, or when a copy holds the line.</summary>
    Task<string> MergeToLineAsync(RepoId repo, string candidate, string line, CancellationToken ct);
    /// <summary>Sends the line to the repository's `origin` through the network git; only a caller that was told to push calls it.</summary>
    Task PushAsync(RepoId repo, string line, CancellationToken ct);
    /// <summary>Kind `copy` (09-rows.md).</summary>
    IRowSource Rows { get; }
}
