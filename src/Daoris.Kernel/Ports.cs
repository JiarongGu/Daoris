namespace Daoris.Kernel;

/// <summary>What the role's holder answered to a requirement.</summary>
public sealed record HolderAnswer(Outcome Outcome, string? Findings);

/// <summary>What Delivery needs of the work unit: the holder of a role as the last party of an ask, and whether a landing is the owner's.
/// Work implements it; the composition wires it into Delivery.</summary>
public interface IAnswerers
{
    /// <summary>Puts a requirement to the holder of the role that answers it, after the machine's answerers have not; null when nobody holds it.
    /// IfYes and IfNo, where given, say what a yes and a no do: the question tells them to whoever answers. A pass is a yes, any other outcome a no.</summary>
    Task<HolderAnswer?> HolderAsync(RunId run, string requirement, string why, CancellationToken ct, string ifYes = "", string ifNo = "");
    /// <summary>Whether the risk policy makes landing these paths on the line the owner's to allow.</summary>
    bool NeedsOwner(RepoId repo, string line, IReadOnlyList<string> paths);
}

/// <summary>Who answers for a role when a line asks, by the line's id. True when someone was asked; false when nobody supervises it.
/// Work implements it; the composition wires it into Lines.</summary>
public interface ISupervision
{
    Task<bool> AskAsync(string role, string line, string question, CancellationToken ct);
}

/// <summary>What a role is cast to as a start needs it: the agent kind, the account rule (`any` or an account), the model and effort the
/// cast row asks for.</summary>
public sealed record Casted(string Agent, string Account, string? Model, string? Effort, string Access = "restricted");

/// <summary>Where a repository sits and who a role is cast to there (the narrowest row that covers the place). Work implements it; the
/// composition wires it into Lines and Delivery.</summary>
public interface ICasting
{
    /// <summary>The place ("machine/workspace/repository") the policy and the cast read a repository at.</summary>
    string PlaceOf(RepoId repo);
    /// <summary>The holder of the role at the repository's place; null when nobody is cast.</summary>
    Casted? Of(string role, RepoId repo);
}

/// <summary>The default: nobody is cast, and every repository sits at the machine.</summary>
public sealed class NobodyCasts : ICasting
{
    public string PlaceOf(RepoId repo) => "machine";
    public Casted? Of(string role, RepoId repo) => null;
}
