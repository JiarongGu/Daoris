using Daoris.Kernel;
namespace Daoris.Agents;

public sealed record AgentId(string Value)
{
    public static readonly AgentId ClaudeCode = new("claude-code");
    public static readonly AgentId CodexAcp = new("codex-acp");
    public static readonly AgentId OpenAiCompatible = new("openai-compatible");
}

public sealed record AccountId(string Value);

/// <summary>What a served tool's field holds: text, a flag (`true` or `false`), a whole number or a list of text.</summary>
public enum FieldKind { Text, Flag, Number, List }

/// <summary>One field of a served tool, by default required text; an optional one may be left out of a call.</summary>
public sealed record Field(string Name, FieldKind Kind = FieldKind.Text, bool Optional = false)
{
    public static implicit operator Field(string name) => new(name);
}

/// <summary>One tool the caller serves to the agent over the run's own connection: a call is taken only with every required field, none it does not name,
/// each of its kind; the handler reads text as given and any other kind as its JSON (`true`, `12`, `["a"]`), and its text is the model's answer.</summary>
public sealed record Tool(string Name, string Description, IReadOnlyList<Field> Fields, Func<IReadOnlyDictionary<string, string>, CancellationToken, Task<string>> Handler);

/// <summary>A permission ask: the tool by its name and its arguments as the agent sent them; <paramref name="Opener"/> is the tool call a helper was started by, where a helper asks (recorded for tracing, never judged by); <paramref name="Title"/> is the label the agent gave the call, for display only (a label anyone may write): it never names a tool a rule matches.</summary>
public sealed record PermissionAsk(string Tool, string Detail, string Title = "", string? Opener = null);

public enum VerdictKind { AllowOnce, Deny }

public sealed record PermissionVerdict(VerdictKind Kind, string? Reason = null)
{
    public static readonly PermissionVerdict AllowOnce = new(VerdictKind.AllowOnce);
    public static PermissionVerdict Deny(string reason) => new(VerdictKind.Deny, reason);
}

/// <summary>The harness mode a run starts in. Own sets none: the agent runs its own default (Claude's `auto`, Codex's workspace-write with its own review). Each other is set as the agent's own
/// mode before the prompt (ACP's `session/set_mode`; Codex's thread is opened with a sandbox and approvals), and an agent with no such mode refuses the start, naming itself: Ask is its ask mode
/// (Claude's `default`, Codex's read-only sandbox asking on request, which asks before every edit and every reach of the network), each act it asks about reaching AskPermission and acts its own settings
/// allow passing unasked (root's configuration); Full its full access (Claude's `bypassPermissions`, Codex's `danger-full-access`), where no ask arises; Read its read-only mode (Claude's `plan`,
/// Codex's read-only sandbox never asking).</summary>
public enum RunMode { Own, Ask, Full, Read }

/// <summary>The mode a casting row's `mode` names: `full`, `ask`, and `own` (the default) for any other.</summary>
public static class Modes
{
    public static RunMode Of(string? mode) => mode switch { "full" => RunMode.Full, "ask" => RunMode.Ask, _ => RunMode.Own };
}

/// <summary>What the agent's asks come to in a mode: each reaches AskPermission (Asks), none arises (Full), it only reads (ReadOnly), the harness decides alone and
/// none reaches Daoris (Own: Claude's `auto`), or its own review lets through what it finds safe and asks about the rest (Review: Codex's `auto_review`, which let a
/// write outside the copy run on its own approval in the 2026-12-07 trial).</summary>
public enum Asking { Asks, Full, ReadOnly, Own, Review }

/// <summary>The mode a run's session reported once open, by the agent's own id (ACP's `session/new` `modes`, then each mode update; Codex's thread open reply, its sandbox, approvals and
/// reviewer in its words), never the one asked for; PreAllowed where the settings the agent loads from the account's home allow some acts without asking.</summary>
public sealed record ModeRan(string Id, Asking Asking, bool PreAllowed);

/// <summary>A start. Admitted is the place the scheduler granted it. A run that has nothing to tell is finished by its starter (a line parks
/// its part); a say to an agent that exited between turns reads the exit and ends the run.</summary>
public sealed record StartRequest(AgentId Agent, AccountId? Account, string WorkingDirectory, string Prompt,
    string? Model, string? Effort, string? ResumeConversation, IReadOnlyList<Tool> Tools,
    Func<PermissionAsk, CancellationToken, Task<PermissionVerdict>> AskPermission, RunMode Mode = RunMode.Own, (string Name, string Email)? CommitAs = null, Place? Admitted = null);

