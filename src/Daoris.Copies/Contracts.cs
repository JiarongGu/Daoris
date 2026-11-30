using Daoris.Kernel.Rows;

namespace Daoris.Copies;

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
    /// <summary>Saves first if anything is unsaved, then frees.</summary>
    Task ReturnAsync(CopyLease copy, CancellationToken ct);
    Task<CopyLease> RestoreAsync(SaveId save, string holder, CancellationToken ct);
    Task<Proof> IsOnAsync(RepoId repo, string candidate, string line, CancellationToken ct);
    /// <summary>Kind `copy` (09-rows.md).</summary>
    IRowSource Rows { get; }
}
