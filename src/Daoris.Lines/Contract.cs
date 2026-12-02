using Daoris.Agents;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Daoris.Work;

namespace Daoris.Lines;

/// <summary>The quest's id.</summary>
public sealed record LineId(string Value);

/// <summary>Ordinary words ride the next turn's end; a `now` word stops the turn first, and only the owner's is one.</summary>
public enum Level { Ordinary, Now }

public interface ILines
{
    /// <summary>Takes the quest, starts its run, opens the builder on the run's copy.</summary>
    Task<LineId> StartAsync(QuestId quest, RepoId repo, CancellationToken ct);
    Task SayAsync(LineId line, string words, Level level, string by, CancellationToken ct);
    /// <summary>The next part on another agent, briefed.</summary>
    Task HandOverAsync(LineId line, AgentId agent, string by, CancellationToken ct);
    Task StopAsync(LineId line, string reason, CancellationToken ct);
    /// <summary>Kind `line`, its parts as children (rows of kind `part`).</summary>
    IRowSource Rows { get; }
}

/// <summary>A line refused an act. Reason names why among that act's refusals (the window words it as `lines.refused.&lt;verb&gt;.&lt;reason&gt;` with Args);
/// the message says it in English, for a command line.</summary>
public sealed class LineRefusedException(string reason, string message, IReadOnlyDictionary<string, string> args) : InvalidOperationException(message)
{
    public string Reason { get; } = reason;
    public IReadOnlyDictionary<string, string> Args { get; } = args;
}

/// <summary>The default: no role has a supervisor, so a line that must ask waits and says so.</summary>
public sealed class NobodySupervises : ISupervision
{
    public Task<string?> AskAsync(string role, string line, string question, CancellationToken ct, string? about = null) => Task.FromResult<string?>(null);
    public Task<string?> TellAsync(string role, string line, string words, CancellationToken ct) => Task.FromResult<string?>(null);
    public Task<HolderAnswer> AnsweredAsync(string question, CancellationToken ct) => throw new InvalidOperationException("nobody was asked");
    public Task TakeAsync(string line, string question, CancellationToken ct) => Task.CompletedTask;
}

/// <summary>An account of an agent as a line sees it now: whether a part can open on it, and where it is not ready, when it is believed to
/// be (null: not by waiting).</summary>
public sealed record AccountReading(AccountId Id, bool Ready, DateTimeOffset? ReadyAt);

/// <summary>What a line reads of accounts when a part must go somewhere: the accounts of an agent in the order to try them, and the one the
/// owner picked for a line, if any (a line is never moved off it). Changed is raised after each change of an account: a line that waits for one is
/// looked at again then, never on a period.</summary>
public interface ILineAccounts
{
    IReadOnlyList<AccountReading> Of(AgentId agent);
    AccountId? PickedFor(LineId line);
    event Action? Changed;
}

/// <summary>The default: no account is known, so a part that must go elsewhere holds with its reason.</summary>
public sealed class NoAccounts : ILineAccounts
{
    public IReadOnlyList<AccountReading> Of(AgentId agent) => [];
    public AccountId? PickedFor(LineId line) => null;
    public event Action? Changed { add { } remove { } }
}

/// <summary>Agents' accounts as lines read them; the owner's picks are given by <paramref name="picked"/>.</summary>
public sealed class FleetAccounts(Accounts accounts, Func<LineId, AccountId?>? picked = null) : ILineAccounts
{
    public IReadOnlyList<AccountReading> Of(AgentId agent) =>
        [.. accounts.Of(agent).Select(a => new AccountReading(a.Id, a.State is AccountState.Ready or AccountState.NearLimit, a.State == AccountState.Limited ? a.LimitedUntil : null))];

    public AccountId? PickedFor(LineId line) => picked?.Invoke(line);

    public event Action? Changed
    {
        add => accounts.Changed += value;
        remove => accounts.Changed -= value;
    }
}

/// <summary>What the lines work with. State is where each line keeps its fact log; Builder is the agent the `builder` role casts.</summary>
public sealed record LinesOptions(IWork Work, IDelivery Delivery, ICopies Copies, IAgents Agents, string State, AgentId Builder, IActors Actors)
{
    /// <summary>The owner's name on a word; only that name's `now` stops a turn.</summary>
    public const string Owner = "owner";

    public IClock? Clock { get; init; }
    /// <summary>The agents the `builder` role casts after Builder, in order: where a part goes when no account of the one before is ready.</summary>
    public IReadOnlyList<AgentId> Then { get; init; } = [];
    public ILineAccounts Accounts { get; init; } = new NoAccounts();
    public ISupervision Supervision { get; init; } = new NobodySupervises();
    /// <summary>An account as the owner knows it; its id by default.</summary>
    public Func<AccountId, string> AccountName { get; init; } = id => id.Value;
    /// <summary>The maker's `Co-Authored-By` line the builder is told to end each commit message with; none when null.</summary>
    public string? Trailer { get; init; }
    /// <summary>Who each role is cast to, and where a repository sits: the builder's start carries the model and effort its role is cast with.</summary>
    public ICasting Casting { get; init; } = new NobodyCasts();
    /// <summary>Whether the home knows a repository by name: a builder's linked quest may go only to one it knows.</summary>
    public Func<string, bool> Known { get; init; } = _ => false;
    /// <summary>Starts the line of a quest a builder published for another repository; the composition wires it (a line has no handle on the start).</summary>
    public Func<QuestId, RepoId, Task> StartQuest { get; init; } = (_, _) => Task.CompletedTask;
    /// <summary>How long a question put to a role or the owner may wait before its ask is denied.</summary>
    public TimeSpan AskWithin { get; init; } = TimeSpan.FromMinutes(10);
    /// <summary>A role holder's turn (the casting's `turnMinutes`, read when asked): the supervisor asked about a stall has that long, then the owner is told.</summary>
    public Func<TimeSpan> Turn { get; init; } = () => TimeSpan.FromMinutes(30);
    /// <summary>What a brief may weigh (a Han, kana or Hangul character weighs 3).</summary>
    public int BriefBound { get; init; } = 40_000;
    /// <summary>The bus whose timers wake a line when what it waits for is due (a retry, an account's reset, a try after a failed open or a fault); with
    /// none, nothing is due at a time: a line is looked at at its start and on the words, facts and account changes that come to it.</summary>
    public Bus? Bus { get; init; }
}
