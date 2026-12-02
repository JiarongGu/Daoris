using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Work;

/// <summary>Where the home is (risk.json and the logs live under it, never in a repository), and the bus the composition shares.</summary>
public sealed record WorkOptions(string Home, Bus Bus, IClock? Clock = null, IActors? Actors = null)
{
    /// <summary>Whether a subject's own row has left the window (a delivery run finished a day ago, as Delivery says): its ended questions leave with it.</summary>
    public Func<string, bool>? Gone { get; init; }

    /// <summary>The roles the host casts at the machine outside any repository's set-up, and the agents and accounts each may be cast to; the window's Settings offers a form for each.</summary>
    public MachineCasting? Machine { get; init; }
}

/// <summary>The roles cast at the machine outside set-up, and what may hold them now (read when the rows are built, so a new account shows).</summary>
public sealed record MachineCasting(IReadOnlyList<string> Roles, Func<IReadOnlyList<CastOffer>> Offers);

/// <summary>One pick of the casting form: an agent and one of its accounts (`Account` is the account's id, or `any`), `Name` the account's name as the owner gave it where it is one.</summary>
public sealed record CastOffer(string Agent, string Account, string? Name = null);

public sealed record AskId(string Value);
/// <summary>The owner's words and what a done must show.</summary>
public sealed record Requirement(string Words, string? Shows);
/// <summary>An act of Daoris's own (never a command: those are permission asks): its kind (from the door it uses), its place ("machine", "machine/workspace",
/// "machine/workspace/repository") and its actor.</summary>
public sealed record Act(string Kind, string Place, string Actor, IReadOnlyList<string> Paths);

/// <summary>A harness's ask to run a command or a tool, for the one ruler of permission asks: the asking role, its place and actor, and each simple command it
/// lowers to, as whether a rule's pattern matches it (Lines lowers it to argv, as Claude Code and Codex do); none where it cannot be lowered, so the owner
/// answers. Its questions name the kind <see cref="Kind"/>.</summary>
public sealed record PermissionAct(string Role, string Place, string Actor, IReadOnlyList<Func<string, bool>> Parts)
{
    public const string Kind = "permission.ask";
}

/// <summary>What the owner's card offers a rule for: the asking role and the narrow patterns Claude Code's "don't ask again" would suggest, one a simple command of the
/// ask (five at most), which the owner may widen.</summary>
public sealed record Suggestion(string Role, IReadOnlyList<string> Patterns)
{
    public const int Most = 5;
}

/// <summary>A rule of the one ruler for permission asks: for the asking role at a place (and below), a pattern of argv tokens (a last `*` any remaining tokens,
/// then `!&lt;glob&gt;` tokens none of them may match; `{repo}/&lt;glob&gt;` a place inside the line's copy) and its answer: `allow`, `role:&lt;r&gt;` (that role's
/// holder reviews it) or `owner`. Made when and by whom (`seed`, for the few a home starts with), last used and how often.</summary>
public sealed record AskRule(string Role, string Place, string Pattern, string Answer, DateTimeOffset Made, string By, DateTimeOffset? Used = null, int Uses = 0);
public enum Class { None, Role, Owner }
public sealed record Verdict(Class Class, string? Role, string Rule, string Reason, bool Paths = false);

/// <summary>A close: Done only on code's proof (a landed witness bound to the quest) or, where the work changed nothing, by the owner's own Finish (Unchanged, By
/// the owner's actor); Declined only with a reason. An agent's word is none of them.</summary>
public abstract record Closing
{
    public sealed record Done(BoundWitness Witness) : Closing;
    public sealed record Unchanged(string By) : Closing;
    public sealed record Declined(string Reason) : Closing;
}

/// <summary>One row of the risk record. A class outside none, role and owner reads owner. With Paths (globs from the repository, as the ruler's `{repo}/&lt;glob&gt;`) the row
/// applies only to an act one of whose paths matches one of them; without, to every act of its kind and place.</summary>
public sealed record RiskRow(string Kind, string Place, string Class, string? Role, IReadOnlyList<string>? Paths = null)
{
    public bool Equals(RiskRow? other) => other is not null && (Kind, Place, Class, Role) == (other.Kind, other.Place, other.Class, other.Role) && (Paths ?? []).SequenceEqual(other.Paths ?? []);

