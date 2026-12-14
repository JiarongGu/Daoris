using System.Text.Json;
using Daoris.Runtime;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Claude;

public sealed partial class Codec
{
    const string DoorPrefix = "mcp__daoris__";

    ActClass? Known(string name) => name switch
    {
        "Write" or "Edit" or "NotebookEdit" => ActClass.Write,
        "Bash" or "PowerShell" or "Monitor" => ActClass.Run,
        "Read" or "Glob" or "Grep" => ActClass.Read,
        "WebFetch" or "WebSearch" => ActClass.Fetch,
        "Agent" or "Task" => ActClass.Helper,
        "Artifact" or "AskUserQuestion" or "ClaudeDesign" or "CronCreate" or "CronDelete" or "CronList"
            or "EndConversation" or "EnterPlanMode" or "EnterWorktree" or "ExitPlanMode" or "ExitWorktree"
            or "ListAgents" or "ListMcpResourcesTool" or "LSP" or "OfferChromeSetup" or "Projects"
            or "propose_skills" or "PushNotification" or "ReadMcpResourceDirTool" or "ReadMcpResourceTool"
            or "ReadNotifications" or "RemoteTrigger" or "ReportFindings" or "ScheduleWakeup" or "SendFeedback"
            or "SendMessage" or "SendUserFile" or "SendUserMessage" or "SetGoal" or "ShareOnboardingGuide"
            or "ShowOnboardingRolePicker" or "Skill" or "SubagentHandback" or "TaskCreate" or "TaskGet"
            or "TaskList" or "TaskStop" or "TaskUpdate" or "TodoWrite" or "ToolSearch" or "WaitForMcpServers"
            or "Workflow" or "KillShell" or "KillBash" or "ListPeers" or "Brief" or "ListMcpResources"
            or "ReadMcpResource" or "ReadMcpResourceDir" or "ProposeGoal" => ActClass.Other,
        _ when name.StartsWith(DoorPrefix, StringComparison.Ordinal) && state.Doors.ContainsKey(name[DoorPrefix.Length..])
            => ActClass.Door,
        _ => null
    };

    ActClass Classify(string name) => Known(name) ?? ActClass.Other;

    ActId Act(string id) => new(state.Run, state.Turn ?? throw new JsonException(), id);

    void Observe(JsonElement block, string? parent)
    {
        var id = block.Name("id");
        var input = block.GetProperty("input");
        var use = Match(id, block.Name("name"), input);
        if (use.ObservedInput is { } prior && (use.Parent != parent || !JsonElement.DeepEquals(prior, input))) throw new JsonException();
        if (use.Asked && (use.AgentId is null) != (parent is null)) throw new JsonException();
        state = state with { Open = state.Open.SetItem(id, use with { ObservedInput = input, Parent = parent }) };
    }

    ToolUse Match(string id, string name, JsonElement input)
    {
        if (input.ValueKind != JsonValueKind.Object || state.Completed.Contains(id)) throw new JsonException();
        if (!state.Open.TryGetValue(id, out var use)) return new(name, input) { Order = state.Open.Count + state.Completed.Count };
        if (use.Name != name) throw new JsonException();
        return use;
    }

    void Permission(string request, string id, string name, JsonElement input, string? agent)
    {
        var use = Match(id, name, input);
        if (use.Held || use.Asked || use.ObservedInput != null && (use.Parent is null) != (agent is null)) throw new JsonException();
        var of = Classify(name);
        use = use with { PermissionId = request, AgentId = agent, Asked = true, Input = input };
        state = state with { Open = state.Open.SetItem(id, use) };
        if (of != ActClass.Door) reports.Add(new ActProposed(Act(id), of, null, input.GetRawText()));
    }

    void Door(string request, string id, string door, JsonElement input)
    {
        var use = Match(id, DoorPrefix + door, input);
        if (use.CallId is not null || !JsonElement.DeepEquals(use.Input, input)) throw new JsonException();
        state = state with { Open = state.Open.SetItem(id, use with { CallId = request }) };
        reports.Add(new ActProposed(Act(id), ActClass.Door, door, state.Doors[door].ReadInput(input)));
    }

    void ReportUnasked(string id, ToolUse use)
    {
        var of = Classify(use.Name);
        if (use.Asked || of == ActClass.Door) return;
        reports.Add(new ActProposed(Act(id), of, null, use.Input.GetRawText()));
    }

    void Complete(JsonElement block, string? parent)
    {
        var id = block.Name("tool_use_id");
        bool? error = block.TryGetProperty("is_error", out var flag) && flag.ValueKind != JsonValueKind.Null
            ? flag.GetBoolean() : null;
        if (state.Completed.Contains(id)) return;
        var use = state.Open[id];
        if (use.ObservedInput != null && parent != use.Parent || use.Asked && (use.AgentId is null) != (parent is null))
            throw new JsonException();
        var of = Classify(use.Name);
        if (use.Refused && error == false) throw new JsonException();
        if (of != ActClass.Door && !use.Refused)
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
        Release(use.PermissionId, id);
        Release(use.CallId, id);
        state = state with
        {
            Open = state.Open.Remove(id),
            Completed = state.Completed.Add(id)
        };
    }
}
