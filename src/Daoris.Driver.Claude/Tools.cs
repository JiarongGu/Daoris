using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Claude;

public sealed partial class Codec
{
    const string DoorPrefix = "mcp__daoris__";

    /// <summary>The program's own form for a question. Its answer belongs in a form that nobody here fills in, so allowing it would hand the agent an empty one.
    /// An agent asks the person in its own words instead, whichever program it runs in.</summary>
    const string AskForm = "AskUserQuestion";
    public const string AskInWords = "This form does not reach the person. They read and answer in this conversation. Write the question in your reply, with any choices as a numbered list under it, and end your turn. Their answer comes as your next message.";

    internal static readonly ImmutableArray<string> Reads = ["Read", "Glob", "Grep"];
    public static readonly ImmutableArray<string> Writes = ["Write", "Edit", "NotebookEdit",
        "DesignSync", "PublishPlugin", "SavePlugin", "PushNotification", "ShareOnboardingGuide", "Artifact", "SendUserFile", "ClaudeDesign"];
    public static readonly ImmutableArray<string> Executions = ["Bash", "PowerShell"];
    static readonly ImmutableArray<string> Others = [AskForm, "CronDelete", "CronList", "EndConversation", "EnterPlanMode", "ExitPlanMode",
        "ListAgents", "ListMcpResourcesTool", "LSP", "McpTaskCheck", "OfferChromeSetup", "Projects", "propose_skills", "ReadMcpResourceDirTool",
        "ReadMcpResourceTool", "ReadNotifications", "ReportFindings", "SendFeedback", "SendUserMessage", "ShowOnboardingRolePicker", "Skill",
        "SubagentHandback", "TaskCreate", "TaskGet", "TaskList", "TaskStop", "TaskUpdate", "TodoWrite", "ToolSearch", "WaitForMcpServers",
        "KillShell", "KillBash", "ListPeers", "Brief", "ListMcpResources", "ReadMcpResource", "ReadMcpResourceDir"];

    /// <summary>Every built-in tool and alias a launch can offer, by the class of its acts.</summary>
    internal static readonly ImmutableSortedDictionary<ActClass, ImmutableArray<string>> Own = ImmutableSortedDictionary.CreateRange(
        new Dictionary<ActClass, ImmutableArray<string>>
        {
            [ActClass.Read] = Reads, [ActClass.Write] = Writes, [ActClass.Run] = Executions, [ActClass.Fetch] = ["WebFetch", "WebSearch"],
            [ActClass.Helper] = ["Agent", "Task"], [ActClass.Other] = Others,
        });
    internal static readonly ImmutableArray<string> TurnStarters = ["Monitor", "CronCreate", "ScheduleWakeup", "SetGoal", "RemoteTrigger", "Workflow"];
    internal static readonly ImmutableArray<string> Unavailable = ["SendMessage", "EnterWorktree", "ExitWorktree"];

    static bool StartsTurn(string name) => name == "ProposeGoal" || TurnStarters.Contains(name);

    ActClass? Known(string name) => Classify(name) ??
        (name.StartsWith(DoorPrefix, StringComparison.Ordinal) && state.Names.ContainsKey(name[DoorPrefix.Length..]) ? ActClass.Door : null);

    /// <summary>The class the card gives a built-in tool or alias, null for one the card does not know yet.</summary>
    public static ActClass? Classify(string name) => Unavailable.Contains(name) ? ActClass.Other
        : Own.Where(own => own.Value.Contains(name)).Select(own => (ActClass?)own.Key).FirstOrDefault();

    void CheckTool(string name)
    {
        if (state.ReadOnly && !Reads.Contains(name) && Known(name) != ActClass.Door)
            throw NotForReading(Served(name, null).Tool!);
    }

    static BrokenLaunch NotForReading(string tool) => new($"A read-only session asked for {tool}, which it does not have.");

