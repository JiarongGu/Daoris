using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Runtime;

namespace Daoris.Driver.Claude;

public enum Control { Initialize, Interrupt, ContextUsage }
public enum RequestKind { Permission, Initialize, Initialized, Ping, ListTools, CallTool, UnsupportedMcp, Unsupported }
public sealed record Request(string Id, RequestKind Kind = RequestKind.Unsupported, JsonElement? RpcId = null,
    string? ToolUseId = null, bool MustRefuse = false);
public sealed record Reply(string RequestId, JsonElement Body, string? Error);
public sealed record ToolUse(string Name, JsonElement Input)
{
    internal int Order { get; init; }
    public JsonElement? ObservedInput { get; init; }
    public string? Parent { get; init; }
    public string? AgentId { get; init; }
    public bool Asked { get; init; }
    public bool Refused { get; init; }
    public string? PermissionId { get; init; }
    public string? CallId { get; init; }
    public bool Held => PermissionId is not null || CallId is not null;
}

public sealed record Protocol(int Run, string? ResumeMark = null)
{
    public string? SessionId { get; internal init; }
    public int? Turn { get; init; }
    public Report.Ran? Evidence { get; init; }
    public ImmutableSortedDictionary<string, RunDoor> Doors { get; init; } = ImmutableSortedDictionary<string, RunDoor>.Empty;
    public ImmutableArray<string> UnknownTools { get; init; } = [];
    public ImmutableArray<string> MissingDoors { get; init; } = [];
    public ImmutableDictionary<string, Control> Awaiting { get; init; } = ImmutableDictionary<string, Control>.Empty;
    public ImmutableDictionary<string, Request> Pending { get; init; } = ImmutableDictionary<string, Request>.Empty;
    public ImmutableDictionary<string, ToolUse> Open { get; init; } = ImmutableDictionary<string, ToolUse>.Empty;
    public ImmutableDictionary<string, int> Offers { get; init; } = ImmutableDictionary<string, int>.Empty;
    internal ImmutableDictionary<(string Type, string Uuid), JsonElement> Frames { get; init; }
        = ImmutableDictionary<(string, string), JsonElement>.Empty;
    internal JsonElement? LastResult { get; init; }
    internal ImmutableHashSet<string> FinishedOffers { get; init; } = [];
    internal ImmutableHashSet<string> Completed { get; init; } = [];
    internal bool Limited { get; init; }
    internal bool Ended { get; init; }
}

public sealed record Reading(Protocol State, ImmutableArray<Report> Reports, Reply? Reply = null, Request? Request = null,
    string? Initialized = null, bool EndOfStream = false);
