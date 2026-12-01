using Daoris.Copies;
using Daoris.Kernel;

namespace Daoris.Delivery;

/// <summary>The answer until the work unit is wired in: nobody holds a role and the owner is never asked.</summary>
public sealed class NobodyAnswers : IAnswerers
{
    public Task<HolderAnswer?> HolderAsync(RunId run, string requirement, string why, CancellationToken ct, string ifYes = "", string ifNo = "") => Task.FromResult<HolderAnswer?>(null);
    public bool NeedsOwner(RepoId repo, string line, IReadOnlyList<string> paths) => false;
}
