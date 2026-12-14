using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Runtime;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Claude;

/// <summary>One decoder per line. Publish its state and reports together only after the last block decodes.</summary>
public sealed partial class Codec
{
    Protocol state;
    readonly ImmutableArray<Report>.Builder reports = ImmutableArray.CreateBuilder<Report>();
    Reply? reply;
    Request? incoming;
    ImmutableArray<string> inputs = [];

    Codec(Protocol before) => state = before;

    public static Reading Read(Protocol state, string? line)
    {
        if (state.Ended) return new(state, []);
        if (line is null)
            return new(new Protocol(state.Run) { Ended = true }, [new RunEnded("end of stream")]);
        var codec = new Codec(state);
        try
        {
            codec.Envelope(JsonElement.Parse(line), line);
            return new(codec.state, codec.reports.ToImmutable(), codec.reply, codec.incoming);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException or ArgumentOutOfRangeException)
        {
            var refusal = codec.incoming is { } request ? request with { MustRefuse = true, ToolUseId = null } : null;
            if (refusal != null && !state.Pending.ContainsKey(refusal.Id))
                state = state with { Pending = state.Pending.Add(refusal.Id, refusal) };
            return new(state, [new Malformed(line)], Request: refusal);
        }
    }

    void Envelope(JsonElement frame, string line)
    {
        var type = frame.Name("type");
        if (type == "control_request") Request(frame);
        var parent = frame.Optional("parent_tool_use_id");
        if (parent is null && type is "assistant" or "stream_event" or "result") inputs = Inputs(frame);
        if (frame.Optional("session_id") is { } session && state.SessionId is { } mark && mark != session)
            throw new JsonException();

        var uuid = frame.Optional("uuid");
        var count = type is "assistant" or "user" && frame.GetProperty("message").GetProperty("content") is { ValueKind: JsonValueKind.Array } content
            ? content.GetArrayLength() : 0;
        var skip = 0;
        if (uuid is not null)
        {
            if (state.Blocks.TryGetValue((type, uuid), out skip) && skip >= count) return;
            state = state with { Blocks = state.Blocks.SetItem((type, uuid), count) };
        }

        switch (type)
        {
            case "system": SystemMessage(frame, parent, line); break;
            case "stream_event": Stream(frame, parent); break;
            case "assistant": Assistant(frame, parent, skip); break;
            case "user": User(frame.GetProperty("message").GetProperty("content"), parent, skip); break;
            case "result": if (parent is null) Finish(frame); break;
            case "rate_limit_event": Rate(frame.GetProperty("rate_limit_info")); break;
            case "control_request": break;
            case "control_cancel_request": Cancel(frame.Name("request_id")); break;
            case "control_response": Response(frame.GetProperty("response")); break;
            case "command_lifecycle": Lifecycle(frame.Name("command_uuid"), frame.Name("state")); break;
            case "conversation_reset":
                frame.Name("new_conversation_id");
                frame.Name("uuid");
                frame.Name("session_id");
                break;
            default: throw new JsonException();
        }
    }

    void SystemMessage(JsonElement frame, string? parent, string line)
    {
        switch (frame.Name("subtype"))
        {
            case "init" when parent is null:
                var id = frame.Name("session_id");
                var tools = frame.GetProperty("tools").EnumerateArray().Select(t => t.Identifier()).ToArray();
                var unknown = tools.Where(name => Known(name) is null).ToImmutableArray();
                var missing = state.Doors.Keys.Where(door => !tools.Contains(DoorPrefix + door)).ToImmutableArray();
                if (state.SessionId is null) reports.Add(new Ready(id));
                state = state with { SessionId = id, UnknownTools = unknown, MissingDoors = missing };
                if (!unknown.IsEmpty || !missing.IsEmpty) reports.Add(new Malformed(line));
                break;
            case "compact_boundary":
                if (parent is null) reports.Add(new ProviderCompacted());
                break;
            case "session_state_changed":
                if (frame.Name("state") == "idle") Reconcile();
                break;
            case "mirror_error" or "status" or "task_started" or "task_progress" or "task_notification" or "task_updated" or "api_retry":
                break;
            default: throw new JsonException();
        }
    }

