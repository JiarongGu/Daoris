using Daoris.Kernel.Rows;

namespace Daoris.Copies;

/// <summary>The one caller of git. Slice 1 answers the proof; the slots come in slice 2.</summary>
public sealed class Copies : ICopies
{
    readonly Func<RepoId, string> locate;

    /// <param name="locate">Where a repository lives on this machine.</param>
    public Copies(Func<RepoId, string> locate) => this.locate = locate;

    public Task<Proof> IsOnAsync(RepoId repo, string candidate, string line, CancellationToken ct) =>
        Task.Run(() => LandingProof.Read(locate(repo), candidate, line), ct);

    public IRowSource Rows => throw Later();
    public Task<CopyLease> TakeAsync(CopyRequest request, CancellationToken ct) => throw Later();
    public Task<SaveId> SaveAsync(CopyLease copy, CancellationToken ct) => throw Later();
    public Task ReturnAsync(CopyLease copy, CancellationToken ct) => throw Later();
    public Task<CopyLease> RestoreAsync(SaveId save, string holder, CancellationToken ct) => throw Later();

    static NotImplementedException Later() => new("slice 2");
}
