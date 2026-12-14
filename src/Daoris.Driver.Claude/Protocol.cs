using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Runtime;

namespace Daoris.Driver.Claude;

public abstract record Control
{
    public sealed record Initialize : Control;
    public sealed record Interrupt(string InputUuid) : Control;
    public sealed record ContextUsage : Control;
}
public enum RequestKind { Permission, Initialize, Notification, Ping, ListTools, CallTool, UnsupportedMcp, Unsupported }
public sealed record Request(string Id, RequestKind Kind = RequestKind.Unsupported, JsonElement? RpcId = null,
    string? ToolUseId = null, bool MustRefuse = false, string? UnknownServer = null);
public sealed record Reply(string RequestId, JsonElement Body, string? Error);
public sealed record ToolUse(string Name, JsonElement Input, ActClass Class)
{
    internal int Order { get; init; }
    public JsonElement? ObservedInput { get; init; }
    public string? Parent { get; init; }
    internal bool? ChildPermission { get; init; }
    internal bool Proposed { get; init; }
    public bool Refused { get; init; }
}

public sealed record Protocol(int Run, string SessionId)
{
    public TurnState? Turn { get; init; }
    internal ImmutableArray<string> Excluded { get; init; } = [];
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
    public Report.Ran? Evidence { get; init; }
    public ImmutableDictionary<string, ToolUse> Open { get; init; } = ImmutableDictionary<string, ToolUse>.Empty;
    internal ImmutableDictionary<(string Type, string Uuid), JsonElement> Frames { get; init; }
        = ImmutableDictionary<(string, string), JsonElement>.Empty;
    internal ImmutableHashSet<string> Partials { get; init; } = [];
    internal ImmutableHashSet<string> Completed { get; init; } = [];
    internal bool Limited { get; init; }
}

public sealed record Reading(Protocol State, ImmutableArray<Report> Reports, Reply? Reply = null, Request? Request = null,
    string? Initialized = null, bool EndOfStream = false);
