using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Runtime;

namespace Daoris.Driver.Claude;

public enum Control { Initialize, Interrupt, ContextUsage }
public enum RequestKind { Permission, Initialize, Notification, Ping, ListTools, CallTool, UnsupportedMcp, Unsupported }
public sealed record Request(string Id, RequestKind Kind = RequestKind.Unsupported, JsonElement? RpcId = null,
    string? ToolUseId = null, bool MustRefuse = false);
public sealed record Reply(string RequestId, JsonElement Body, string? Error);
public sealed record ToolUse(string Name, JsonElement Input)
{
    internal int Order { get; init; }
    public JsonElement? ObservedInput { get; init; }
    public string? Parent { get; init; }
    internal bool? ChildPermission { get; init; }
    internal bool Proposed { get; init; }
    public bool Refused { get; init; }
}

public sealed record Protocol(int Run, string? ResumeMark = null)
{
    public string? SessionId { get; internal init; }
    internal bool Initialized { get; init; }
    public TurnState? Turn { get; init; }
    public ImmutableSortedDictionary<string, RunDoor> Doors { get; init; } = ImmutableSortedDictionary<string, RunDoor>.Empty;
    public ImmutableDictionary<string, Control> Awaiting { get; init; } = ImmutableDictionary<string, Control>.Empty;
    public ImmutableDictionary<string, Request> Pending { get; init; } = ImmutableDictionary<string, Request>.Empty;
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

    public int Number { get; }
    public string InputUuid { get; }
    public ImmutableDictionary<string, int> Offers { get; init; } = ImmutableDictionary<string, int>.Empty;
    internal ImmutableHashSet<string> FinishedOffers { get; init; } = [];
    public Report.Ran? Evidence { get; init; }
    public ImmutableDictionary<string, ToolUse> Open { get; init; } = ImmutableDictionary<string, ToolUse>.Empty;
    internal ImmutableDictionary<(string Type, string Uuid), JsonElement> Frames { get; init; }
        = ImmutableDictionary<(string, string), JsonElement>.Empty;
    internal ImmutableHashSet<string> Completed { get; init; } = [];
    internal bool Limited { get; init; }
}

public sealed record Reading(Protocol State, ImmutableArray<Report> Reports, Reply? Reply = null, Request? Request = null,
    string? Initialized = null, bool EndOfStream = false);