/// <summary>Who a session is for, as the scheduler asks about it: the session and repository it serves, its role, and how long it may wait for the machine before it is admitted
/// squeezed. A start nobody admitted first (the assistant's turn: the owner's own words never queue) is not asked about.</summary>
public sealed record Seating(string Session, string Repo, string Role, TimeSpan Patience);

/// <summary>An OpenAI-compatible API an account is held by. The key is sealed: it is handed only in its own variable and never printed.</summary>
public sealed record ApiEndpoint(string BaseUrl, string Model, string Key)
{
    public override string ToString() => $"ApiEndpoint({BaseUrl}, {Model})";
}

/// <summary>`KeySigned` is true for a kind signed in by a key, which no sign-in of the agent's own completes; `TakesKey` for one whose key the owner gives in the window (<see cref="Accounts.GiveKey"/>),
/// where the kind names its API itself.</summary>
public sealed record AgentInfo(AgentId Id, IReadOnlyList<string> Models, bool KeySigned = false, string? Package = null, bool OwnSignIn = false, bool TakesKey = false);

public interface IAgents
{
    IReadOnlyList<AgentInfo> Known { get; }
    Task<Run> StartAsync(StartRequest request, CancellationToken ct);
    /// <summary>The scheduler's ticket for a session's start, which nobody need await: what the start will be refused for is refused first, then it is queued under its seat. Once
    /// granted, its place is given to the start (<see cref="StartRequest.Admitted"/>).</summary>
    Ticket Admit(StartRequest request, Seating seat);
    Task<Used?> ReadUsageAsync(AccountId account, CancellationToken ct);
    /// <summary>The owner's own read (a press): never refused for the failure backoff or the account's limit, and a sign-in near expiry is renewed first, as a start does. Where an agents
    /// has no such difference it is <see cref="ReadUsageAsync"/>.</summary>
    Task<Used?> ReadNowAsync(AccountId account, CancellationToken ct) => ReadUsageAsync(account, ct);
    /// <summary>A read, the owner's or an automatic one, with the reason carried by the read itself.</summary>
    async Task<UsageRead> ReadAsync(AccountId account, bool owner, CancellationToken ct)
    {
        var used = await (owner ? ReadNowAsync(account, ct) : ReadUsageAsync(account, ct));
        return used is null ? new UsageRead(WhyNoUsage(account) ?? UsageFailure.Of(UsageFailureKind.Unknown)) : new UsageRead(used);
    }
    /// <summary>Why the account's last read gave nothing, in catalogue words (the agent's own text scrubbed of machine paths); null when it gave something or none was made.</summary>
    UsageFailure? WhyNoUsage(AccountId account) => null;
    /// <summary>Signs the account in through the agent's own door: true when signed in, false when still not, null when the agent could not be asked. The agent's own
    /// login runs (Codex's app-server login, always for a home of Daoris's own; an ACP agent's `authenticate` or terminal login where it says it is signed out), which
    /// needs root's browser; root completes it there.</summary>
    /// <paramref name="phase"/> hears each step as the sign-in reaches it, in order. A sign-in never installs: a kind whose adapter is not installed says so
    /// (<see cref="AgentUnstarted"/>), as it does where the program does not start; a sign-in that stops for a reason of its own says it (<see cref="SignInStopped"/>).
    /// <paramref name="asked"/> hears what the agent's own sign-in asks root to do (an address to open, a code to enter there), as the agent says it.
    Task<bool?> SignInAsync(AccountId account, CancellationToken ct, Action<SignInPhase>? phase = null, Action<SignInAsk>? asked = null);
}

/// <summary>What the agent's own sign-in asks root to do: open an address (the agent's own page, where root types whatever it asks; Daoris never sees it) and, where the agent
/// gave one, enter its one-time code there. Never a secret: the address and the code are the agent's, shown to root.</summary>
public sealed record SignInAsk(string Url, string? Code);

/// <summary>The steps of a sign-in root can see: the agent starting, root completing the agent's own authentication (a browser it opens), and the check of who signed in.</summary>
public enum SignInPhase { Starting, Browser, Checking }

public enum UnstartedKind { NotInstalled, NotStarted }

