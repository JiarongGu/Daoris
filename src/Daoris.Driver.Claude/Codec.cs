using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Runtime;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Claude;

/// <summary>One decoder per line. Publish its state and reports together only after the last block decodes.</summary>
public sealed partial class Codec
{
    sealed class BrokenLaunch : Exception;

    Protocol state;
    readonly ImmutableArray<Report>.Builder reports = ImmutableArray.CreateBuilder<Report>();
    string? controlError;
    string? initialized;
    Request? incoming;
    bool stamped;

    Codec(Protocol before) => state = before;

    TurnState Turn
    {
        get => state.Turn ?? throw new BrokenLaunch();
        set => state = state with { Turn = value };
    }

    public static Reading Read(Protocol state, string? line)
    {
        if (state.Ended) return new(state, []);
        var codec = new Codec(state);
        if (line is null)
        {
            codec.ReportOpenUses();
            return new(state with { Ended = true }, codec.reports.ToImmutable(), EndOfStream: true);
        }
        try
        {
            return codec.Envelope(line);
        }
        catch (BrokenLaunch)
        {
            return new(state with { Ended = true }, [new Malformed(line), new RunEnded("broken launch")]);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException or ArgumentOutOfRangeException)
        {
            var refusal = codec.incoming is { } request ? request with { MustRefuse = true, ToolUseId = null } : null;
            if (refusal != null && !state.Pending.ContainsKey(refusal.Id))
                state = state with { Pending = state.Pending.Add(refusal.Id, refusal) };
            return new(state, [new Malformed(line)], Request: refusal);
        }
    }

    Reading Envelope(string line)
    {
        var frame = JsonElement.Parse(line);
        var type = frame.Name("type");
        if (type == "control_request") Request(frame);
        var parent = frame.Optional("parent_tool_use_id");
        if (frame.Optional("session_id") is { } session && session != state.SessionId) throw new BrokenLaunch();

        if (type == "result" && state.LastResult is { } last && frame.Optional("uuid") == last.Name("uuid"))
            return JsonElement.DeepEquals(last, frame) ? new(state, []) : throw new BrokenLaunch();
        if (type is "assistant" or "stream_event" or "user" or "result" && state.Turn is null) throw new BrokenLaunch();
        if (type is "user" or "result" && frame.TryGetProperty("origin", out var origin)
            && origin.ValueKind != JsonValueKind.Null && origin.Name("kind") != "human") throw new BrokenLaunch();
        if (parent is null && type is "assistant" or "stream_event" or "result") CheckInput(frame);

        if (Replay(type, frame, out var skip)) return new(state, []);
        switch (type)
        {
            case "system": SystemMessage(frame, parent); break;
            case "stream_event": Stream(frame, parent); break;
            case "assistant": Assistant(frame, parent, skip); break;
            case "user": User(frame.GetProperty("message").GetProperty("content"), parent, skip); break;
            case "result": if (parent is null) Finish(frame, line); break;
            case "rate_limit_event": Rate(frame.GetProperty("rate_limit_info")); break;
            case "control_request" or "command_lifecycle": break;
            case "control_cancel_request": state = state with { Pending = state.Pending.Remove(frame.Name("request_id")) }; break;
            case "control_response": Response(frame.GetProperty("response")); break;
            case "conversation_reset": throw new BrokenLaunch();
            default: throw new JsonException();
        }
        return new(state, reports.ToImmutable(), controlError, incoming, initialized);
    }

    bool Replay(string type, JsonElement frame, out int skip)
    {
        skip = 0;
        if (type is not ("assistant" or "user") || frame.Optional("uuid") is not { } uuid) return false;
        if (Turn.Frames.TryGetValue((type, uuid), out var prior))
        {
            if (JsonElement.DeepEquals(prior, frame)) return true;
            if (!SameExcept(prior, frame, "message")) throw new JsonException();
            var before = prior.GetProperty("message");
            var after = frame.GetProperty("message");
            if (!SameExcept(before, after, "content")) throw new JsonException();
            var prefix = before.GetProperty("content");
            var blocks = after.GetProperty("content");
            skip = prefix.GetArrayLength();
            if (blocks.GetArrayLength() <= skip) throw new JsonException();
            for (var index = 0; index < skip; index++)
                if (!JsonElement.DeepEquals(prefix[index], blocks[index])) throw new JsonException();
        }
        Turn = Turn with { Frames = Turn.Frames.SetItem((type, uuid), frame) };
        return false;
    }

    static bool SameExcept(JsonElement before, JsonElement after, string except) =>
        before.GetPropertyCount() == after.GetPropertyCount() && before.EnumerateObject().All(field =>
            field.NameEquals(except) || after.TryGetProperty(field.Name, out var value) && JsonElement.DeepEquals(field.Value, value));

    void SystemMessage(JsonElement frame, string? parent)
    {
        switch (frame.Name("subtype"))
        {
            case "init" when parent is null:
                if (state.Turn is null) throw new BrokenLaunch();
                frame.Name("session_id");
                var tools = frame.GetProperty("tools").EnumerateArray().Select(t => t.Identifier()).ToArray();
                if (tools.Any(StartsTurn)) throw new BrokenLaunch();
                if (tools.Any(name => Known(name) is null)
                    || state.Doors.Keys.Any(door => !tools.Contains(DoorPrefix + door))) throw new JsonException();
                break;
            case "status" when parent is null && frame.Optional("status") == "requesting":
                break;
            case "compact_boundary":
                if (parent is null) reports.Add(new ProviderCompacted());
                return;
            case "session_state_changed":
            case "mirror_error" or "status" or "task_started" or "task_progress" or "task_notification" or "task_updated" or "api_retry":
                return;
            default: throw new JsonException();
        }
        CheckInput(frame);
        if (stamped) Evidence();
    }

