using Daoris.Copies;
using Daoris.Kernel;

namespace Daoris.Delivery;

/// <summary>What the role's holder answered to a requirement.</summary>
public sealed record HolderAnswer(Outcome Outcome, string? Findings);

/// <summary>What Delivery needs of the work unit (unit 6): the holder of a role as the last party of an ask, and whether a landing is the
/// owner's. Each is a port; unit 6 implements it.</summary>
public interface IAnswerers
{
    /// <summary>Puts a requirement to the holder of the role that answers it, after the machine's answerers have not; null when nobody holds it.</summary>
    Task<HolderAnswer?> HolderAsync(RunId run, string requirement, string why, CancellationToken ct);
    /// <summary>Whether the risk policy makes landing these paths on the line the owner's to allow.</summary>
    bool NeedsOwner(RepoId repo, string line, IReadOnlyList<string> paths);
}

/// <summary>The answer until the work unit is wired in: nobody holds a role and the owner is never asked.</summary>
public sealed class NobodyAnswers : IAnswerers
{
    public Task<HolderAnswer?> HolderAsync(RunId run, string requirement, string why, CancellationToken ct) => Task.FromResult<HolderAnswer?>(null);
    public bool NeedsOwner(RepoId repo, string line, IReadOnlyList<string> paths) => false;
}
