using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Runtime;

namespace Daoris.Driver.Codex;

public sealed record Reading(Protocol State, ImmutableArray<Report> Reports, ImmutableArray<string> Lines, bool EndOfStream = false)
{
    public ImmutableArray<string> RuleFolders { get; init; } = [];
    internal string? Refusal { get; init; }
}

internal enum Stage { Initialize, Config, Rules, Thread, Mcp, Ready, Ended }

public sealed record Protocol(Launch Launch, string Tree)
{
    internal Stage Stage { get; init; }
    internal ImmutableArray<string> RuleFolders { get; init; } = [];
    internal string? Sandbox { get; init; }
    internal bool Windows { get; init; }
    internal string? Thread { get; init; }
    internal string? Model { get; init; }
    internal string? LastModel { get; init; }
    internal string? Effort { get; init; }
    internal bool AwaitingLimits { get; init; }
    internal bool First { get; init; } = true;
    internal TurnState? Turn { get; init; }
    internal ImmutableHashSet<string> EndedTurns { get; init; } = [];
    internal ImmutableHashSet<string>? ReplayTurns { get; init; } = [];
    internal bool AwaitingEndedTurnId { get; init; }
    internal ImmutableHashSet<string> Requests { get; init; } = [];
    internal ImmutableHashSet<string> Interrupts { get; init; } = [];
    internal ImmutableDictionary<string, Steer> Steering { get; init; } = ImmutableDictionary<string, Steer>.Empty;
    internal Counts? Total { get; init; } = Launch.ResumeThread == null ? new(0, 0, 0, 0, 0) : null;
    internal ImmutableDictionary<(string Bucket, string Window), Report.Quota> Limits { get; init; }
        = ImmutableDictionary<(string, string), Report.Quota>.Empty;
}

internal sealed record Steer(string TurnId, int Entry, string ClientId);

internal sealed record TurnState(int Number, string ClientId)
{
    internal ImmutableHashSet<string> Steered { get; init; } = [];
    internal ImmutableDictionary<string, string> Users { get; init; } = ImmutableDictionary<string, string>.Empty;
    internal string? Id { get; init; }
    internal (string TurnId, string Model)? Reroute { get; init; }
    internal bool Accepted { get; init; }
    internal bool InterruptRequested { get; init; }
    internal bool Confirmed { get; init; }
    internal bool Compacted { get; init; }
    internal Report.TurnEnded? Failure { get; init; }
    internal Counts? Latest { get; init; }
    internal string? BadCounts { get; init; }
    internal ImmutableDictionary<string, string> Kinds { get; init; } = ImmutableDictionary<string, string>.Empty;
    internal ImmutableHashSet<string> Completed { get; init; } = [];
    internal ImmutableDictionary<string, Native> Items { get; init; } = ImmutableDictionary<string, Native>.Empty;
    internal ImmutableDictionary<ActId, JsonElement> Pending { get; init; } = ImmutableDictionary<ActId, JsonElement>.Empty;
    internal ImmutableHashSet<string> Used { get; init; } = [];
}

internal sealed record Counts(long Input, long Cached, long Output, long Reasoning, long Total);
internal sealed record Native(string Type, ActClass Class, string Input)
{
    internal ImmutableArray<ActId> Acts { get; init; } = [];
    internal ImmutableHashSet<string> Approvals { get; init; } = [];
}
