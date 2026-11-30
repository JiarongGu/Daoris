using Daoris.Copies;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Work;

/// <summary>Where the home is (risk.json and the logs live under it, never in a repository).</summary>
public sealed record WorkOptions(string Home, IClock? Clock = null);

public sealed record AskId(string Value);
public sealed record QuestId(string Value);
/// <summary>The owner's words and what a done must show.</summary>
public sealed record Requirement(string Words, string? Shows);
/// <summary>An act: its kind (from the door it uses), its place ("machine", "machine/workspace", "machine/workspace/repository")
/// and its actor.</summary>
public sealed record Act(string Kind, string Place, string Actor, IReadOnlyList<string> Paths);
public enum Class { None, Role, Owner }
public sealed record Verdict(Class Class, string? Role, string Rule, string Reason);

/// <summary>Code's proof that a quest's work is on a line: the quest it is for, the line, its tip and the answer. Defined here until
/// Delivery's witness lands on main.</summary>
public sealed record BoundWitness(QuestId Quest, string Line, string Tip, Landing Answer);

/// <summary>A close: Done only on code's proof (a landed witness bound to the quest), Declined only with a reason. An agent's word
/// is neither.</summary>
public abstract record Closing
{
    public sealed record Done(BoundWitness Witness) : Closing;
    public sealed record Declined(string Reason) : Closing;
}

/// <summary>The door a command came through. The caller constructs it from the door, never from words; only the window's pipe and
/// the owner's key are the owner's.</summary>
public enum Door { Window, OwnerKey, SessionKey }

/// <summary>Lineage: the sessions the door proves this one descends from (continuations, helpers); an answer from the asker's lineage
/// is the asker's own work; none means the door proved none. Tier is what the answering session reports it ran on.</summary>
public sealed record Channel(Door Door, string Who, IReadOnlyList<string>? Lineage = null, string? Tier = null)
{
    public bool IsOwner => Door is Door.Window or Door.OwnerKey;
}

/// <summary>One row of the risk record. A class outside none, role and owner reads owner.</summary>
public sealed record RiskRow(string Kind, string Place, string Class, string? Role);
public sealed record Proposal(string Id, string Digest, IReadOnlyList<RiskRow> Rows);

/// <summary>What the unit says when it will not act: the reason as words for a row, English for the caller.</summary>
public sealed class WorkRefusedException(Words reason, string message) : Exception(message)
{
    public Words Reason { get; } = reason;
}

public interface IWork
{
    /// <summary>The owner's words, verbatim.</summary>
    Task<AskId> AskAsync(string words, IReadOnlyList<Requirement> requirements, CancellationToken ct);
    Task<QuestId> PublishAsync(AskId ask, RepoId repo, string title, string brief, CancellationToken ct);
    /// <summary>Atomic: of two takers one wins; the other gets false.</summary>
    Task<bool> TakeAsync(QuestId quest, string taker, CancellationToken ct);
    Task CloseAsync(QuestId quest, Closing closing, CancellationToken ct);
    /// <summary>Pure of any model; reads the record on every call.</summary>
    Verdict Judge(Act act);
    /// <summary>Only a proposal: nothing changes until the owner's channel accepts it.</summary>
    Task<Proposal> ProposeAsync(IReadOnlyList<RiskRow> rows, CancellationToken ct);
    Task AcceptAsync(string proposalId, string digest, Channel channel, CancellationToken ct);
    /// <summary>To a role's holder, up its line when vacant, or to the owner; the final exit when nobody can answer.</summary>
    Task<QuestionId> AskAsync(Question question, CancellationToken ct);
    /// <summary>The channel is proved by its door. The owner's questions take the owner's channel; an answer from the asker or its lineage
    /// is refused as `own-work`.</summary>
    Task AnswerAsync(QuestionId id, Daoris.Kernel.Outcome outcome, string words, Channel channel, CancellationToken ct);
    /// <summary>Every answer to this asker's questions, those already given first, then each as it comes; ends with the token.</summary>
    IAsyncEnumerable<QuestionAnswer> Answers(string asker, CancellationToken ct);
    /// <summary>Kinds `ask`, `quest` and `question`.</summary>
    IReadOnlyList<IRowSource> Rows { get; }
}
