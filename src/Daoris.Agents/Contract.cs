namespace Daoris.Agents;

public sealed record AgentId(string Value)
{
    public static readonly AgentId ClaudeCode = new("claude-code");
    public static readonly AgentId CodexAcp = new("codex-acp");
    public static readonly AgentId OpenAiCompatible = new("openai-compatible");
}

public sealed record AccountId(string Value);

/// <summary>One tool the caller serves to the agent over the run's own connection: every field is a required string, nothing else is taken, and the handler's text is the model's answer.</summary>
public sealed record Tool(string Name, string Description, IReadOnlyList<string> Fields, Func<IReadOnlyDictionary<string, string>, CancellationToken, Task<string>> Handler);

public sealed record PermissionAsk(string Tool, string Detail);

public enum VerdictKind { AllowOnce, AllowForRun, Deny }

public sealed record PermissionVerdict(VerdictKind Kind, string? Reason = null)
{
    public static readonly PermissionVerdict AllowOnce = new(VerdictKind.AllowOnce);
    public static readonly PermissionVerdict AllowForRun = new(VerdictKind.AllowForRun);
    public static PermissionVerdict Deny(string reason) => new(VerdictKind.Deny, reason);
}

/// <summary>Build is the agent's own default, its approval mode: its permission asks arise. Full is its no-ask mode (Claude's bypass, Codex's full-access sandbox), set before the prompt: no ask arises; an agent with no such mode refuses the start. Read puts the agent in its own read-only mode (Claude's plan mode, Codex's read-only sandbox)
/// before the prompt; an agent with no such mode refuses the start and says so.</summary>
public enum RunMode { Build, Read, Full }

public sealed record StartRequest(AgentId Agent, AccountId? Account, string WorkingDirectory, string Prompt,
    string? Model, string? Effort, string? ResumeConversation, IReadOnlyList<Tool> Tools,
    Func<PermissionAsk, CancellationToken, Task<PermissionVerdict>> AskPermission, RunMode Mode = RunMode.Build);

/// <summary>An OpenAI-compatible API an account is held by. The key is sealed: it is handed only in its own variable and never printed.</summary>
public sealed record ApiEndpoint(string BaseUrl, string Model, string Key)
{
    public override string ToString() => $"ApiEndpoint({BaseUrl}, {Model})";
}

/// <summary>`KeySigned` is true for a kind signed in by a key, which no sign-in of the agent's own completes.</summary>
public sealed record AgentInfo(AgentId Id, IReadOnlyList<string> Models, bool KeySigned = false);

public interface IAgents
{
    IReadOnlyList<AgentInfo> Known { get; }
    Task<Run> StartAsync(StartRequest request, CancellationToken ct);
    Task<Used?> ReadUsageAsync(AccountId account, CancellationToken ct);
    /// <summary>Signs the account in through the agent's own ACP door: true when the agent takes a session (signed in), false when it still
    /// refuses one for want of authentication, null when it could not be asked. A refusal makes the agent's `authenticate` run with the method it
    /// offers, which may open the owner's browser; the owner completes it there.</summary>
    /// <paramref name="phase"/> hears each step as the sign-in reaches it, in order.
    Task<bool?> SignInAsync(AccountId account, CancellationToken ct, Action<SignInPhase>? phase = null);
    /// <summary>The one way to ask an agent a question: a Read-mode run, every permission ask denied, ended at the deadline (TimedOut); a limit,
    /// sign-out or refusal is Refused, a crash Broken, a clean end Pass with the last message as said. It never reads the words.</summary>
    Task<InquiryAnswer> InquireAsync(Inquiry inquiry, CancellationToken ct);
}

/// <summary>The steps of a sign-in the owner can see: the agent starting, the owner completing the agent's own authentication (a browser it opens), and the check of who signed in.</summary>
public enum SignInPhase { Starting, Browser, Checking }

public enum EndKind { Done, Limit, Access, Transient, Fatal, Cancelled }

public abstract record RunFact(DateTimeOffset At);
public sealed record Said(DateTimeOffset At, string Text) : RunFact(At);
/// <summary>The agent's message so far ended (it began a call): what is said after it is a new message.</summary>
public sealed record MessageEnded(DateTimeOffset At) : RunFact(At);
public sealed record TierRan(DateTimeOffset At, string? Asked, string? Acknowledged, string? Ran) : RunFact(At);
/// <summary>An account's windows as read (the usage probe, or Claude's live rate limit during a turn), and the plan where the probe names it.</summary>
public sealed record Used(DateTimeOffset At, IReadOnlyList<WindowUse> Windows, string? Plan = null) : RunFact(At);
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
/// <summary>A tool call of the agent's as it moves (Codex's Guardian Review among them); Server and Tool name a call through an MCP server.</summary>
public sealed record ToolCalled(DateTimeOffset At, string Id, string? Server, string? Tool, CallState State) : RunFact(At);
/// <summary>An MCP server Daoris gave the session: said at the open, and again Connected once the agent reaches it (Daoris's own served server, which it sees).</summary>
public sealed record ServerGiven(DateTimeOffset At, string Name, bool Connected) : RunFact(At);
public sealed record Limited(DateTimeOffset At, string? Family, DateTimeOffset? ResetsAt, string Raw) : RunFact(At);
public sealed record SignedOut(DateTimeOffset At, string Raw) : RunFact(At);
public sealed record SignedIn(DateTimeOffset At) : RunFact(At);
public sealed record TurnEnded(DateTimeOffset At) : RunFact(At);
public sealed record Ended(DateTimeOffset At, EndKind Kind, string? Raw) : RunFact(At);
public sealed record WindowUse(string Window, double UsedShare, DateTimeOffset? ResetsAt);