    void Observe(JsonElement block, string? parent)
    {
        var id = block.Name("id");
        var input = block.GetProperty("input");
        var use = Match(id, block.Name("name"), input);
        if (use.ObservedInput is { } prior && (use.Parent != parent || !JsonElement.DeepEquals(prior, input))) throw new JsonException();
        if (use.ChildPermission is { } child && child != (parent != null)) throw new JsonException();
        Turn = Turn with { Open = Turn.Open.SetItem(id, use with { ObservedInput = input, Parent = parent }) };
    }

    ToolUse Match(string id, string name, JsonElement input, bool call = false)
    {
        CheckTool(name);
        if (StartsTurn(name) || Unavailable.Contains(name)) throw new BrokenLaunch();
        if (!call && input.ValueKind != JsonValueKind.Object || Turn.Completed.Contains(id)) throw new JsonException();
        if (name is "Task" or "Agent" && input.Optional("isolation") == "worktree") throw new BrokenLaunch();
        if (!Turn.Open.TryGetValue(id, out var use))
            return new(name, input, Known(name) ?? ActClass.Other) { Order = Turn.Open.Count + Turn.Completed.Count };
        if (use.Name != name) throw new JsonException();
        return use;
    }

    ActId Act(string id) => new(state.Run, Turn.Number, id);

    void Permission(string id, string name, JsonElement input, string? agent)
    {
        var use = Match(id, name, input);
        if (use.ChildPermission.HasValue || use.Proposed || use.ObservedInput != null && (use.Parent is null) != (agent is null))
            throw new JsonException();
        use = use with { Input = input, ChildPermission = agent != null, Proposed = use.Class != ActClass.Door && name != AskForm };
        Turn = Turn with { Open = Turn.Open.SetItem(id, use) };
        if (use.Proposed) Propose(id, use, waits: true);
    }

    void Propose(string id, ToolUse use, bool waits)
    {
        var (about, files) = Tell(use.Name, use.Input);
        reports.Add(new ActProposed(Act(id), use.Class, null, use.Input.GetRawText()) { NeedsDecision = waits, About = about, Files = files });
    }

    /// <summary>What a tool's input says of it. The names of the fields are the tool's own. One that is missing or misshapen is left out.</summary>
    static (ActAbout About, IReadOnlyList<FileLocation>? Files) Tell(string name, JsonElement input)
    {
        ActAbout About(Deed does, string? subject = null) => new(does, subject) { Tool = name };
        FileLocation[]? At(string? patch = null) => input.Said("file_path", "notebook_path") is { } path ? [new(path, Line()) { Patch = patch }] : null;
        int? Line() => input.Field("offset") is { ValueKind: JsonValueKind.Number } offset && offset.TryGetInt32(out var n) && n > 0 ? n : null;
        return name switch
        {
            "Read" => (About(Deed.Read), At()),
            "Grep" => (About(Deed.Search, input.Said("pattern")) with { Within = input.Said("path", "glob") }, null),
            "Glob" => (About(Deed.List, input.Said("pattern")) with { Within = input.Said("path") }, null),
            "Write" => (About(Deed.Write), At(Patches.Whole('+', input.Said("content")))),
            "Edit" => (About(Deed.Edit), At(Patches.Between(input.Said("old_string"), input.Said("new_string") ?? ""))),
            "NotebookEdit" => (About(Deed.Edit), At(Patches.Whole('+', input.Said("new_source")))),
            "Bash" or "PowerShell" => (About(Deed.Run, input.Said("command")) with { Note = input.Said("description") }, null),
            "WebFetch" => (About(Deed.Fetch, input.Said("url")) with { Note = input.Said("prompt") }, null),
            "WebSearch" => (About(Deed.WebSearch, input.Said("query")), null),
            "Agent" or "Task" => (About(Deed.Delegate, input.Said("description", "prompt")), null),
            "TodoWrite" => (About(Deed.Plan), null),
            "TaskCreate" or "TaskUpdate" => (About(Deed.Plan, input.Said("subject")), null),
            _ => (Served(name, input.Said()), At()),
        };
    }

