using Daoris.Access;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Work;

/// <summary>Where the home is (the logs and the policy files live under it, never in a repository), and the bus the composition shares.</summary>
public sealed record WorkOptions(string Home, Bus Bus, IClock? Clock = null, IActors? Actors = null)
{
    /// <summary>Whether a subject's own row has left the window (a landing finished a day ago, as Delivery says): its ended questions leave with it.</summary>
    public Func<string, bool>? Gone { get; init; }

    /// <summary>The roles the host casts at the machine outside any repository's set-up, and the agents and accounts each may be cast to, read when the rows are built so a new account shows (an offer is an agent and one of its accounts: `Account` is the account's id, or `any`; `Name` the account's name as the owner gave it where it is one); the window's Settings offers a form for each.</summary>
    public (IReadOnlyList<string> Roles, Func<IReadOnlyList<(string Agent, string Account, string? Name)>> Offers)? Machine { get; init; }
}

/// <summary>A session's title and brief, and the words of what was said that it came of, as the ledger holds them.</summary>
public sealed record SessionWords(string Title, string Brief, string Said);
/// <summary>What the owner said, as the ledger's `said` fact names it.</summary>
public sealed record SaidId(string Value);
/// <summary>What the owner's card offers a rule for: the asking role and the narrow patterns Claude Code's "don't ask again" would suggest, one a simple command of the
/// ask (five at most), which the owner may widen.</summary>
public sealed record Suggestion(string Role, IReadOnlyList<string> Patterns)
{
    public const int Most = 5;
}

/// <summary>What the unit says when it will not act: the reason as words for a row, English for the caller.</summary>
public sealed class WorkRefusedException(Words reason, string message) : Exception(message)
{
    public Words Reason { get; } = reason;
    public const string Cycle = "work.refused.cycle";
}

public interface IWork
{
    /// <summary>What <paramref name="by"/> said, verbatim: the ledger's `said`.</summary>
    Task<SaidId> SayAsync(string words, Actor by, CancellationToken ct);
    /// <summary>A session for what was said, opened by <paramref name="by"/>: the ledger's `opened`. It is open until it exits, and nobody takes it: whoever starts its line finds it here (<see cref="Open"/>).</summary>
    Task<SessionId> OpenAsync(SaidId said, RepoId repo, string title, string brief, Actor by, CancellationToken ct);
    /// <summary>The sessions opened and not exited, each with its repository: what a host's start looks at for a line to start.</summary>
    IReadOnlyList<(SessionId Session, RepoId Repo)> Open();
    /// <summary>The part <paramref name="from"/> already asked of the repository under this title, else null; checked before anyone is asked. Refused (`cycle`) where a session up
    /// the chain from <paramref name="from"/>, itself included, is the repository's; refused (`title`) where another session holds the title.</summary>
    SessionId? PartOf(SessionId from, RepoId repo, string title);
    /// <summary>The parts <paramref name="from"/> asked, each with its repository and title: what its session is owed a reply for, read from the ledger.</summary>
    IReadOnlyList<(SessionId Part, string Repo, string Title)> PartsOf(SessionId from);
    /// <summary>The session's title and brief and the words of what was said, read from the ledger; null where there is none.</summary>
    SessionWords? SessionOf(SessionId session);
    /// <summary>The session of <paramref name="from"/> asks the repository for work: a session of the same said, and the one `part` request about it on the bus (a term of a
    /// week). The same part asked again is the one it asked.</summary>
    Task<SessionId> AskPartAsync(SessionId from, RepoId repo, string title, string brief, Actor by, CancellationToken ct);
    /// <summary>Until the part's request ended, then its reply: the landed `line@tip` as evidence, or the reason it was given up, or `TimedOut` at its term.</summary>
    Task<Reply> ReplyAsync(SessionId part, CancellationToken ct);
    /// <summary>A brainstorm: the question to each agent cast to the `panel` role at its place in one round, then the supervisor's synthesis of
    /// their lists; asked as <paramref name="asker"/>, its questions taken once read.</summary>
    Task<PanelAnswer> PanelAsync(Question question, Actor asker, CancellationToken ct);
    /// <summary>The session exits: landed (<paramref name="landed"/>, `line@tip`, which no other session's exit holds), or given up (<paramref name="reason"/>), or with neither: nothing
    /// to land, by <paramref name="by"/>. The same exit again is one; a different one is refused (`closed`). It ends the part's request.</summary>
    Task ExitAsync(SessionId session, string? landed, string? reason, Actor by, CancellationToken ct);
    /// <summary>The policy decision point (D394) that the enforcement points evaluate against and root's writes go through: this unit asks what it decides, and never decides.</summary>
    Daoris.Access.Gate Access { get; }
    /// <summary>To a role's holder, vacant when none holds it or its holder failed, or to the owner; the final exit when nobody can answer. Asked as <paramref name="asker"/>,
    /// the minted actor of whoever asks (a session's, an intake's, a part's), recorded on the question; an actor this home never minted asks nothing. Each question opens one bus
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
    /// <summary>Kinds `ask`, `session` and `question`.</summary>
    IReadOnlyList<IRowSource> Rows { get; }
}
