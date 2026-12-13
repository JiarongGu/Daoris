using System.Text.Json;
using Daoris.Runtime;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Claude;

public sealed partial class Codec
{
    const string DoorPrefix = "mcp__daoris__";

    static ActClass Classify(string name) => name switch
    {
        "Write" or "Edit" or "NotebookEdit" => ActClass.Write,
        "Bash" or "PowerShell" or "Monitor" => ActClass.Run,
        "Read" or "Glob" or "Grep" => ActClass.Read,
        "WebFetch" or "WebSearch" => ActClass.Fetch,
        "Agent" => ActClass.Helper,
        _ when name.StartsWith(DoorPrefix, StringComparison.Ordinal) && name.Length > DoorPrefix.Length => ActClass.Door,
        _ => ActClass.Other
    };

    ActId Act(string id) => new(state.Run, state.Turn ?? throw new JsonException(), id);

    void Observe(JsonElement block, string? parent)
    {
        var id = block.Name("id");
        var use = Match(id, block.Name("name"), block.GetProperty("input"));
        if (use.Parent != null && use.Parent != parent) throw new JsonException();
        state = state with { Open = state.Open.SetItem(id, use with { Parent = parent }) };
    }

    ToolUse Match(string id, string name, JsonElement input)
    {
        if (input.ValueKind != JsonValueKind.Object || state.Completed.Contains(id)) throw new JsonException();
        if (!state.Open.TryGetValue(id, out var use)) return new(name, input, null, null);
        if (use.Name != name || !JsonElement.DeepEquals(use.Input, input)) throw new JsonException();
        return use;
    }

    void Hold(string request, string id, string name, JsonElement input)
    {
        var use = Match(id, name, input);
        if (use.Held) throw new JsonException();
        var of = Classify(name);
        string? door = null;
        var body = input.GetRawText();
        if (of == ActClass.Door)
        {
            door = name[DoorPrefix.Length..];
            body = state.Doors[door].ReadInput(input);
        }
        state = state with { Open = state.Open.SetItem(id, use with { RequestId = request }) };
        reports.Add(new ActProposed(Act(id), of, door, body));
    }

    void Complete(JsonElement block, string? parent)
    {
        var id = block.Name("tool_use_id");
        if (state.Completed.Contains(id)) return;
        var use = state.Open[id];
        if (parent != use.Parent) throw new JsonException();
        var of = Classify(use.Name);
        if (of != ActClass.Door)
        {
            var act = Act(id);
            if (!use.Held) reports.Add(new ActProposed(act, of, null, use.Input.GetRawText()));
            var result = block.TryGetProperty("content", out var content) ? content.ValueKind switch
            {
                JsonValueKind.String => content.GetString()!,
                JsonValueKind.Array => content.GetRawText(),
                JsonValueKind.Null => "",
                _ => throw new JsonException()
            } : "";
            reports.Add(new ActDone(act, result));
        }
        state = state with
        {
            Open = state.Open.Remove(id),
            Completed = state.Completed.Add(id),
            Pending = use.RequestId is null ? state.Pending : state.Pending.Remove(use.RequestId)
        };
    }
}
