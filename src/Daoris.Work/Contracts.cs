using Daoris.Access;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Work;

/// <summary>Where the home is (the logs and the policy files live under it, never in a repository), and the bus the composition shares.</summary>
public sealed record WorkOptions(string Home, Bus Bus, IClock? Clock = null, IActors? Actors = null)
{
    /// <summary>Whether a subject's own row has left the window (a delivery run finished a day ago, as Delivery says): its ended questions leave with it.</summary>
    public Func<string, bool>? Gone { get; init; }

    /// <summary>The roles the host casts at the machine outside any repository's set-up, and the agents and accounts each may be cast to, read when the rows are built so a new account shows (an offer is an agent and one of its accounts: `Account` is the account's id, or `any`; `Name` the account's name as the owner gave it where it is one); the window's Settings offers a form for each.</summary>
    public (IReadOnlyList<string> Roles, Func<IReadOnlyList<(string Agent, string Account, string? Name)>> Offers)? Machine { get; init; }
}

public sealed record AskId(string Value);
/// <summary>The owner's words and what a done must show.</summary>
public sealed record Requirement(string Words, string? Shows);
/// <summary>What the owner's card offers a rule for: the asking role and the narrow patterns Claude Code's "don't ask again" would suggest, one a simple command of the
/// ask (five at most), which the owner may widen.</summary>
public sealed record Suggestion(string Role, IReadOnlyList<string> Patterns)
{
    public const int Most = 5;
}
/// <summary>A close: Done only on code's proof (a landed witness bound to the quest) or, where the work changed nothing, by the owner's own Finish (Unchanged, By
/// the owner's actor); Declined only with a reason. An agent's word is none of them.</summary>
public abstract record Closing
{
    public sealed record Done(BoundWitness Witness) : Closing;
    public sealed record Unchanged(Actor By) : Closing;
    public sealed record Declined(string Reason) : Closing;
}

/// <summary>What the unit says when it will not act: the reason as words for a row, English for the caller.</summary>
public sealed class WorkRefusedException(Words reason, string message) : Exception(message)
{
    public Words Reason { get; } = reason;
    public const string Cycle = "work.refused.cycle";
}

public interface IWork
{
    /// <summary>The owner's words, verbatim.</summary>
    Task<AskId> AskAsync(string words, IReadOnlyList<Requirement> requirements, CancellationToken ct);
    Task<SessionId> PublishAsync(AskId ask, RepoId repo, string title, string brief, CancellationToken ct);
    /// <summary>The part <paramref name="from"/> already asked of the repository under this title, else null; checked before anyone is asked. Refused (`cycle`) where a quest up
    /// the chain from <paramref name="from"/>, itself included, is the repository's; refused (`title`) where another quest holds the title.</summary>
    SessionId? PartOf(SessionId from, RepoId repo, string title);
    /// <summary>The parts <paramref name="from"/> asked, each with its repository and title: what its session is owed a reply for, read from the ledger.</summary>
    IReadOnlyList<(SessionId Part, string Repo, string Title)> PartsOf(SessionId from);
    /// <summary>The quest's title and brief and the owner's words of its ask, read from the ledger; refused (`quest`) where there is none.</summary>
    (string Title, string Brief, string Ask) QuestOf(SessionId quest);
    /// <summary>The session of <paramref name="from"/> asks the repository for work: a quest of the same ask taken by <paramref name="taker"/> in the same write, and the one `part`
    /// request about it on the bus (a term of a week). The same part asked again is the one it asked.</summary>
    Task<SessionId> AskPartAsync(SessionId from, RepoId repo, string title, string brief, string taker, CancellationToken ct);
    /// <summary>Until the part's request ended, then its reply: the landed `line@tip` as evidence, or the reason it was given up, or `TimedOut` at its term.</summary>
    Task<Reply> ReplyAsync(SessionId part, CancellationToken ct);
    /// <summary>A brainstorm: the question to each agent cast to the `panel` role at its place in one round, then the supervisor's synthesis of
    /// their lists; asked as <paramref name="asker"/>, its questions taken once read.</summary>
    Task<PanelAnswer> PanelAsync(Question question, Actor asker, CancellationToken ct);
    /// <summary>Atomic: of two takers one wins; the other gets false. The winner taking again is told it holds the quest (true).</summary>
    Task<bool> TakeAsync(SessionId quest, string taker, CancellationToken ct);
    Task CloseAsync(SessionId quest, Closing closing, CancellationToken ct);
    /// <summary>The policy decision point (D394) that the enforcement points evaluate against and root's writes go through: this unit asks what it decides, and never decides.</summary>
    Daoris.Access.Gate Access { get; }
    /// <summary>To a role's holder, vacant when none holds it or its holder failed, or to the owner; the final exit when nobody can answer. Asked as <paramref name="asker"/>,
    /// the minted actor of whoever asks (a run's, an intake's, a part's), recorded on the question; an actor this home never minted asks nothing. Each question opens one bus
    /// request of kind `review`, ended with its answer or its withdrawal, whose id comes back with the question's: the same ask while the question waits is the same request.</summary>
    Task<Asked> AskAsync(Question question, Actor asker, CancellationToken ct);
    /// <summary>How many of a subject's ended questions (a line's, an ask's) no row shows: its row counts them. Counted once a change, so asking line by line reads nothing.</summary>
    long QuestionsEarlier(string subject);
    /// <summary>Raised after a change of the questions moved a subject's count of earlier questions, so a row that shows it is built again then.</summary>
    event Action? EarlierChanged;
    /// <summary>The actor is the one the channel the answer came through was opened to, never named in the answer. The owner's questions take the owner;
    /// an answer from a session of the asker or of a maker of the work judged is refused as `own-work`. Tier is what the answering session ran on.</summary>
    Task AnswerAsync(QuestionId id, Daoris.Kernel.Outcome outcome, string words, Actor by, CancellationToken ct, string? tier = null);
    /// <summary>The reply of the question's request, one of the five outcomes, once it ended: who answered and the tier, and the reason and holders' requests only the question keeps;
    /// `TimedOut` at its deadline. The request stays in the bus's log, so a wait that was cancelled or a restart reads the answer again: no receipt is written.</summary>
    Task<QuestionAnswer> HeardAsync(Asked asked, CancellationToken ct);
    /// <summary>The asker needs the answer no more: the question is withdrawn and its requests end, refused. True when this withdrew it; false when it was answered or withdrawn already.</summary>
    Task<bool> WithdrawAsync(Asked asked, Actor asker, CancellationToken ct);
    /// <summary>Kinds `ask`, `quest` and `question`.</summary>
    IReadOnlyList<IRowSource> Rows { get; }
}
