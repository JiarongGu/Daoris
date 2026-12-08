using Daoris.Access;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Work;

/// <summary>Where the home is (the logs and the policy files live under it, never in a repository), and the bus the composition shares.</summary>
public sealed record WorkOptions(string Home, Bus Bus, TimeProvider? Clock = null, IActors? Actors = null)
{
    /// <summary>Whether a subject's own row has left the window (a landing finished a day ago, as Delivery says): its ended questions leave with it.</summary>
    public Func<string, bool>? Gone { get; init; }

    /// <summary>The roles the host casts at the machine outside any repository's set-up, and the agents and accounts each may be cast to, read when the rows are built so a new account shows (an offer is an agent and one of its accounts: `Account` is the account's id, or `any`; `Name` the account's name as root gave it where it is one); the window's Settings offers a form for each.</summary>
    public (IReadOnlyList<string> Roles, Func<IReadOnlyList<(string Agent, string Account, string? Name)>> Offers)? Machine { get; init; }

    /// <summary>Starts the session of a ledger session just opened (or found again, where a part is asked twice), outside the caller: the composition wires it to SessionManager. None: nothing is started.</summary>
    public Action<SessionId, RepoId>? Start { get; init; }

    /// <summary>Where a repository sits ("machine/group/repository"), which the gate decides `ask.part` at; the machine where the composition names no more.</summary>
    public Func<RepoId, string>? PlaceOf { get; init; }

    /// <summary>What the work area says of a word a rule's `{repo}/` token is matched against, read afresh at each decision. Required: a composition that left it out would send every `{repo}` rule to root without a word.</summary>
    public required IWorkArea Area { get; init; }

    /// <summary>What admits a holder's session (its key is the question's id): a question held at a role whose holder waits for the machine says why on its row.</summary>
    public required Scheduler Scheduler { get; init; }
}

/// <summary>A session to open at a repository, by the one path (<see cref="IWork.PartAsync"/>). Said is root's words it comes of (root's say), From the session whose part it is
/// (a part asked); the gate decides `ask.part` for a caller that is not root as the caller's own role at the repository's own place (never as the caller claims); Card says
/// the question put where the decision asks (none: a card with no words), as any act's is.</summary>
public sealed record PartAsk(RepoId Repo, string Title, string Brief)
{
    public SaidId? Said { get; init; }
    public SessionId? From { get; init; }
    public ActAsk? Card { get; init; }
    /// <summary>Writes the said where the caller has not (her turn's words), called once the decision lets the part open.</summary>
    public Func<Task<SaidId>>? Saying { get; init; }

    /// <summary>Root's words as a session: its title the first line, its brief the words verbatim.</summary>
    public static PartAsk OfWords(RepoId repo, SaidId said, string words) => new(repo, Ledger.TitleOf(words), words) { Said = said };
}

/// <summary>How a part was asked: its session where it opened (or was there already), what the resolver answered where one was asked, and the outcome (`Pass` where it opened; a
/// no, or `Refused` with no answer where a rule denies it).</summary>
public sealed record Parted(SessionId? Session, QuestionAnswer? Answered, Daoris.Kernel.Outcome Outcome);

/// <summary>An act of a caller (its `Kind` the kernel act's, <see cref="Act.Kind"/>), decided as its own role at its repository's place (the machine where it names none) and, where the gate says ask, put as a card: `Words` and `Evidence` are what the card says, `Agent` the model behind the caller, `Within` how long the answer may take.</summary>
public sealed record ActAsk(string Kind, RepoId? Repo, string Words, string Agent, TimeSpan Within, string? Evidence = null)
{
    /// <summary>The places and paths the act names; for a `run`, the command it lowers to (<see cref="Act.Command"/>) and the narrow patterns its card suggests (<see cref="Suggestion"/>).</summary>
    public string? Places { get; init; }
    public string? Tool { get; init; }
    public IReadOnlyList<string>? Paths { get; init; }
    public ActCommand? Command { get; init; }
    public IReadOnlyList<string>? Patterns { get; init; }
    /// <summary>What names the question: the asker's label (its id's front; the asking role where none) and the subject its row counts under (the role where none).</summary>
    public string? Label { get; init; }
    public string? Subject { get; init; }
    /// <summary>Told when the question is put, with whether it stands at root: a caller's facts around the wait (a builder's session while root's card stands).</summary>
    public Action<Asked, bool>? OnAsked { get; init; }
    /// <summary>Told once, however the wait came to an end, with the answer's outcome where there was one: before anything the answer lets go on.</summary>
    public Action<Daoris.Kernel.Outcome?>? OnEnded { get; init; }
}

