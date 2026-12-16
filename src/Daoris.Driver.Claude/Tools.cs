using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Runtime;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Claude;

public sealed partial class Codec
{
    const string DoorPrefix = "mcp__daoris__";

    internal static readonly ImmutableArray<string> Reads = ["Read", "Glob", "Grep"];
    public static readonly ImmutableArray<string> Writes = ["Write", "Edit", "NotebookEdit",
        "DesignSync", "PublishPlugin", "PushNotification", "ShareOnboardingGuide", "Artifact", "SendUserFile", "ClaudeDesign"];
    public static readonly ImmutableArray<string> Executions = ["Bash", "PowerShell"];
    internal static readonly ImmutableArray<string> TurnStarters = ["Monitor", "CronCreate", "ScheduleWakeup", "SetGoal", "RemoteTrigger", "Workflow"];
    internal static readonly ImmutableArray<string> Unavailable = ["SendMessage", "EnterWorktree", "ExitWorktree"];

    static bool StartsTurn(string name) => name == "ProposeGoal" || TurnStarters.Contains(name);

    ActClass? Known(string name) => name switch
    {
        _ when Writes.Contains(name) => ActClass.Write,
        _ when Executions.Contains(name) => ActClass.Run,
        _ when Reads.Contains(name) => ActClass.Read,
        "WebFetch" or "WebSearch" => ActClass.Fetch,
        "Agent" or "Task" => ActClass.Helper,
        _ when Unavailable.Contains(name) => ActClass.Other,
        "AskUserQuestion" or "CronDelete" or "CronList"
            or "EndConversation" or "EnterPlanMode" or "ExitPlanMode"
            or "ListAgents" or "ListMcpResourcesTool" or "LSP" or "McpTaskCheck" or "OfferChromeSetup" or "Projects"
            or "propose_skills" or "ReadMcpResourceDirTool" or "ReadMcpResourceTool"
            or "ReadNotifications" or "ReportFindings" or "SendFeedback"
            or "SendUserMessage"
            or "ShowOnboardingRolePicker" or "Skill" or "SubagentHandback" or "TaskCreate" or "TaskGet"
            or "TaskList" or "TaskStop" or "TaskUpdate" or "TodoWrite" or "ToolSearch" or "WaitForMcpServers"
            or "KillShell" or "KillBash" or "ListPeers" or "Brief" or "ListMcpResources"
            or "ReadMcpResource" or "ReadMcpResourceDir" => ActClass.Other,
        _ when name.StartsWith(DoorPrefix, StringComparison.Ordinal) && state.Doors.ContainsKey(name[DoorPrefix.Length..])
            => ActClass.Door,
        _ => null
    };

    void CheckTool(string name)
    {
        if (state.ReadOnly && !Reads.Contains(name) &&
            !(name == DoorPrefix + Session.HandBack && state.Doors.ContainsKey(Session.HandBack)))
            throw new BrokenLaunch();
    }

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
        use = use with { Input = input, ChildPermission = agent != null, Proposed = use.Class != ActClass.Door };
        Turn = Turn with { Open = Turn.Open.SetItem(id, use) };
        if (use.Proposed) reports.Add(new ActProposed(Act(id), use.Class, null, input.GetRawText()));
    }

    string? Door(string id, string door, JsonElement input)
    {
        var use = Match(id, DoorPrefix + door, input, call: true);
        if (use.Proposed || use.Refused || !JsonElement.DeepEquals(use.Input, input)) throw new JsonException();
        string text;
        try { text = state.Doors[door].ReadInput(input); }
        catch (JsonException error)
        {
            Turn = Turn with { Open = Turn.Open.SetItem(id, use with { Refused = true }) };
            return error.Message;
        }
        Turn = Turn with { Open = Turn.Open.SetItem(id, use with { Proposed = true }) };
        reports.Add(new ActProposed(Act(id), ActClass.Door, door, text));
        return null;
    }

    void ReportUnasked(string id, ToolUse use)
    {
        if (!use.Proposed && use.Class != ActClass.Door) reports.Add(new ActProposed(Act(id), use.Class, null, use.Input.GetRawText()));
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
            ReportUnasked(id, use);
            var result = block.TryGetProperty("content", out var content) ? content.ValueKind switch
            {
                JsonValueKind.String => content.GetString()!,
                JsonValueKind.Array => content.GetRawText(),
                JsonValueKind.Null => "",
                _ => throw new JsonException()
            } : "";
            reports.Add(new ActDone(Act(id), result));
        }
        Release(id);
        Turn = Turn with
        {
            Open = Turn.Open.Remove(id),
            Completed = Turn.Completed.Add(id)
        };
    }
}
