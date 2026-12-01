namespace Daoris.Kernel;

/// <summary>What the role's holder answered to a requirement.</summary>
public sealed record HolderAnswer(Outcome Outcome, string? Findings);

/// <summary>What Delivery needs of the work unit: a question to the holder of a role as the last party of an ask, and whether a landing is the
/// owner's. A question is waited on as a fact, never inside a look: its answer comes as the question's answered fact, or `TimedOut` at its deadline,
/// and the run takes it (the receipt) only once its own fact records what it did with it, so a kill between the two loses nothing. Work implements
/// it; the composition wires it into Delivery.</summary>
public interface IAnswerers
{
    /// <summary>Puts a requirement to the holder of the role that answers it, after the machine's answerers have not: the question's id (the one
    /// asked before while its answer is untaken), or null when nobody holds the role. IfYes and IfNo, where given, say what a yes and a no do.</summary>
    Task<string?> AskAsync(RunId run, string role, string why, CancellationToken ct, string ifYes = "", string ifNo = "");
    /// <summary>The question's answer, once it has one: a pass is a yes, any other outcome a no.</summary>
    Task<HolderAnswer> AnsweredAsync(string question, CancellationToken ct);
    /// <summary>The run's receipt: the next ask of the same role is a new question.</summary>
    Task TakeAsync(RunId run, string question, CancellationToken ct);
    /// <summary>Whether the risk policy makes landing these paths on the line the owner's to allow.</summary>
    bool NeedsOwner(RepoId repo, string line, IReadOnlyList<string> paths);
}

/// <summary>Who answers for a role when a line asks, by the line's id: the question's id, or null when nobody supervises it. An ask whose answer the
/// line reads names what it is `about`, which keeps its question apart from the line's others (each of those takes the last one's answer unread and is
/// asked anew). Work implements it; the composition wires it into Lines.</summary>
public interface ISupervision
{
    Task<string?> AskAsync(string role, string line, string question, CancellationToken ct, string? about = null);
    Task<HolderAnswer> AnsweredAsync(string question, CancellationToken ct);
    /// <summary>The line's receipt, once its own fact records what it did with the answer.</summary>
    Task TakeAsync(string line, string question, CancellationToken ct);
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
