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
    /// <summary>The builder's `ask`: a question to the role's holder about this line, up its line when vacant; the answer as words (`YES: ...`,
    /// `NO: ...`, or why none came) once it comes or its deadline passes. It is the agent's channel: never an owner's answer.</summary>
    Task<string> AskAsync(LineId line, string role, string words, CancellationToken ct);
    /// <summary>The builder's `say`: a word to the line's supervisor; false when nobody supervises the build role.</summary>
    Task<bool> SayToSupervisorAsync(LineId line, string words, CancellationToken ct);
    Task LookAsync(CancellationToken ct);
    /// <summary>Kind `line`, its parts as children (rows of kind `part`).</summary>
    IRowSource Rows { get; }
}

/// <summary>The default: no role has a supervisor, so a line that must ask waits and says so.</summary>
public sealed class NobodySupervises : ISupervision
{
    public Task<bool> AskAsync(string role, string line, string question, CancellationToken ct) => Task.FromResult(false);
}

/// <summary>An account of an agent as a line sees it now: whether a part can open on it, and where it is not ready, when it is believed to
/// be (null: not by waiting).</summary>
public sealed record AccountReading(AccountId Id, bool Ready, DateTimeOffset? ReadyAt);

/// <summary>What a line reads of accounts when a part must go somewhere: the accounts of an agent in the order to try them, and the one the
/// owner picked for a line, if any (a line is never moved off it).</summary>
public interface ILineAccounts
{
    IReadOnlyList<AccountReading> Of(AgentId agent);
    AccountId? PickedFor(LineId line);
}

/// <summary>The default: no account is known, so a part that must go elsewhere holds with its reason.</summary>
public sealed class NoAccounts : ILineAccounts
{
    public IReadOnlyList<AccountReading> Of(AgentId agent) => [];
    public AccountId? PickedFor(LineId line) => null;
}

/// <summary>Agents' accounts as lines read them; the owner's picks are given by <paramref name="picked"/>.</summary>
public sealed class FleetAccounts(Accounts accounts, Func<LineId, AccountId?>? picked = null) : ILineAccounts
{
    public IReadOnlyList<AccountReading> Of(AgentId agent) =>
        [.. accounts.Of(agent).Select(a => new AccountReading(a.Id, a.State is AccountState.Ready or AccountState.NearLimit, a.State == AccountState.Limited ? a.LimitedUntil : null))];

    public AccountId? PickedFor(LineId line) => picked?.Invoke(line);
}

/// <summary>What the lines work with. State is where each line keeps its fact log; Builder is the agent the `build` role casts.</summary>
public sealed record LinesOptions(IWork Work, IDelivery Delivery, ICopies Copies, IAgents Agents, string State, AgentId Builder)
{
    /// <summary>The owner's name on a word; only that name's `now` stops a turn.</summary>
    public const string Owner = "owner";

    public IClock? Clock { get; init; }
    /// <summary>The agents the `build` role casts after Builder, in order: where a part goes when no account of the one before is ready.</summary>
    public IReadOnlyList<AgentId> Then { get; init; } = [];
    public ILineAccounts Accounts { get; init; } = new NoAccounts();
    public ISupervision Supervision { get; init; } = new NobodySupervises();
    /// <summary>An account as the owner knows it; its id by default.</summary>
    public Func<AccountId, string> AccountName { get; init; } = id => id.Value;
    /// <summary>The maker's `Co-Authored-By` line the builder is told to end each commit message with; none when null.</summary>
    public string? Trailer { get; init; }
    /// <summary>Who each role is cast to, and where a repository sits: the builder's start carries the model and effort its role is cast with.</summary>
    public ICasting Casting { get; init; } = new NobodyCasts();
    /// <summary>How long a question put to a role or the owner may wait before its ask is denied.</summary>
    public TimeSpan AskWithin { get; init; } = TimeSpan.FromMinutes(10);
    /// <summary>The door a builder asks through: the connector its start is given for a line; none when null.</summary>
    public Func<string, Connector>? ConnectorFor { get; init; }
    /// <summary>What a brief may weigh (a Han, kana or Hangul character weighs 3).</summary>
    public int BriefBound { get; init; } = 40_000;
}
