namespace Daoris.Kernel;

/// <summary>What the role's holder answered to a requirement.</summary>
public sealed record HolderAnswer(Outcome Outcome, string? Findings);

/// <summary>What Delivery needs of the work unit: the holder of a role as the last party of an ask, and whether a landing is the owner's.
/// Work implements it; the composition wires it into Delivery.</summary>
public interface IAnswerers
{
    /// <summary>Puts a requirement to the holder of the role that answers it, after the machine's answerers have not; null when nobody holds it.</summary>
    Task<HolderAnswer?> HolderAsync(RunId run, string requirement, string why, CancellationToken ct);
    /// <summary>Whether the risk policy makes landing these paths on the line the owner's to allow.</summary>
    bool NeedsOwner(RepoId repo, string line, IReadOnlyList<string> paths);
}

/// <summary>Who answers for a role when a line asks, by the line's id. True when someone was asked; false when nobody supervises it.
/// Work implements it; the composition wires it into Lines.</summary>
public interface ISupervision
{
    Task<bool> AskAsync(string role, string line, string question, CancellationToken ct);
}
