using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Copies;

/// <summary>Where copies live and what bounds them. A repository is located by the caller; slots go under Root, one folder per
/// repository; each repository's fact log goes under State.</summary>
public sealed record CopiesOptions(Func<RepoId, string> Locate, string Root, string State, TimeProvider? Clock = null)
{
    /// <summary>The scheduler a new slot is asked of (the disk the last slot of the repository took is its cost) and the git writers queue under.</summary>
    public required Scheduler Scheduler { get; init; }
    /// <summary>How long a take waits for the drive to have room for a new slot before it is refused.</summary>
    public TimeSpan Patience { get; init; } = TimeSpan.FromMinutes(15);
    /// <summary>Opens a slot's folder for root on the desktop; where none is given the copy rows offer no such act. A row never carries the path.</summary>
    public Action<string>? OpenFolder { get; init; }
    /// <summary>Starts the network git and a builder's scripts (the Host's process port); a unit given none starts neither.</summary>
    public IProcesses? Processes { get; init; }
    /// <summary>The oldest Node major a builder's script runs under: Node 26 closes the network under its permission model.</summary>
    public int LeastNode { get; init; } = 26;
    /// <summary>A test's seam: called with the slot's number from the thread that makes it, outside the gate, before git begins.</summary>
    internal Action<int>? WhileMaking { get; init; }
}

/// <summary>What the contract says when it will not act: the reason as words for the row and as English for the caller. No
/// library exception leaves the unit; each becomes this.</summary>
public sealed class CopyRefusedException(Words reason, string message) : Exception(message)
{
    /// <summary>The reason's key when a lease names a copy that is not held (already returned, say).</summary>
    public const string NotHeld = "copies.refused.held";

    /// <summary>The reason's key when the line was not at the tip a merge was proved at.</summary>
    public const string Moved = "copies.refused.moved";

    public Words Reason { get; } = reason;
}

public sealed record CopyRequest(RepoId Repo, string Branch, string Base, string Holder);
/// <summary>Path goes to the agent, never to a row.</summary>
public sealed record CopyLease(string Id, RepoId Repo, string Branch, string Path);
public sealed record Proof(Landing Answer, string How, string LineTip, IReadOnlyList<string> ConflictPaths);
/// <summary>A file a change touched: its path (a rename `old → new`), the lines added and removed, or that it is binary.</summary>
public sealed record FileChange(string Path, int Added, int Removed, bool Binary);
/// <summary>What a landing brought to its line: the line's commit after it, its message's first line and the files it changed.</summary>
public sealed record LandedWork(string Commit, string Message, IReadOnlyList<FileChange> Files);
/// <summary>What merging a candidate into a line makes: the commit and its tree, empty where the two conflict (then the paths), and the tip it was made against.</summary>
public sealed record MergeResult(string Commit, string Tree, string LineTip, IReadOnlyList<string> ConflictPaths);