    // The CLI joins a connected server and its tool as mcp__server__tool.
    static ActAbout Served(string name, string? subject) => name.StartsWith("mcp__", StringComparison.Ordinal) && name.IndexOf("__", 5, StringComparison.Ordinal) is > 5 and var at
        ? new(Deed.Other, subject) { Tool = $"{name[5..at]}/{name[(at + 2)..]}", Service = true }
        : new(Deed.Other, subject) { Tool = name };

    // Claude's own tools return a picture the way the model service writes one. Every other block is MCP's.
    static string Words(JsonElement block) => block.Field("source") is var source && source.Said("type") == "base64" && source.Field("data") is { ValueKind: JsonValueKind.String } data
        ? Daoris.Driver.Mcp.Sized(source.Said("media_type") ?? block.Name("type"), data) : Daoris.Driver.Mcp.Word(block);

    string? Door(string id, string name, JsonElement input)
    {
        var use = Match(id, DoorPrefix + name, input, call: true);
        if (use.Proposed || use.Refused || !JsonElement.DeepEquals(use.Input, input)) throw new JsonException();
        var door = state.Names[name];
        ActProposed proposal;
        try { proposal = state.Doors[door].Propose(Act(id), door, input); }
        catch (JsonException error)
        {
            Turn = Turn with { Open = Turn.Open.SetItem(id, use with { Refused = true }) };
            return error.Message;
        }
        Turn = Turn with { Open = Turn.Open.SetItem(id, use with { Proposed = true }) };
        reports.Add(proposal);
        return null;
    }

    void ReportUnasked(string id, ToolUse use)
    {
        if (!use.Proposed && use.Class != ActClass.Door) Propose(id, use, waits: false);
    }

    void Complete(JsonElement block, string? parent)
    {
        var id = block.Name("tool_use_id");
        bool? error = block.TryGetProperty("is_error", out var flag) && flag.ValueKind != JsonValueKind.Null
            ? flag.GetBoolean() : null;
        if (Turn.Completed.Contains(id)) return;
        var use = Turn.Open[id];
        if (use.ObservedInput != null && parent != use.Parent || use.ChildPermission is { } child && child != (parent != null))
            throw new JsonException();
        if (use.Refused && error == false) throw new JsonException();
        if (use.Class != ActClass.Door && !use.Refused)
        {
            var result = block.TryGetProperty("content", out var content) ? content.ValueKind switch
            {
                JsonValueKind.String => content.GetString()!,
                JsonValueKind.Array => string.Join('\n', content.EnumerateArray().Select(Words)),
                JsonValueKind.Null => "",
                _ => throw new JsonException()
            } : "";
            // Every known tool asks before it begins. One that failed without asking never began: the program could not read its input, say.
            if (error == true && !use.Proposed && Classify(use.Name) is not null)
                reports.Add(new ActTurnedAway(Act(id), use.Class, use.Input.GetRawText(), result) { About = Tell(use.Name, use.Input).About });
            else
            {
                ReportUnasked(id, use);
                reports.Add(new ActDone(Act(id), result) { Failed = error == true });
            }
            if (error != true && use.Name == "TodoWrite" && parent is null) Plan(use.Input.Field("todos"));
        }
        Release(id);
        Turn = Turn with
        {
            Open = Turn.Open.Remove(id),
            Completed = Turn.Completed.Add(id)
        };
    }

    void Plan(JsonElement todos)
    {
        if (todos.ValueKind != JsonValueKind.Array) return;
        List<PlanStep> steps = [];
        foreach (var todo in todos.EnumerateArray())
        {
            if (todo.Field("content").ValueKind != JsonValueKind.String) return;
            var status = todo.Field("status") is { ValueKind: JsonValueKind.String } field ? field.GetString() : null;
            steps.Add(new(todo.Text("content"), status is "in_progress" ? "inProgress" : status));
        }
        reports.Add(new Progress(Turn.Number, steps));
    }
}
