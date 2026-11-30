namespace Daoris.Agents;

public sealed record AgentId(string Value)
{
    public static readonly AgentId ClaudeCode = new("claude-code");
    public static readonly AgentId CodexAcp = new("codex-acp");
    public static readonly AgentId Dsh = new("dsh");
}

public sealed record AccountId(string Value);

public sealed record Connector(string Name, string Program, IReadOnlyList<string> Arguments);

public sealed record PermissionAsk(string Tool, string Detail);

public enum VerdictKind { AllowOnce, AllowForRun, Deny }

public sealed record PermissionVerdict(VerdictKind Kind, string? Reason = null)
{
    public static readonly PermissionVerdict AllowOnce = new(VerdictKind.AllowOnce);
    public static readonly PermissionVerdict AllowForRun = new(VerdictKind.AllowForRun);
    public static PermissionVerdict Deny(string reason) => new(VerdictKind.Deny, reason);
}

public sealed record StartRequest(AgentId Agent, AccountId? Account, string WorkingDirectory, string Prompt,
    string? Model, string? Effort, string? ResumeConversation, IReadOnlyList<Connector> Connectors,
    Func<PermissionAsk, CancellationToken, Task<PermissionVerdict>> AskPermission);

public sealed record AgentInfo(AgentId Id, IReadOnlyList<string> Models);

public interface IAgents
{
    IReadOnlyList<AgentInfo> Known { get; }
    Task<Run> StartAsync(StartRequest request, CancellationToken ct);
    Task<Used?> ReadUsageAsync(AccountId account, CancellationToken ct);
    Task<bool?> CheckSignInAsync(AccountId account, CancellationToken ct);
}

public enum EndKind { Done, Limit, Access, Transient, Fatal, Cancelled }

public abstract record RunFact(DateTimeOffset At);
public sealed record Said(DateTimeOffset At, string Text) : RunFact(At);
public sealed record TierRan(DateTimeOffset At, string? Asked, string? Acknowledged, string? Ran) : RunFact(At);
public sealed record Used(DateTimeOffset At, IReadOnlyList<WindowUse> Windows) : RunFact(At);
public sealed record Limited(DateTimeOffset At, string? Family, DateTimeOffset? ResetsAt, string Raw) : RunFact(At);
public sealed record SignedOut(DateTimeOffset At, string Raw) : RunFact(At);
public sealed record TurnEnded(DateTimeOffset At) : RunFact(At);
public sealed record Ended(DateTimeOffset At, EndKind Kind, string? Raw) : RunFact(At);
public sealed record WindowUse(string Window, double UsedShare, DateTimeOffset? ResetsAt);