    void Stream(JsonElement frame, string? parent)
    {
        var part = frame.GetProperty("event");
        string? model = null, text = null;
        switch (part.Name("type"))
        {
            case "message_start":
                if (parent is null) model = part.GetProperty("message").Name("model");
                break;
            case "content_block_delta":
                var delta = part.GetProperty("delta");
                text = delta.Name("type") switch
                {
                    "text_delta" => delta.Text("text"),
                    "thinking_delta" or "signature_delta" or "input_json_delta" or "citations_delta" => null,
                    _ => throw new JsonException()
                };
                break;
            case "ping" or "content_block_start" or "content_block_stop" or "message_delta" or "message_stop": break;
            default: throw new JsonException();
        }
        if (parent != null) return;
        if (stamped || model != null || text != null) Evidence(model);
        if (text is null) return;
        if (frame.Optional("uuid") is { } uuid)
        {
            if (Turn.Partials.Contains(uuid)) return;
            Turn = Turn with { Partials = Turn.Partials.Add(uuid) };
        }
        reports.Add(new Partial(Turn.Number, text));
    }

    void Assistant(JsonElement frame, string? parent, int skip)
    {
        var message = frame.GetProperty("message");
        var model = message.Name("model");
        var aborted = frame.TryGetProperty("aborted", out var flag) && flag.GetBoolean();
        var error = frame.Optional("error");
        if (aborted || error != null)
        {
            if (stamped) Evidence();
            if (!aborted && parent is null && error == "rate_limit" && !Turn.Limited) Limit(null);
            return;
        }
        if (parent is null)
        {
            Evidence(model);
            if (frame.TryGetProperty("context_usage", out var context))
            {
                var window = context.GetProperty("raw_max_tokens").GetInt32();
                if (window <= 0) throw new JsonException();
                reports.Add(new Fill(Turn.Number, context.Count("total_tokens"), window));
            }
        }
        foreach (var block in message.GetProperty("content").EnumerateArray().Skip(skip))
        {
            switch (block.Name("type"))
            {
                case "text": if (parent is null) reports.Add(new Text(Turn.Number, block.Text("text"))); break;
                case "thinking": if (parent is null) reports.Add(new Thought(Turn.Number, block.Text("thinking"))); break;
                case "tool_use": Observe(block, parent); break;
                case "server_tool_use":
                    block.Name("id");
                    block.Name("name");
                    if (block.GetProperty("input").ValueKind != JsonValueKind.Object) throw new JsonException();
                    break;
                case "advisor_tool_result":
                    block.Name("tool_use_id");
                    if (block.GetProperty("content").ValueKind != JsonValueKind.Object) throw new JsonException();
                    break;
                case "tool_result": Complete(block, parent); break;
                default: throw new JsonException();
            }
        }
    }

    void User(JsonElement content, string? parent, int skip)
    {
        if (content.ValueKind == JsonValueKind.String) return;
        foreach (var block in content.EnumerateArray().Skip(skip))
        {
            switch (block.Name("type"))
            {
                case "text": break;
                case "tool_result": Complete(block, parent); break;
                default: throw new JsonException();
            }
        }
    }

    void CheckInput(JsonElement frame)
    {
        if (frame.Optional("resume_reason") != null) throw new BrokenLaunch();
        if (frame.Optional("user_message_uuid") is { } id) Stamp(id);
        if (frame.TryGetProperty("user_message_uuids", out var list) && list.ValueKind != JsonValueKind.Null)
            foreach (var uuid in list.EnumerateArray()) Stamp(uuid.Identifier());

        void Stamp(string uuid)
        {
            if (uuid != Turn.InputUuid) throw new BrokenLaunch();
            stamped = true;
        }
    }

    void Evidence(string? model = null)
    {
        var ran = new Ran(Turn.Number, "claude", null, model ?? Turn.Evidence?.Model, null);
        if (Turn.Evidence != ran)
        {
            reports.Add(ran);
            Turn = Turn with { Evidence = ran };
        }
    }
}

static class Wire
{
    public static string Identifier(this JsonElement value) => value.GetString() is { Length: > 0 } text ? text : throw new JsonException();
    public static string Name(this JsonElement value, string key) => value.GetProperty(key).Identifier();
    public static string Text(this JsonElement value, string key) => value.GetProperty(key).GetString() ?? throw new JsonException();
    public static string? Optional(this JsonElement value, string key) =>
        value.TryGetProperty(key, out var field) && field.ValueKind != JsonValueKind.Null ? field.Identifier() : null;
    public static long? ReadCount(this JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(key, out var field) && field.ValueKind == JsonValueKind.Number
            && field.TryGetInt64(out var count) && count >= 0 ? count : null;
    public static long Count(this JsonElement value, string key) => value.ReadCount(key) ?? throw new JsonException();
}
