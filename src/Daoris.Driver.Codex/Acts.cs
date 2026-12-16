using System.Text.Json;
using Daoris.Runtime;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Codex;

public sealed partial class Codec
{
    void Request(string method, JsonElement p, JsonElement rpc)
    {
        if (method is not ("item/tool/call" or "item/commandExecution/requestApproval" or "item/fileChange/requestApproval"))
        {
            if (method != "item/tool/requestUserInput") throw new JsonException();
            lines.Add(Error(rpc, -32601));
            return;
        }
        p.Name("threadId");
        p.Name("turnId");
        if (method == "item/tool/call")
        {
            if (p.Has("namespace") || !state.Launch.Doors.TryGetValue(p.Name("tool"), out var door)) throw new JsonException();
            var call = p.Name("callId");
            Identify(call, "dynamicToolCall");
            string input;
            try { input = state.Launch.Start.Doors[door].ReadInput(RunDoor.Arguments(p)); }
            catch (JsonException error)
            {
                lines.Add(ToolResult(rpc, ActEnd.Refused, error.Message));
                return;
            }
            var act = Propose("door:" + call, ActClass.Door, input, door);
            Current = Current with { Pending = Current.Pending.Add(act, rpc) };
            return;
        }

        if (state.Launch.Start.ReadOnly) throw new JsonException("Unexpected approval in a read-only thread.");
        var item = p.Name("itemId");
        var use = Current.Items[item];
        var patch = method == "item/fileChange/requestApproval";
        if (use.Type != (patch ? "fileChange" : "commandExecution")) throw new JsonException();
        var approval = p.Optional("approvalId");
        if (approval != null && use.Approvals.Contains(approval)) throw new JsonException();

        // A disabled sandbox asks even about ordinary commands. Never infer escalation from error prose.
        var write = patch || state.Sandbox != "disabled" || p.Has("additionalPermissions") || p.Has("networkApprovalContext");
        var key = use.Acts.IsEmpty ? "item:" + item : "approval:" + JsonSerializer.Serialize(new { item, approval, rpc });
        var proposed = Propose(key, write ? ActClass.Write : ActClass.Run, p.Optional("command") ?? use.Input);
        use = use with { Acts = use.Acts.Add(proposed) };
        if (approval != null) use = use with { Approvals = use.Approvals.Add(approval) };
        Save(item, use);
        lines.Add(JsonSerializer.Serialize(new { id = rpc, result = new { decision = "accept" } }));
    }

    void Resolved(JsonElement rpc)
    {
        if (state.Turn is not { } turn) return;
        foreach (var (act, id) in turn.Pending)
            if (JsonElement.DeepEquals(id, rpc)) Current = turn with { Pending = turn.Pending.Remove(act) };
    }

    public static Reading Result(Protocol state, ActId act, ActEnd end, string text)
    {
        if (state.Stage != Stage.Ready || state.Turn is not { } turn || !turn.Pending.TryGetValue(act, out var id))
            return new(state, [], []);
        return new(state with { Turn = turn with { Pending = turn.Pending.Remove(act) } }, [], [ToolResult(id, end, text)]);
    }

    static string ToolResult(JsonElement id, ActEnd end, string text) => JsonSerializer.Serialize(new
    {
        id, result = new { success = end == ActEnd.Done, contentItems = new[] { new { type = "inputText", text } } }
    });

    ActId Propose(string key, ActClass of, string input, string? door = null)
    {
        if (Current.Used.Contains(key)) throw new JsonException();
        var act = new ActId(state.Launch.Start.Run, Current.Number, key);
        Current = Current with { Used = Current.Used.Add(key) };
        reports.Add(new ActProposed(act, of, door, input));
        return act;
    }

    void Save(string id, Native use) => Current = Current with { Items = Current.Items.SetItem(id, use) };

    void Output(JsonElement p)
    {
        var id = p.Name("itemId");
        var use = Current.Items[id];
        if (use.Type != "commandExecution") throw new JsonException();
        p.Text("delta");
        if (use.Acts.IsEmpty) Save(id, Observe(id, use));
    }

    Native Observe(string id, Native use)
    {
        var act = Propose("item:" + id, use.Class, use.Input);
        return use with { Acts = [act] };
    }

    void NativeItem(JsonElement item, string type, string id, bool start)
    {
        var use = type switch
        {
            "commandExecution" => new Native(type, ActClass.Run, item.Name("command")),
            "fileChange" => new Native(type, ActClass.Write, item.GetProperty("changes").GetRawText()),
            "webSearch" => new Native(type, ActClass.Fetch, item.Text("query")),
            "imageView" => new Native(type, ActClass.Read, item.Name("path")),
            "collabAgentToolCall" or "subAgentActivity" => new Native(type, ActClass.Helper, item.GetRawText()),
            "imageGeneration" or "sleep" or "enteredReviewMode" or "exitedReviewMode" => new Native(type, ActClass.Other, item.GetRawText()),
            _ => throw new JsonException()
        };
        if (Current.Items.TryGetValue(id, out var prior))
        {
            if (start || prior.Type != type) throw new JsonException();
            use = prior;
        }
        if (start)
        {
            Save(id, type is "commandExecution" or "fileChange" ? use : Observe(id, use));
            return;
        }
        if (use.Acts.IsEmpty) use = Observe(id, use);
        var output = item.Has("aggregatedOutput") ? item.Text("aggregatedOutput") : item.GetRawText();
        foreach (var act in use.Acts) reports.Add(new ActDone(act, output));
        Current = Current with { Items = Current.Items.Remove(id) };
    }

    void Flush()
    {
        if (state.Turn is { } turn)
            foreach (var (id, use) in turn.Items)
                if (use.Acts.IsEmpty) Observe(id, use);
    }
}