    public override int GetHashCode() => HashCode.Combine(Kind, Place, Class, Role, (Paths ?? []).Count);
}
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
    /// <summary>A quest published under the ask of <paramref name="from"/> (a lane of that ask in another repository, its correlation the ask's) and taken by
    /// <paramref name="taker"/> in the same write, so a start a host's end cut short finds it held; its brief carries the ask's requirements. The same link
    /// asked again (from that quest, for that repository, of that title) is the quest it published.</summary>
    Task<QuestId> LinkAsync(QuestId from, RepoId repo, string title, string brief, string taker, CancellationToken ct);
    /// <summary>The quest such a link published already, else null; refused (`title`) where another quest holds the title, so it is checked before anyone
    /// is asked.</summary>
    QuestId? Linked(QuestId from, RepoId repo, string title);
    /// <summary>A brainstorm: the question to each agent cast to the `panel` role at its place in one round, then the supervisor's synthesis of
    /// their lists; asked as <paramref name="asker"/>, its questions taken once read.</summary>
    Task<PanelAnswer> PanelAsync(Question question, Actor asker, CancellationToken ct);
    /// <summary>Atomic: of two takers one wins; the other gets false. The winner taking again is told it holds the quest (true).</summary>
    Task<bool> TakeAsync(QuestId quest, string taker, CancellationToken ct);
    Task CloseAsync(QuestId quest, Closing closing, CancellationToken ct);
    /// <summary>Pure of any model; the record is read from memory while its file is as it was.</summary>
    Verdict Judge(Act act);
    /// <summary>The one ruler for permission asks: the strictest answer of the rules whose pattern matches (the owner, a role, allow), the owner where none does.</summary>
    Verdict Permit(PermissionAct ask);
    /// <summary>Only a proposal: nothing changes until the owner's channel accepts it.</summary>
    Task<Proposal> ProposeAsync(IReadOnlyList<RiskRow> rows, CancellationToken ct);
    Task AcceptAsync(string proposalId, string digest, Actor by, CancellationToken ct);
    /// <summary>To a role's holder, up its line when vacant, or to the owner; the final exit when nobody can answer. Asked as <paramref name="asker"/>,
    /// the minted actor of whoever asks (a run's, an intake's, a part's), recorded on the question; an actor this home never minted asks nothing.</summary>
    Task<QuestionId> AskAsync(Question question, Actor asker, CancellationToken ct);
    /// <summary>How many of a subject's ended questions (a line's, an ask's) no row shows: its row counts them. Counted once a change, so asking line by line reads nothing.</summary>
    long QuestionsEarlier(string subject);
    /// <summary>Raised after a change of the questions moved a subject's count of earlier questions, so a row that shows it is built again then.</summary>
    event Action? EarlierChanged;
    /// <summary>The actor is the one the channel the answer came through was opened to, never named in the answer. The owner's questions take the owner;
    /// an answer from a family of the asker or of a maker of the work judged is refused as `own-work`. Tier is what the answering session ran on.</summary>
    Task AnswerAsync(QuestionId id, Daoris.Kernel.Outcome outcome, string words, Actor by, CancellationToken ct, string? tier = null);
    /// <summary>The question's answer, one of the five outcomes, once it has one: read from its facts, and `TimedOut` at its deadline. Asking again
    /// with the same asker, role, place and subject returns the same question until its asker takes the answer, so a wait that was cancelled or a
    /// restart reads the answer that came while nobody awaited it.</summary>
    Task<QuestionAnswer> AnsweredAsync(QuestionId id, CancellationToken ct);
    /// <summary>The asker's receipt, written by its own actor once it has acted on the answer; the next ask with the same key is a new question. True
    /// when this wrote it; false when there is no answer yet or it was taken.</summary>
    Task<bool> TakeAnswerAsync(QuestionId id, Actor asker, CancellationToken ct);
    /// <summary>Kinds `ask`, `quest` and `question`.</summary>
    IReadOnlyList<IRowSource> Rows { get; }
}