    void Stream(JsonElement frame, string? parent)
    {
        var part = frame.GetProperty("event");
        switch (part.Name("type"))
        {
            case "message_start":
                if (parent is null) Evidence(part.GetProperty("message").Name("model"));
                break;
            case "content_block_delta":
                var delta = part.GetProperty("delta");
                switch (delta.Name("type"))
                {
                    case "text_delta":
                        var text = delta.Text("text");
                        if (parent is null)
                        {
                            Evidence();
                            reports.Add(new Partial(text));
                        }
                        break;
                    case "thinking_delta" or "signature_delta" or "input_json_delta" or "citations_delta": break;
                    default: throw new JsonException();
                }
                break;
            case "ping" or "content_block_start" or "content_block_stop" or "message_delta" or "message_stop": break;
            default: throw new JsonException();
        }
    }

    void Assistant(JsonElement frame, string? parent, int skip)
    {
        var message = frame.GetProperty("message");
        var model = message.Name("model");
        if (frame.TryGetProperty("aborted", out var aborted) && aborted.GetBoolean()) return;
        if (frame.Optional("error") is { } error)
        {
            if (parent is null && error == "rate_limit" && !state.Limited) Limit(null);
            return;
        }
        if (parent is null)
        {
            Evidence(model);
            if (frame.TryGetProperty("context_usage", out var context)) FillWindow(context, "total_tokens", "raw_max_tokens");
        }
        foreach (var block in message.GetProperty("content").EnumerateArray().Skip(skip))
        {
            switch (block.Name("type"))
            {
                case "text": if (parent is null) reports.Add(new Text(block.Text("text"))); break;
                case "thinking": if (parent is null) reports.Add(new Thought(block.Text("thinking"))); break;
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

    static ImmutableArray<string> Inputs(JsonElement frame)
    {
        var ids = ImmutableArray.CreateBuilder<string>();
        if (frame.TryGetProperty("user_message_uuids", out var list) && list.ValueKind != JsonValueKind.Null)
            foreach (var id in list.EnumerateArray()) ids.Add(id.Identifier());
        if (frame.Optional("user_message_uuid") is { } single && !ids.Contains(single)) ids.Add(single);
        return ids.ToImmutable();
    }

    void Evidence(string? model = null)
    {
        if (state.Turn is null) throw new JsonException();
        var ran = new Ran("claude", null, model ?? state.Evidence?.Model, null);
        if (state.Evidence != ran)
        {
            reports.Add(ran);
            state = state with { Evidence = ran };
        }
        foreach (var id in inputs) Delivery(id, true);
    }

    void Lifecycle(string uuid, string status)
    {
        if (status is not ("completed" or "cancelled" or "discarded")) throw new JsonException();
        if (state.Offers.ContainsKey(uuid)) state = state with { FinishedOffers = state.FinishedOffers.Add(uuid) };
    }

    void Reconcile()
    {
        foreach (var id in state.FinishedOffers.OrderBy(id => state.Offers[id])) Delivery(id, false);
    }

    void Delivery(string uuid, bool taken)
    {
        if (!state.Offers.TryGetValue(uuid, out var entry)) return;
        reports.Add(taken ? new SayTaken(entry) : new SayNotTaken(entry));
        state = state with { Offers = state.Offers.Remove(uuid), FinishedOffers = state.FinishedOffers.Remove(uuid) };
    }

    void FillWindow(JsonElement context, string used, string capacity)
    {
        var window = context.GetProperty(capacity).GetInt32();
        if (window <= 0) throw new JsonException();
        reports.Add(new Fill(context.Count(used), window));
    }
}

static class Wire
{
    public static string Identifier(this JsonElement value) => value.GetString() is { Length: > 0 } text ? text : throw new JsonException();
    public static string Name(this JsonElement value, string key) => value.GetProperty(key).Identifier();
    public static string Text(this JsonElement value, string key) => value.GetProperty(key).GetString() ?? throw new JsonException();
    public static string? Optional(this JsonElement value, string key) =>
        value.TryGetProperty(key, out var field) && field.ValueKind != JsonValueKind.Null ? field.Identifier() : null;
    public static long Count(this JsonElement value, string key) =>
        value.GetProperty(key).GetInt64() is >= 0 and var count ? count : throw new JsonException();
}
