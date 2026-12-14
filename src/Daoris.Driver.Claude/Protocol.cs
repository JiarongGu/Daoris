using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Runtime;

namespace Daoris.Driver.Claude;

public enum Control { Initialize, Interrupt, ContextUsage }
public enum RequestKind { Permission, Initialize, Initialized, Ping, ListTools, CallTool, UnsupportedMcp, Unsupported }
public sealed record Request(string Id, RequestKind Kind = RequestKind.Unsupported, JsonElement? RpcId = null,
    string? ToolUseId = null, bool MustRefuse = false, int? Turn = null);
public sealed record Reply(string RequestId, JsonElement Body, string? Error);
public sealed record ToolUse(string Name, JsonElement Input)
{
    internal int Order { get; init; }
    public JsonElement? ObservedInput { get; init; }
    public string? Parent { get; init; }
    public string? AgentId { get; init; }
    public bool Asked { get; private init; }
    public bool Called { get; private init; }
    public bool Refused { get; init; }
    public string? PermissionId { get; init; }
    public string? CallId { get; init; }
    public bool Held => PermissionId is not null || CallId is not null;

    internal ToolUse WithPermission(string request, string? agent, JsonElement input)
    {
        if (Asked || Called) throw new JsonException();
        if (ObservedInput != null && (Parent is null) != (agent is null)) throw new JsonException();
        return this with { PermissionId = request, AgentId = agent, Asked = true, Input = input };
    }

    internal ToolUse WithCall(string request, JsonElement input)
    {
        if (Called || !JsonElement.DeepEquals(Input, input)) throw new JsonException();
        return this with { CallId = request, Called = true };
    }
}

public sealed record Protocol(int Run, string? ResumeMark = null)
{
    public string? SessionId { get; internal init; }
    public TurnState? Turn { get; init; }
    public TurnState? Injected { get; init; }
    internal bool FollowingInjected { get; init; }
    internal TurnState? Current => FollowingInjected ? Injected : Turn;
    public ImmutableSortedDictionary<string, RunDoor> Doors { get; init; } = ImmutableSortedDictionary<string, RunDoor>.Empty;
    public ImmutableArray<string> UnknownTools { get; init; } = [];
    public ImmutableArray<string> MissingDoors { get; init; } = [];
    public ImmutableDictionary<string, Control> Awaiting { get; init; } = ImmutableDictionary<string, Control>.Empty;
    public ImmutableDictionary<string, Request> Pending { get; init; } = ImmutableDictionary<string, Request>.Empty;
    public ImmutableDictionary<string, int> Offers { get; init; } = ImmutableDictionary<string, int>.Empty;
    internal ImmutableHashSet<string> FinishedOffers { get; init; } = [];
    internal JsonElement? LastResult { get; init; }
    internal bool Ended { get; init; }
}

public sealed record TurnState
{
    public TurnState(int number, string inputUuid)
    {
        ArgumentException.ThrowIfNullOrEmpty(inputUuid);
        Number = number;
        InputUuid = inputUuid;
    }

    internal TurnState(string? injectedInput) => InputUuid = injectedInput;

    public int? Number { get; }
    public string? InputUuid { get; internal init; }
    public Report.Ran? Evidence { get; init; }
    public ImmutableDictionary<string, ToolUse> Open { get; init; } = ImmutableDictionary<string, ToolUse>.Empty;
    internal ImmutableDictionary<(string Type, string Uuid), JsonElement> Frames { get; init; }
        = ImmutableDictionary<(string, string), JsonElement>.Empty;
    internal ImmutableHashSet<string> Completed { get; init; } = [];
    internal bool Limited { get; init; }
}

public sealed class InjectedLine
{
    readonly ImmutableArray<Func<int, Report>> facts;

    internal InjectedLine(string? inputUuid, ImmutableArray<Func<int, Report>> facts)
    {
        InputUuid = inputUuid;
        this.facts = facts;
    }

    public string? InputUuid { get; }
    public ImmutableArray<Report> Number(int turn) => facts.Select(fact => fact(turn)).ToImmutableArray();
}

public sealed record Reading(Protocol State, ImmutableArray<Report> Reports, Reply? Reply = null, Request? Request = null,
    string? Initialized = null, bool EndOfStream = false, InjectedLine? Injected = null);
