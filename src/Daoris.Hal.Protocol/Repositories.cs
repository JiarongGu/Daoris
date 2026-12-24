namespace Daoris.Hal.Protocol;

/// <summary>A service's lease on a Git repository, beside a `lease.repository@1` reply: judged and recorded at its open alone, each use the caller's own call
/// into the platform, which reads the repository inside this process as it is at that moment and holds no file of it between uses. Ids are whole, a revision
/// is the id of a commit or a tree, or `HEAD`, and a mode is written as Git writes it. A use refused throws <see cref="HalFault"/>: Denied for an addition on a
/// lease that only looks, Ended once the lease ended, else what this repository cannot be asked here, which Git can. Disposing it lets the lease go.</summary>
public interface IRepositoryLease : IDisposable
{
    /// <summary>The branch checked out, without `refs/heads/`, none where HEAD is detached; and the commit, none before the first.</summary>
    ValueTask<(string? Branch, string? Commit)> HeadAsync(CancellationToken ct);

    /// <summary>The commit at a reference given by its whole name.</summary>
    ValueTask<string> CommitAsync(string reference, CancellationToken ct);

    /// <summary>The whole names of the reference so named, or of those under it.</summary>
    ValueTask<IReadOnlyList<string>> ReferencesAsync(string under, CancellationToken ct);

    /// <summary>Names of settings supplied by the repository itself, without their values or the user's defaults.</summary>
    ValueTask<IReadOnlyList<string>> LocalKeysAsync(CancellationToken ct);

    ValueTask<string> TreeAsync(string revision, CancellationToken ct);

    /// <summary>A commit is its own ancestor.</summary>
    ValueTask<bool> IsAncestorAsync(string earlier, string later, CancellationToken ct);

    ValueTask<string?> MergeBaseAsync(string one, string other, CancellationToken ct);

    /// <summary>What a tree holds at a path, none where nothing is.</summary>
    ValueTask<(string Path, string Mode, string Id)?> EntryAsync(string revision, string path, CancellationToken ct);

    /// <summary>Every entry under a tree that is not itself a folder. None for more than <paramref name="most"/>.</summary>
    ValueTask<IReadOnlyList<(string Path, string Mode, string Id)>?> FilesAsync(string revision, int most, CancellationToken ct);

    /// <summary>None for one longer than <paramref name="most"/> bytes.</summary>
    ValueTask<byte[]?> BlobAsync(string id, int most, CancellationToken ct);

    /// <summary>The paths that differ, a rename as both. Counted, with the lines added and removed, none for a file that is not text.</summary>
    ValueTask<IReadOnlyList<(string Path, int? Added, int? Removed)>> ChangesAsync(string from, string to, bool counted, CancellationToken ct);

    /// <summary>One path's change as a patch.</summary>
    ValueTask<byte[]> PatchAsync(string from, string to, string path, CancellationToken ct);

    /// <summary>The bytes as given, through no filter.</summary>
    ValueTask<string> AddBlobAsync(ReadOnlyMemory<byte> content, CancellationToken ct);

    /// <summary>A tree as another, or as an empty one, with these entries put in. One without a mode and an id is taken out.</summary>
    ValueTask<string> AddTreeAsync(string? basis, IReadOnlyList<(string Path, string? Mode, string? Id)> entries, CancellationToken ct);

    ValueTask<string> AddCommitAsync(string tree, IReadOnlyList<string> parents, string message, (string Name, string Email, DateTimeOffset At) by,
        CancellationToken ct);
}
