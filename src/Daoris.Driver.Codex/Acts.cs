using System.Text.Json;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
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
            var act = Allocate("door:" + call);
            try { reports.Add(state.Launch.Start.Doors[door].Propose(act, door, RunDoor.Arguments(p))); }
            catch (JsonException error)
            {
                lines.Add(ToolResult(rpc, ActEnd.Refused, error.Message));
                return;
            }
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
        var proposed = Propose(key, write ? ActClass.Write : ActClass.Run, p.Optional("command") ?? use.Input, native: use, waits: true);
        use = use with { Acts = use.Acts.Add(proposed) };
        if (approval != null) use = use with { Approvals = use.Approvals.Add(approval) };
        Save(item, use);
        Current = Current with { Pending = Current.Pending.Add(proposed, rpc) };
    }

    /// <summary>Answer an approval. A declined act goes no further, and its item's end says nothing more of it.</summary>
    public static Reading Decide(Protocol state, ActId act, bool allow)
    {
        if (state.Stage != Stage.Ready || state.Turn is not { } turn || !turn.Pending.TryGetValue(act, out var id)
            || turn.Items.FirstOrDefault(i => i.Value.Acts.Contains(act)) is not { Value: { } use } item) return new(state, [], []);
        turn = turn with { Pending = turn.Pending.Remove(act) };
        if (!allow) turn = turn with { Items = turn.Items.SetItem(item.Key, use with { Refused = use.Refused.Add(act) }) };
        return new(state with { Turn = turn }, [], [JsonSerializer.Serialize(new { id, result = new { decision = allow ? "accept" : "decline" } })]);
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

    ActId Allocate(string key)
    {
        if (Current.Used.Contains(key)) throw new JsonException();
        var act = new ActId(state.Launch.Start.Run, Current.Number, key);
        Current = Current with { Used = Current.Used.Add(key) };
        return act;
    }

    ActId Propose(string key, ActClass of, string input, Native native, bool waits = false)
    {
        var act = Allocate(key);
        reports.Add(new ActProposed(act, of, null, input)
        {
            NeedsDecision = waits, About = native.About, Files = native.Files,
        });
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
        var act = Propose("item:" + id, use.Class, use.Input, native: use);
        return use with { Acts = [act] };
    }

    void NativeItem(JsonElement item, string type, string id, bool start)
    {
        var use = Read(item, type);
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
        // A web search starts before the server knows what it will look for.
        var about = type == "webSearch" && Read(item, type).About is { } known && known != use.About ? known : null;
        foreach (var act in use.Acts.Where(act => !use.Refused.Contains(act)))
            reports.Add(new ActDone(act, Outcome(item, type)) { Failed = item.Said("status") is "failed" or "declined", About = about });
        Current = Current with { Items = Current.Items.Remove(id) };
    }

    static Native Read(JsonElement item, string type) => type switch
    {
        "commandExecution" => Command(item),
        "fileChange" => Changing(item.GetProperty("changes"), new(type, ActClass.Write, "", new(Deed.Edit))),
        "webSearch" => new(type, ActClass.Fetch, item.Text("query"), Searching(item)),
        "imageView" => new(type, ActClass.Read, item.Name("path"), new(Deed.Read)) { Files = [new(item.Name("path"))] },
        "collabAgentToolCall" => new(type, ActClass.Helper, item.GetRawText(), new(Deed.Delegate, item.Said("prompt")) { Tool = item.Said("tool") }),
        "subAgentActivity" => new(type, ActClass.Helper, item.GetRawText(), new(Deed.Delegate, item.Said("agentPath")) { Tool = item.Said("kind") }),
        "mcpToolCall" => new(type, Resources(item) ? ActClass.Read : ActClass.Other, item.GetRawText(), new(Deed.Other, item.Field("arguments").Said())
            { Tool = $"{item.Said("server")}/{item.Said("tool")}", Service = true }),
        _ => new(type, ActClass.Other, item.GetRawText(), new(Deed.Other) { Tool = type }),
    };

    // Codex's own tools for what servers offer to be read. It writes itself as the server, or the one it was asked about, which the arguments then name too.
    // A server's own tool can have such a name, and is not one of them.
    static bool Resources(JsonElement item) => item.Said("tool") is "list_mcp_resources" or "list_mcp_resource_templates" or "read_mcp_resource"
        && item.Said("server") is { } server && (server == "codex" || item.Field("arguments").Said("server") == server);

    // The server tells apart what a shell command reads, lists or searches. The act stays a run, whatever it is called.
    static Native Command(JsonElement item)
    {
        var command = item.Name("command");
        var parts = item.Field("commandActions") is { ValueKind: JsonValueKind.Array } known ? known.EnumerateArray().ToArray() : [];
        var kinds = parts.Select(p => p.Said("type")).Distinct().ToArray();
        string? Joined(string key) => parts.Select(p => p.Said(key)).OfType<string>().Distinct().ToArray() is { Length: > 0 } all ? string.Join(", ", all) : null;
        var run = new Native("commandExecution", ActClass.Run, command, new(Deed.Run,
            parts.Length > 0 && parts.All(p => p.Said("command") is not null) ? string.Join("; ", parts.Select(p => p.Said("command"))) : command));
        return kinds is not [var kind] ? run : kind switch
        {
            "read" when parts.All(p => p.Said("path") is not null) =>
                run with { About = new(Deed.Read), Files = [.. parts.Select(p => p.Said("path")!).Distinct().Select(path => new FileLocation(path))] },
            "listFiles" => run with { About = new(Deed.List) { Within = Joined("path") } },
            "search" when Joined("query") is { } query => run with { About = new(Deed.Search, query) { Within = Joined("path") } },
            _ => run,
        };
    }

    static Native Changing(JsonElement changes, Native use)
    {
        var files = changes.EnumerateArray().Where(c => c.Has("path")).Select(c => (Kind: c.Field("kind"), At: c)).ToArray();
        static Deed Does(JsonElement kind) => kind.Said("type") switch
        {
            "add" => Deed.Write, "delete" => Deed.Delete, _ => kind.Said("move_path") is null ? Deed.Edit : Deed.Move,
        };
        return use with
        {
            Input = changes.GetRawText(),
            About = new(files.Select(f => Does(f.Kind)).Distinct().ToArray() is [var one] ? one : Deed.Edit),
            Files = [.. files.Select(f => new FileLocation(f.At.Name("path"))
            {
                // A new or removed file comes as its text, a changed one as its hunks.
                Patch = Does(f.Kind) switch
                {
                    Deed.Write => Patches.Whole('+', f.At.Said("diff")), Deed.Delete => Patches.Whole('-', f.At.Said("diff")), _ => f.At.Said("diff"),
                },
                To = f.Kind.Said("move_path"),
            })],
        };
    }

    static ActAbout Searching(JsonElement item) => item.Field("action") is var action && action.Said("type") is "openPage" or "findInPage"
        ? new(Deed.Fetch, action.Said("url")) { Note = action.Said("pattern") }
        : new(Deed.WebSearch, item.Said("query") ?? action.Said("query"));

    // A patch and a search have no output of their own. Their item says nothing the act has not.
    static string Outcome(JsonElement item, string type) => type switch
    {
        "commandExecution" => item.Said("aggregatedOutput") ?? "",
        "fileChange" or "webSearch" or "imageView" => "",
        "mcpToolCall" when item.Field("error").Said("message") is { } why => why,
        "mcpToolCall" when item.Field("result").Field("content") is { ValueKind: JsonValueKind.Array } words => Mcp.Words(words),
        _ => item.GetRawText(),
    };

    void Flush()
    {
        if (state.Turn is { } turn)
            foreach (var (id, use) in turn.Items)
                if (use.Acts.IsEmpty) Observe(id, use);
    }
}
