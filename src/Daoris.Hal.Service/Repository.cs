using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Hal.Service;

/// <summary>A repository lease's uses, each off the caller's thread. One in flight as the lease ends finishes: the library is not cut in the middle of a read.</summary>
sealed class Repository(IRepository repository, bool write, Table table, Message ended) : Leases.Kept(table, ended), IRepositoryLease
{
    public override IDisposable Hand() => this;

    public void Dispose() => _ = End(LeaseOrWatchEnd.LetGo);

    public ValueTask<(string? Branch, string? Commit)> HeadAsync(CancellationToken ct) => Use(repository.Head, ct);

    public ValueTask<string> CommitAsync(string reference, CancellationToken ct) => Use(() => repository.Commit(reference), ct);

    public ValueTask<IReadOnlyList<string>> ReferencesAsync(string under, CancellationToken ct) => Use(() => repository.References(under), ct);

    public ValueTask<IReadOnlyList<string>> LocalKeysAsync(CancellationToken ct) => Use(repository.LocalKeys, ct);

    public ValueTask<string> TreeAsync(string revision, CancellationToken ct) => Use(() => repository.Tree(revision), ct);

    public ValueTask<bool> IsAncestorAsync(string earlier, string later, CancellationToken ct) => Use(() => repository.IsAncestor(earlier, later), ct);

    public ValueTask<string?> MergeBaseAsync(string one, string other, CancellationToken ct) => Use(() => repository.MergeBase(one, other), ct);

    public ValueTask<(string Path, string Mode, string Id)?> EntryAsync(string revision, string path, CancellationToken ct) =>
        Use(() => repository.Entry(revision, path), ct);

    public ValueTask<IReadOnlyList<(string Path, string Mode, string Id)>?> FilesAsync(string revision, int most, CancellationToken ct) =>
        Use(() => repository.Files(revision, most, ct), ct);

    public ValueTask<byte[]?> BlobAsync(string id, int most, CancellationToken ct) => Use(() => repository.Blob(id, most), ct);

    public ValueTask<IReadOnlyList<(string Path, int? Added, int? Removed)>> ChangesAsync(string from, string to, bool counted, CancellationToken ct) =>
        Use(() => repository.Changes(from, to, counted, ct), ct);

    public ValueTask<byte[]> PatchAsync(string from, string to, string path, CancellationToken ct) => Use(() => repository.Patch(from, to, path), ct);

    public ValueTask<string> AddBlobAsync(ReadOnlyMemory<byte> content, CancellationToken ct) => Use(() => repository.AddBlob(content), ct, adds: true);

    public ValueTask<string> AddTreeAsync(string? basis, IReadOnlyList<(string Path, string? Mode, string? Id)> entries, CancellationToken ct) =>
        Use(() => repository.AddTree(basis, entries), ct, adds: true);

    public ValueTask<string> AddCommitAsync(string tree, IReadOnlyList<string> parents, string message, (string Name, string Email, DateTimeOffset At) by,
        CancellationToken ct) => Use(() => repository.AddCommit(tree, parents, message, by), ct, adds: true);

    async ValueTask<T> Use<T>(Func<T> act, CancellationToken ct, bool adds = false)
    {
        if (Over) throw new HalFault(Fault.Ended, $"the lease {Name} ended");
        if (adds && !write) throw new HalFault(Fault.Denied, $"the lease {Name} only looks");
        try { return await Task.Run(act, ct).ConfigureAwait(false); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception e) { throw new HalFault(Fault.Other, e.Message); }
    }
}
