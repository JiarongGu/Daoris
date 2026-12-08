using Daoris.Drivers;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Daoris.Work;

namespace Daoris.Sessions;


/// <summary>Ordinary words ride the next turn's end; a `now` word stops the turn first, and only the word of a caller holding `operate` is one.</summary>
public enum Level { Ordinary, Now }

/// <summary>A session refused an act. Reason names why among that act's refusals (the window words it as `lines.refused.&lt;verb&gt;.&lt;reason&gt;` with Args);
/// the message says it in English, for a command line.</summary>
public sealed class SessionRefusedException(string reason, string message, IReadOnlyDictionary<string, string> args) : InvalidOperationException(message)
{
    public string Reason { get; } = reason;
    public IReadOnlyDictionary<string, string> Args { get; } = args;
}

/// <summary>An account of an agent as a session sees it now: whether a part can open on it, and where it is not ready, when it is believed to
/// be (null: not by waiting).</summary>
public sealed record AccountReading(AccountId Id, bool Ready, DateTimeOffset? ReadyAt);

/// <summary>What a session reads of accounts when a part must go somewhere: the accounts of an agent in the order to try them, and the one the
/// root picked for a session, if any (a session is never moved off it). Changed is raised after each change of an account: a session that waits for one is
/// looked at again then, never on a period.</summary>
public interface ISessionAccounts
{
    IReadOnlyList<AccountReading> Of(AgentId agent);
    AccountId? PickedFor(SessionId session);
    event Action? Changed;
}

/// <summary>The default: no account is known, so a part that must go elsewhere holds with its reason.</summary>
public sealed class NoAccounts : ISessionAccounts
{
    public IReadOnlyList<AccountReading> Of(AgentId agent) => [];
    public AccountId? PickedFor(SessionId session) => null;
    public event Action? Changed { add { } remove { } }
}

/// <summary>Agents' accounts as sessions read them; root's picks are given by <paramref name="picked"/>.</summary>
public sealed class FleetAccounts(Accounts accounts, Func<SessionId, AccountId?>? picked = null) : ISessionAccounts
{
    public IReadOnlyList<AccountReading> Of(AgentId agent) =>
        [.. accounts.Of(agent).Select(a => new AccountReading(a.Id, a.State is AccountState.Ready or AccountState.NearLimit, a.State == AccountState.Limited ? a.LimitedUntil : null))];

    public AccountId? PickedFor(SessionId session) => picked?.Invoke(session);

    public event Action? Changed
    {
        add => accounts.Changed += value;
        remove => accounts.Changed -= value;
    }
}

/// <summary>What the sessions work with. State is where each session keeps its fact log; Builder is the agent the `builder` role casts.</summary>
public sealed record SessionManagerOptions(IWork Work, IDelivery Delivery, ICopies Copies, IAgents Agents, string State, AgentId Builder, IActors Actors)
{
    /// <summary>Whether a word is Daoris's own note (its units `lines` and `delivery`), untagged in a brief; every other speaker is tagged alike.</summary>
    public static bool Own(string by) => by is "lines" or "delivery";

    public TimeProvider? Clock { get; init; }
    public ISessionAccounts Accounts { get; init; } = new NoAccounts();
    /// <summary>The scheduler a session's next part is queued with (through the agents' door, `IAgents.Admit`): a change of it wakes the sessions that asked it.</summary>
    public required Scheduler Scheduler { get; init; }
    /// <summary>What names an account in the session's facts, rows and words: its kind and number (never the owner's label or who it is signed in as); its id by default.</summary>
    public Func<AccountId, string> AccountTag { get; init; } = id => id.Value;
    /// <summary>Who each role is cast to, and where a repository sits: the builder's start carries the model and effort its role is cast with.</summary>
    public ISeats Seats { get; init; } = new NobodySeats();
    /// <summary>Whether the home knows a repository by name: a builder's part may be asked only of one it knows.</summary>
    public Func<string, bool> Known { get; init; } = _ => false;
    /// <summary>Who fills a role at the machine, where a standing session sits (a builder's session is seated by its repository: <see cref="SessionKind"/>).</summary>
    internal Seat? MachineSeat(string role) => Seats.Read().Of(role, "machine");
    /// <summary>A role holder's turn (the casting's `turnMinutes`, read when asked): the supervisor asked about a stall has that long, then root is told.</summary>
    public Func<TimeSpan> Turn { get; init; } = () => TimeSpan.FromMinutes(30);
    /// <summary>The bus whose timers wake a session when what it waits for is due (a retry, an account's reset, a try after a failed open or a fault); with
    /// none, nothing is due at a time: a session is looked at at its start and on the words, facts and account changes that come to it.</summary>
    public Bus? Bus { get; init; }
    /// <summary>Told what went wrong that a unit went on past (a decline that could not be written).</summary>
    public Action<string> Log { get; init; } = _ => { };
}

/// <summary>A session with a conversation and no delivery, given by its owner at each start (nothing of it but the log is stored): its id (the log's name), title, the role it is cast to, the
/// folder it works in, the tools each of its parts is served as that part's actor, and the brief a part with no memory of the session opens on. The session has no repository, copy or ledger
/// session; its place is the machine, and nothing it says is owed a commit.</summary>
public sealed record StandingSession(string Id, string Title, string Role, string Folder, Func<Actor, IReadOnlyList<Tool>> Tools, Func<string> Brief);
