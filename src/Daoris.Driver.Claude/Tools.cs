using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Runtime;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Claude;

public sealed partial class Codec
{
    const string DoorPrefix = "mcp__daoris__";

    internal static readonly ImmutableArray<string> Writes = ["Write", "Edit", "NotebookEdit"];
    internal static readonly ImmutableArray<string> Executions = ["Bash", "PowerShell"];
    internal static readonly ImmutableArray<string> Fetches = ["WebFetch", "WebSearch"];
    internal static readonly ImmutableArray<string> TurnStarters = ["Monitor", "CronCreate", "ScheduleWakeup", "SetGoal", "RemoteTrigger", "Workflow"];
    internal static readonly ImmutableArray<string> Outside = ["DesignSync", "EnterWorktree", "ExitWorktree", "ListAgents",
        "McpTaskCheck", "PublishPlugin", "PushNotification", "SendMessage", "ShareOnboardingGuide"];

    static bool StartsTurn(string name) => name == "ProposeGoal" || TurnStarters.Contains(name);

    ActClass? Known(string name) => name switch
    {
        _ when Writes.Contains(name) => ActClass.Write,
        _ when Executions.Contains(name) => ActClass.Run,
        "Read" or "Glob" or "Grep" => ActClass.Read,
        _ when Fetches.Contains(name) => ActClass.Fetch,
        "Agent" or "Task" => ActClass.Helper,
        _ when Outside.Contains(name) => ActClass.Other,
        "Artifact" or "AskUserQuestion" or "ClaudeDesign" or "CronDelete" or "CronList"
            or "EndConversation" or "EnterPlanMode" or "ExitPlanMode"
            or "ListMcpResourcesTool" or "LSP" or "OfferChromeSetup" or "Projects"
            or "propose_skills" or "ReadMcpResourceDirTool" or "ReadMcpResourceTool"
            or "ReadNotifications" or "ReportFindings" or "SendFeedback"
            or "SendUserFile" or "SendUserMessage"
            or "ShowOnboardingRolePicker" or "Skill" or "SubagentHandback" or "TaskCreate" or "TaskGet"
            or "TaskList" or "TaskStop" or "TaskUpdate" or "TodoWrite" or "ToolSearch" or "WaitForMcpServers"
            or "KillShell" or "KillBash" or "ListPeers" or "Brief" or "ListMcpResources"
            or "ReadMcpResource" or "ReadMcpResourceDir" => ActClass.Other,
        _ when name.StartsWith(DoorPrefix, StringComparison.Ordinal) && state.Doors.ContainsKey(name[DoorPrefix.Length..])
            => ActClass.Door,
        _ => null
    };

    void Observe(JsonElement block, string? parent)
    {
        var id = block.Name("id");
        var input = block.GetProperty("input");
        var use = Match(id, block.Name("name"), input);
        if (use.ObservedInput is { } prior && (use.Parent != parent || !JsonElement.DeepEquals(prior, input))) throw new JsonException();
        if (use.ChildPermission is { } child && child != (parent != null)) throw new JsonException();
        Turn = Turn with { Open = Turn.Open.SetItem(id, use with { ObservedInput = input, Parent = parent }) };
    }

    ToolUse Match(string id, string name, JsonElement input)
    {
        if (StartsTurn(name) || Outside.Contains(name) || name == "ListPeers") throw new BrokenLaunch();
        if (input.ValueKind != JsonValueKind.Object || Turn.Completed.Contains(id)) throw new JsonException();
        if (name is "Task" or "Agent" && input.Optional("isolation") == "worktree") throw new BrokenLaunch();
        if (!Turn.Open.TryGetValue(id, out var use))
            return new(name, input, Known(name) ?? ActClass.Other) { Order = Turn.Open.Count + Turn.Completed.Count };
        if (use.Name != name) throw new JsonException();
        return use;
    }

    ActId Act(string id) => new(state.Run, Turn.Number, id);

    void Permission(string id, string name, JsonElement input, string? agent)
    {
        if (state.Excluded.Contains(name)) throw new BrokenLaunch();
        var use = Match(id, name, input);
        if (use.ChildPermission.HasValue || use.Proposed || use.ObservedInput != null && (use.Parent is null) != (agent is null))
            throw new JsonException();
        use = use with { Input = input, ChildPermission = agent != null, Proposed = use.Class != ActClass.Door };
        Turn = Turn with { Open = Turn.Open.SetItem(id, use) };
        if (use.Proposed) reports.Add(new ActProposed(Act(id), use.Class, null, input.GetRawText()));
    }

    void Door(string id, string door, JsonElement input)
    {
        var use = Match(id, DoorPrefix + door, input);
        if (use.Proposed || !JsonElement.DeepEquals(use.Input, input)) throw new JsonException();
        Turn = Turn with { Open = Turn.Open.SetItem(id, use with { Proposed = true }) };
        var text = state.Doors[door].ReadInput(input);
        reports.Add(new ActProposed(Act(id), ActClass.Door, door, text));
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
