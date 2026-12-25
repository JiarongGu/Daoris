using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;

namespace Daoris.Driver.Claude;

public abstract record Control
{
    public sealed record Initialize : Control;
    public sealed record Settings : Control;
    /// <summary>Another effort for the messages that follow.</summary>
    public sealed record Effort : Control;
    /// <summary>What became of the servers handed over with a setup.</summary>
    public sealed record Servers : Control;
    public sealed record Interrupt(string InputUuid) : Control;
    /// <summary>What takes the room in the window, asked once this turn is over.</summary>
    public sealed record Context(int Turn) : Control;
}
/// <summary>Mcp: a message the server of the doors answers by itself. CallTool waits for the door.</summary>
public enum RequestKind { Permission, Mcp, CallTool, UnsupportedMcp, Unsupported }
public sealed record Request(string Id, RequestKind Kind = RequestKind.Unsupported, McpRequest? Rpc = null,
    string? ToolUseId = null, bool MustRefuse = false, string? UnknownServer = null, string? ArgumentError = null);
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
    public bool ReadOnly { get; init; }
    /// <summary>The launch named a conversation to go on with.</summary>
    public bool Resumes { get; init; }
    public TurnState? Turn { get; init; }
    public ImmutableSortedDictionary<string, RunDoor> Doors
    {
        get;
        init => (field, Names) = (value, WireNames.Of(value.Keys));
    } = ImmutableSortedDictionary<string, RunDoor>.Empty;
    /// <summary>The names the doors are listed under, each with its door.</summary>
    internal ImmutableSortedDictionary<string, string> Names { get; private init; } = ImmutableSortedDictionary<string, string>.Empty;
    public ImmutableDictionary<string, Control> Awaiting { get; init; } = ImmutableDictionary<string, Control>.Empty;
    public ImmutableDictionary<string, Request> Pending { get; init; } = ImmutableDictionary<string, Request>.Empty;
    internal JsonElement? LastResult { get; init; }
    /// <summary>The model the program last said its main conversation runs, spelt as its entry in a result's totals.</summary>
    internal string? Main { get; init; }
    /// <summary>The window of each model that has replied, by the name its replies give. A result tells it.</summary>
    internal ImmutableDictionary<string, int> Windows { get; init; } = ImmutableDictionary<string, int>.Empty;
    /// <summary>The program can say what fills its window from what it has in hand, and takes the next message meanwhile.</summary>
    internal bool Itemizes { get; init; }
    /// <summary>What the last turn left in the window. A compaction since then leaves none.</summary>
    internal Rested? Rested { get; init; }
    internal bool Ended { get; init; }
    /// <summary>What the program last said the next message will use, after its environment, its caps and what the model supports.</summary>
    internal Tier? InForce { get; init; }
}

/// <summary>The window as a turn left it, with every name its result gave the model that replied.</summary>
internal sealed record Rested(Report.Fill Fill, ImmutableArray<string> Names);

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
    internal Counted? Counted { get; init; }
    internal Report.Fill? Filled { get; init; }
}

/// <summary>What the provider counted for the latest request of the main conversation. Totals over a turn or a session count the same context again
/// with every request, so only this says what the window holds.</summary>
internal sealed record Counted(string Model, long Input = 0, long Read = 0, long Written = 0, long Output = 0)
{
    /// <summary>All the model read and wrote, none where nobody counted what it read.</summary>
    public long Tokens => Input + Read + Written is > 0 and var read ? read + Output : 0;

    /// <summary>A later count of the same request replaces the figures it names.</summary>
    public Counted With(JsonElement usage) => this with
    {
        Input = usage.ReadCount("input_tokens") ?? Input, Read = usage.ReadCount("cache_read_input_tokens") ?? Read,
        Written = usage.ReadCount("cache_creation_input_tokens") ?? Written, Output = usage.ReadCount("output_tokens") ?? Output,
    };
}

public sealed record Reading(Protocol State, ImmutableArray<Report> Reports, string? ControlError = null, Request? Request = null,
    string? Initialized = null, bool EndOfStream = false)
{
    /// <summary>Why the conversation it was to go on with cannot be had.</summary>
    public string? Refusal { get; init; }
    /// <summary>The answer to what the program will run, its tier none where it does not say.</summary>
    internal Applied? Applied { get; init; }
    /// <summary>The answer to a change of effort. Accepting it says nothing of the level that came of it.</summary>
    internal Levelled? Levelled { get; init; }
    /// <summary>The answer to what became of the servers handed over, none from a program that does not know the question.</summary>
    internal Served? Served { get; init; }
    /// <summary>What to ask now that the turn is over, none where the answer could not be used.</summary>
    public Control.Context? Asks { get; init; }
}

internal sealed record Applied(Tier? Tier);
internal sealed record Levelled(string? Error);
internal sealed record Served(JsonElement? Status);
