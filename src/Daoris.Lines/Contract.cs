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
    Task HandOverAsync(LineId line, AgentId agent, CancellationToken ct);
    Task StopAsync(LineId line, string reason, CancellationToken ct);
    Task LookAsync(CancellationToken ct);
    /// <summary>Kind `line`, its parts as children (rows of kind `part`).</summary>
    IRowSource Rows { get; }
}

/// <summary>Who answers for a role when a line asks. True when someone was asked; false when nobody supervises it.</summary>
public interface ISupervision
{
    Task<bool> AskAsync(string role, LineId line, string question, CancellationToken ct);
}

/// <summary>The default: no role has a supervisor, so a line that must ask waits and says so.</summary>
public sealed class NobodySupervises : ISupervision
{
    public Task<bool> AskAsync(string role, LineId line, string question, CancellationToken ct) => Task.FromResult(false);
}

/// <summary>What the lines work with. State is where each line keeps its fact log; Builder is the agent the `build` role casts.</summary>
public sealed record LinesOptions(IWork Work, IDelivery Delivery, ICopies Copies, IAgents Agents, string State, AgentId Builder)
{
    /// <summary>The owner's name on a word; only that name's `now` stops a turn.</summary>
    public const string Owner = "owner";

    public IClock? Clock { get; init; }
    public ISupervision Supervision { get; init; } = new NobodySupervises();
    /// <summary>An account as the owner knows it; its id by default.</summary>
    public Func<AccountId, string> AccountName { get; init; } = id => id.Value;
    /// <summary>The maker's `Co-Authored-By` line the builder is told to end each commit message with; none when null.</summary>
    public string? Trailer { get; init; }
    /// <summary>What a brief may weigh (a Han, kana or Hangul character weighs 3).</summary>
    public int BriefBound { get; init; } = 40_000;
}