public interface ICopies
{
    /// <summary>Waits in the repository's queue, its reason visible.</summary>
    Task<CopyLease> TakeAsync(CopyRequest request, CancellationToken ct);
    /// <summary>The commit the held copy's checkout stands on, read in-process; refuses a copy that is not held.</summary>
    Task<string> HeadOfAsync(CopyLease copy, CancellationToken ct);
    /// <summary>Saves first if anything is unsaved, then frees.</summary>
    Task ReturnAsync(CopyLease copy, CancellationToken ct);
    /// <summary>Generated is the repository's generated path globs: at a merge they take the line's copy, so they neither conflict nor differ.</summary>
    Task<Proof> IsOnAsync(RepoId repo, string candidate, string line, CancellationToken ct, PathGlobs? generated = null);
    /// <summary>The commit and tree a merge of the candidate into the line would make, without moving the line: what a landing is proved on.</summary>
    Task<MergeResult> MergeResultAsync(RepoId repo, string candidate, string line, CancellationToken ct, PathGlobs? generated = null);
    /// <summary>Makes the candidate part of the line on the repository's main checkout, in-process: a fast-forward when the line is an
    /// ancestor, else a merge commit; nothing when the candidate is already an ancestor. Returns the line's tip. OnTip is the tip a merge result
    /// was proved at: where the line stands elsewhere, nothing is changed and it refuses as moved, so only the proved tree lands. Refuses, changing nothing,
    /// on a conflict (its paths in the words), on uncommitted work in the checkout that holds the line, or when a copy holds the line.</summary>
    Task<string> MergeToLineAsync(RepoId repo, string candidate, string line, CancellationToken ct, PathGlobs? generated = null, string? onTip = null);
    /// <summary>Sends the line to the repository's `origin` through the network git; only a caller that was told to push calls it.</summary>
    Task PushAsync(RepoId repo, string line, CancellationToken ct);
    /// <summary>Brings `origin`'s line here through the network git, fast-forward only: the line (and its checkout) moves where it is behind origin's and
    /// stays where it is level or ahead. One that diverged from it is never moved: it refuses, saying so. With no `origin` there is nothing to fetch.</summary>
    Task FetchLineAsync(RepoId repo, string line, CancellationToken ct);
    /// <summary>The address of the repository's push remote (`origin`'s push URL, where PushAsync sends), read in-process with any user-info (a user, a
    /// password, a token) left out: what a route's plugin is told. Refuses, saying why, where there is none or it names a path on this machine.</summary>
    Task<string> RemoteAsync(RepoId repo, CancellationToken ct);
    /// <summary>What a landing brought to its line: the line before it (<paramref name="from"/>) to after it (<paramref name="commit"/>), read from the
    /// commits and never from a copy (see <see cref="LandedWork"/>).</summary>
    Task<LandedWork> WorkOfAsync(RepoId repo, string commit, string from, CancellationToken ct);
    /// <summary>What Daoris made on the repository for a line that landed and no longer needs: the named branches and every copy's own (`k-&lt;n&gt;`) that no
    /// copy holds, each only where Copies' proof finds its tip on the line; any other branch, one with unlanded work, and every copy (kept by the row's remove
    /// and the row's remove, its built files kept) stay; each of <paramref name="spare"/> (a proof copy's, whose work the line's own branch keeps) goes whatever its tip.
    /// Returns the named branches that stay, holding work that is not on the line.</summary>
    Task<IReadOnlyList<string>> TidyAsync(RepoId repo, string line, IReadOnlyList<string> branches, IReadOnlyList<string> spare, CancellationToken ct);
    /// <summary>A builder's own git tools on its held copy, read in-process with options Daoris fixes: its branch and each changed file; a unified diff of the work
    /// (or, staged, of the index), narrowed to paths relative to the copy taken literally; the newest commits (at most 50), narrowed to those that touched the paths.
    /// Bounded as <see cref="ToolOutput"/> says. Each refuses a copy that is not held.</summary>
    Task<string> StatusAsync(CopyLease copy, CancellationToken ct);
    Task<string> DiffAsync(CopyLease copy, bool staged, IReadOnlyList<string> paths, CancellationToken ct);
    Task<string> LogAsync(CopyLease copy, int count, IReadOnlyList<string> paths, CancellationToken ct);
    /// <summary>Commits everything changed in the held copy on its branch, in-process with no hook; returns the commit. Refuses an empty change, a copy off its branch,
    /// an open operation, a link and an author git does not know.</summary>
    Task<string> CommitAsync(CopyLease copy, string message, CancellationToken ct);
    /// <summary>Runs a TypeScript or JavaScript file of the held copy (a path relative to it) under Node's permission model, the copy its only place, ended at the timeout.</summary>
    Task<Ran> ScriptAsync(CopyLease copy, string path, TimeSpan timeout, CancellationToken ct);
    /// <summary>Kind `copy` (09-rows.md).</summary>
    IRowSource Rows { get; }
}
