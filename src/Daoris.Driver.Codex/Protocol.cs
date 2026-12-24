using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;

namespace Daoris.Driver.Codex;

public sealed record Reading(Protocol State, ImmutableArray<Report> Reports, ImmutableArray<string> Lines, bool EndOfStream = false)
{
    public ImmutableArray<string> RuleFolders { get; init; } = [];
    /// <summary>Servers are still starting.</summary>
    public bool Starting { get; init; }
    internal string? Refusal { get; init; }
    /// <summary>Codex will not run the cast as it was asked.</summary>
    internal string? Unsuited { get; init; }
    /// <summary>What came of a change of effort.</summary>
    internal EffortAnswer? Effort { get; init; }
}

internal enum Stage { Initialize, Config, Personal, Rules, Skills, Thread, Mcp, Ready, Ended }

public sealed record Protocol(Launch Launch, string Tree)
{
    internal Stage Stage { get; init; }
    internal ImmutableArray<string> RuleFolders { get; init; } = [];
    internal string? Sandbox { get; init; }
    /// <summary>That level where the thread brings it, because its account has none.</summary>
    internal string? Brings { get; init; }
    /// <summary>The configuration in force, kept until the person's own was read beside it.</summary>
    internal JsonElement Config { get; init; }
    internal Carried.Given Given { get; init; } = Carried.Given.Nothing;
    internal ImmutableArray<Brought> Brought { get; init; } = [];
    internal JsonElement Servers { get; init; }
    /// <summary>A server the thread was told of, or one of a plugin the person has on.</summary>
    internal bool Knows(string server) => Given.Listed(server) || Launch.Setup.Plugged(Launch.Start);
    internal bool Windows { get; init; }
    internal string? Thread { get; init; }
    internal string? Model { get; init; }
    internal string? LastModel { get; init; }
    internal string? Effort { get; init; }
    /// <summary>What Codex last said the thread is set to. It stands between turns, where no turn has evidence of its own yet.</summary>
    internal Tier? Set { get; init; }
    /// <summary>The level where the cast names none: the home's, or else what Codex began the thread at, empty where it began at none it named. None where nobody knows.</summary>
    internal string? Usual { get; init; }
    internal Putting? Putting { get; init; }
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

/// <summary>A change of effort under way, and the level it is to leave.</summary>
internal sealed record Putting(string? From, bool Accepted = false);

internal sealed record Steer(string TurnId, int Entry);

internal sealed record TurnState(int Number, string ClientId)
{
    internal ImmutableHashSet<string> SteerClients { get; init; } = [];
    internal ImmutableDictionary<string, string> Users { get; init; } = ImmutableDictionary<string, string>.Empty;
    internal string? Id { get; init; }
    internal string? Reroute { get; init; }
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
internal sealed record Native(string Type, ActClass Class, string Input, ActAbout About)
{
    internal IReadOnlyList<FileLocation>? Files { get; init; }
    internal ImmutableArray<ActId> Acts { get; init; } = [];
    /// <summary>The acts of it that were declined, which never happened.</summary>
    internal ImmutableHashSet<ActId> Refused { get; init; } = [];
    internal ImmutableHashSet<string> Approvals { get; init; } = [];
}