/// <summary>Why a sign-in ended with no word of the agent's on the card: it offers no login that bills no use, its browser login could not start and its server has no
/// device-code login, its login failed for a reason other than authentication, its process ended, nobody finished it in time, or another account of a kind that signs in
/// one at a time on the machine is signing in. For a kind signed in by a key, Daoris's own check of the key before any agent starts: the key refused, the key's tier unable to
/// reach the model (a free key's refusal of a paid model), the key at a rate limit now, or the model not known to the endpoint.</summary>
public enum SignInWhy { NoMethod, DeviceCodeOff, LoginFailed, Ended, Timeout, Busy, KeyRefused, ModelOutOfTier, KeyLimited, ModelUnknown }

public sealed class SignInStopped(AgentId agent, SignInWhy why, string? detail = null, TimeSpan? limit = null, string? model = null)
    : InvalidOperationException($"the sign-in of {agent.Value} stopped ({why}){(detail is null ? "" : ": " + detail)}")
{
    public AgentId Agent { get; } = agent;
    public SignInWhy Why { get; } = why;
    /// <summary>The time a sign-in was given, for <see cref="SignInWhy.Timeout"/>.</summary>
    public TimeSpan? Limit { get; } = limit;
    /// <summary>The model a key was checked against, for the key check's refusals.</summary>
    public string? Model { get; } = model;
}

/// <summary>Why a sign-in could not start its agent: no adapter is installed, or its program did not start (Why: the system's words).</summary>
public sealed class AgentUnstarted(AgentId agent, UnstartedKind kind, string? why = null)
    : InvalidOperationException($"{agent.Value} could not be started ({kind}){(why is null ? "" : ": " + why)}")
{
    public AgentId Agent { get; } = agent;
    public UnstartedKind Kind { get; } = kind;
    public string? Why { get; } = why;
}

public enum EndKind { Done, Limit, Access, Transient, Fatal, Cancelled }

public abstract record RunFact(DateTimeOffset At);
public sealed record Said(DateTimeOffset At, string Text) : RunFact(At);
/// <summary>The agent's message so far ended (it began a call): what is said after it is a new message.</summary>
public sealed record MessageEnded(DateTimeOffset At) : RunFact(At);
public sealed record TierRan(DateTimeOffset At, string? Asked, string? Acknowledged, string? Ran) : RunFact(At);
/// <summary>The mode the agent says it runs in now, where it changes after the open (an update of its own); <see cref="Run.Mode"/> is the one it opened in.</summary>
public sealed record ModeChanged(DateTimeOffset At, ModeRan Mode) : RunFact(At);
/// <summary>The agent's context now, as its latest `usage_update` reports it: Used tokens of a Size window, the figures as given.</summary>
public sealed record ContextNow(DateTimeOffset At, long Used, long Size) : RunFact(At);
/// <summary>A turn's tokens as its prompt result reports them (per turn: no adapter gives a session total), and by model where it splits them.</summary>
public sealed record TurnTokens(DateTimeOffset At, Tokens Turn, IReadOnlyDictionary<string, Tokens> ByModel) : RunFact(At);
/// <summary>Tokens in one shape for every adapter: new input (what was written to the cache included), input read from the cache, and output.</summary>
public sealed record Tokens(long Input, long Cached, long Output)
{
    public long Total => Input + Cached + Output;
    public Tokens Plus(Tokens other) => new(Input + other.Input, Cached + other.Cached, Output + other.Output);
}
public enum CallState { Open, Done, Failed }
/// <summary>A tool call of the agent's as it moves (Codex's Guardian Review among them); Server and Tool name a call through an MCP server; Opener is the call that started the helper which made it, null for the session's own (tracing only).</summary>
public sealed record ToolCalled(DateTimeOffset At, string Id, string? Server, string? Tool, CallState State, string? Opener = null) : RunFact(At);
/// <summary>An MCP server Daoris gave the session: said at the open, and again Connected once the agent reaches it (Daoris's own served server, which it sees).</summary>
public sealed record ServerGiven(DateTimeOffset At, string Name, bool Connected) : RunFact(At);
public sealed record Limited(DateTimeOffset At, string? Family, DateTimeOffset? ResetsAt, string Raw) : RunFact(At);
/// <summary>A word the door has for root as the run goes, by its catalogue key (Codex preparing its Windows sandbox while a first turn shows nothing): said once, never a failure.</summary>
public sealed record Notice(DateTimeOffset At, string Key) : RunFact(At);
public sealed record SignedOut(DateTimeOffset At, string Raw) : RunFact(At);
public sealed record SignedIn(DateTimeOffset At) : RunFact(At);
/// <summary>A turn ended.</summary>
public sealed record TurnEnded(DateTimeOffset At) : RunFact(At);
public sealed record Ended(DateTimeOffset At, EndKind Kind, string? Raw) : RunFact(At);
