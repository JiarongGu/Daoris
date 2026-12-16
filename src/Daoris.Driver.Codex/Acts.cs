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
            var input = state.Launch.Start.Doors[door].ReadInput(p.GetProperty("arguments"));
            var call = p.Name("callId");
            Identify(call, "dynamicToolCall");
            var act = Propose("door:" + call, ActClass.Door, input, door);
            Current = Current with { Pending = Current.Pending.Add(act, rpc) };
            return;
        }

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
        if (state.HoldApprovals) Current = Current with { Pending = Current.Pending.Add(proposed, rpc) };
        else lines.Add(Decision(rpc, true));
    }

    static string Decision(JsonElement id, bool allow) =>
        JsonSerializer.Serialize(new { id, result = new { decision = allow ? "accept" : "decline" } });

    internal static Reading Decide(Protocol state, ActId act, bool allow)
    {
        if (state.Stage != Stage.Ready || !state.HoldApprovals || state.Turn is not { } turn ||
            act.Id.StartsWith("door:", StringComparison.Ordinal) || !turn.Pending.TryGetValue(act, out var id))
            return new(state, [], []);
        return new(state with { Turn = turn with { Pending = turn.Pending.Remove(act) } }, [], [Decision(id, allow)]);
    }

    void Resolved(JsonElement rpc)
    {
        if (state.Turn is not { } turn) return;
        foreach (var (act, id) in turn.Pending)
            if (JsonElement.DeepEquals(id, rpc)) Current = turn with { Pending = turn.Pending.Remove(act) };
    }

    public static Reading Result(Protocol state, ActId act, ActEnd end, string text)
    {
        if (state.Stage != Stage.Ready || state.Turn is not { } turn || !act.Id.StartsWith("door:", StringComparison.Ordinal)
            || !turn.Pending.TryGetValue(act, out var id))
            return new(state, [], []);
        var line = JsonSerializer.Serialize(new
        {
            id, result = new { success = end == ActEnd.Done, contentItems = new[] { new { type = "inputText", text } } }
        });
        return new(state with { Turn = turn with { Pending = turn.Pending.Remove(act) } }, [], [line]);
    }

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
        Current = Current with { Items = Current.Items.Remove(id), Pending = Current.Pending.RemoveRange(use.Acts) };
    }

    void Flush()
    {
        if (state.Turn is { } turn)
            foreach (var (id, use) in turn.Items)
                if (use.Acts.IsEmpty) Observe(id, use);
    }
}