/// <summary>How an act was decided: `Pass` where it may go on (allowed, or the card's yes); a no, a timeout, or `Refused` with no answer where a rule denies it. `Resolver` is the role the card was put to (null: root's, or none was put).</summary>
public sealed record Acted(Daoris.Kernel.Outcome Outcome, QuestionAnswer? Answered, string? Resolver = null);

/// <summary>A session's title and brief, and the words of what was said that it came of, as the ledger holds them.</summary>
public sealed record SessionWords(string Title, string Brief, string Said);
/// <summary>What root said, as the ledger's `said` fact names it.</summary>
public sealed record SaidId(string Value);
/// <summary>What root's card offers a rule for: the asking role and the narrow patterns Claude Code's "don't ask again" would suggest, one a simple command of the
/// ask (five at most), which root may widen; for a held act (<c>Act</c>) it is the act alone, whose always is the role's allow at the place. <c>Beneath</c> is the stricter rule that still decides the ask with every suggested allow added: then the card offers once and no, and names it.</summary>
public sealed record Suggestion(string Role, IReadOnlyList<string> Patterns, string? Act = null)
{
    public const int Most = 5;
    public Daoris.Access.Rule? Beneath { get; init; }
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
    /// <summary>The sessions opened and not exited, each with its repository: what a host's start looks at for a session to start. A session is open until it exits, and nobody takes it.</summary>
    IReadOnlyList<(SessionId Session, RepoId Repo)> Open();
    /// <summary>The parts <paramref name="from"/> asked, each with its repository and title: what its session is owed a reply for, read from the ledger.</summary>
    IReadOnlyList<(SessionId Part, string Repo, string Title, DateTimeOffset Opened)> PartsOf(SessionId from);
    /// <summary>How a session exited, as the ledger holds it: whether it did, the landed `line@tip`, or the reason it was given up; neither where it had nothing to land.</summary>
    (bool Exited, string? Landed, string? Reason) ExitOf(SessionId session);
    /// <summary>Raised after the ledger wrote a session's exit and its request was ended: whoever asked how sessions end reads <c>ExitOf</c> again.</summary>
    event Action? Exited;
    /// <summary>The title, brief and said words of every session by its id, from one read of the ledger.</summary>
    IReadOnlyDictionary<string, SessionWords> WordsOfSessions();
    /// <summary>The one path that opens a session at a repository: the cycle refusal; then, for a caller that is not root, the gate's decision of `ask.part` at the repository's place
    /// (allow goes on, deny refuses with no card, an ask is put as <see cref="PartAsk.Card"/> says); then `opened` (of root's said, or of the asking session's, whose part it is),
    /// the session's start (<see cref="WorkOptions.Start"/>) and, for a part asked, its one `part` request (a term of a week). The same part asked again is the one it asked.</summary>
    Task<Parted> PartAsync(PartAsk ask, Actor by, CancellationToken ct);
    /// <summary>The one path that decides an act as the caller's own role at a place and puts it: root goes on, allow goes on, deny refuses with no card, an ask is put as a card and its answer decides (the card offers
    /// each rule that would change the decision: a held act's an allow, a command's its patterns').</summary>
    Task<Acted> ActAsync(ActAsk ask, Actor by, CancellationToken ct);
    /// <summary>Where an act at a repository is decided, "machine/..." (the machine for none): the resource's own place, never the caller's.</summary>
    string PlaceOf(RepoId? repo);
    /// <summary>A question put, heard and withdrawn if the wait is given up: the one put, of an act's card and of a caller's own question to a role. `asked` is told once it stands.</summary>
    Task<QuestionAnswer> PutAsync(Question question, Actor by, CancellationToken ct, Action<Asked>? asked = null);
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
    /// <summary>To a role's holder, vacant when none holds it or its holder failed, or to root; the final exit when nobody can answer. Asked as <paramref name="asker"/>,
    /// the minted actor of whoever asks (a session's, a part's), recorded on the question; an actor this home never minted asks nothing. Each question opens one bus
    /// request of kind `review`, ended with its answer or its withdrawal, whose id comes back with the question's: the same ask while the question waits is the same request.</summary>
    Task<Asked> AskAsync(Question question, Actor asker, CancellationToken ct);
    /// <summary>How many of a subject's ended questions (a session's, an ask's) no row shows: its row counts them. Counted once a change, so asking session by session reads nothing.</summary>
    long QuestionsEarlier(string subject);
    /// <summary>Raised after a change of the questions moved a subject's count of earlier questions, so a row that shows it is built again then.</summary>
    event Action? EarlierChanged;
    /// <summary>The actor is the one the channel the answer came through was opened to, never named in the answer. Root's questions take root;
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
