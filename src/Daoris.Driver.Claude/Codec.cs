using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Runtime;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Claude;

/// <summary>One decoder per line. Publish its state and reports together only after the last block decodes.</summary>
public sealed partial class Codec
{
    sealed class BrokenLaunch(string reason = "broken launch") : Exception(reason);

    Protocol state;
    readonly ImmutableArray<Report>.Builder reports = ImmutableArray.CreateBuilder<Report>();
    string? controlError;
    string? initialized;
    Applied? applied;
    Levelled? levelled;
    Served? served;
    Request? incoming;
    Control.Context? asks;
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
        catch (BrokenLaunch e)
        {
            return new(state with { Ended = true }, [new Malformed(line), new RunEnded(e.Message)]);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException or ArgumentOutOfRangeException)
        {
            var refusal = codec.incoming is { } request ? request with { MustRefuse = true, ToolUseId = null } : null;
            if (refusal != null)
                state = state with { Pending = state.Pending.Add(refusal.Id, refusal) };
            return new(state, [new Malformed(line)], Request: refusal);
        }
    }

    Reading Envelope(string line)
    {
        var frame = JsonElement.Parse(line);
        var type = frame.Name("type");
        // A kind this codec does not know is recorded and changes nothing, whatever session it names.
        if (type is not ("control_request" or "system" or "stream_event" or "assistant" or "user" or "result" or "rate_limit_event"
            or "command_lifecycle" or "tool_progress" or "control_cancel_request" or "control_response" or "conversation_reset")) throw new JsonException();
        if (type == "control_request") Request(frame);
        var parent = frame.Optional("parent_tool_use_id");
        if (frame.Optional("session_id") is { } session && session != state.SessionId) throw new BrokenLaunch();

        if (type == "result" && state.LastResult is { } last && frame.Optional("uuid") == last.Name("uuid"))
            return JsonElement.DeepEquals(last, frame) ? new(state, []) : throw new BrokenLaunch();
        // Claude answers so in place of the handshake. The transcript can be there and hold no conversation yet.
        if (type == "result" && state.Turn is null && state.Resumes && frame.Said("startup_failure_reason") is "resume_target_not_found" and var missing)
            return new(state, []) { Refusal = Detail(frame, missing) };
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
            case "control_request" or "command_lifecycle" or "tool_progress": break;
            case "control_cancel_request": state = state with { Pending = state.Pending.Remove(frame.Name("request_id")) }; break;
            case "control_response": Response(frame.GetProperty("response")); break;
            case "conversation_reset": throw new BrokenLaunch();
            default: throw new JsonException();
        }
        return new(state, reports.ToImmutable(), controlError, incoming, initialized) { Applied = applied, Levelled = levelled, Served = served, Asks = asks };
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

    // An earlier program holds messages and interrupts back until it has told what fills its window. Every one since also knows how to tell it in
    // summary and marks what each row is.
    static readonly Version Unqueued = new(2, 1, 304);

    void SystemMessage(JsonElement frame, string? parent)
    {
        switch (frame.Name("subtype"))
        {
            case "init" when parent is null:
                if (state.Turn is null) throw new BrokenLaunch();
                frame.Name("session_id");
                state = state with
                {
                    Main = frame.Said("model"), Itemizes = Version.TryParse(frame.Said("claude_code_version"), out var program) && program >= Unqueued,
                };
                var tools = frame.GetProperty("tools").EnumerateArray().Select(t => t.Identifier()).ToArray();
                if (tools.Any(StartsTurn)) throw new BrokenLaunch();
                if (tools.Any(name => name.StartsWith(DoorPrefix, StringComparison.Ordinal) && Known(name) is null)
                    || state.Names.Keys.Any(door => !tools.Contains(DoorPrefix + door))) throw new JsonException();
                break;
            case "status" when parent is null && frame.Optional("status") == "requesting":
                break;
            case "compact_boundary":
                if (parent is not null) return;
                reports.Add(new ProviderCompacted());
                state = state with { Rested = null };
                if (state.Turn is { } shortened) Turn = shortened with { Counted = null };
                return;
            case "session_state_changed":
            case "mirror_error" or "status" or "task_started" or "task_progress" or "task_notification" or "task_updated" or "api_retry":
            case "commands_changed" or "thinking_tokens" or "vcs_state_changed":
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
                if (parent is not null) break;
                model = part.GetProperty("message").Name("model");
                Turn = Turn with { Counted = null };
                Count(model, part.GetProperty("message"));
                break;
            case "message_delta":
                if (parent is null && Turn.Counted is { } counted) Turn = Turn with { Counted = counted.With(part.Field("usage")) };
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
            case "content_block_start":
                if (state.ReadOnly && part.TryGetProperty("content_block", out var block) &&
                    block.Name("type") is "tool_use" or "server_tool_use") CheckTool(block.Name("name"));
                break;
            case "ping" or "content_block_stop" or "message_stop": break;
            default: throw new JsonException();
        }
        if (parent != null) return;
        if (stamped || model != null || text != null) Evidence(model);
        // The last count of a request comes with its end. Before that, what it wrote is not known.
        if (part.Name("type") == "message_delta") Measure();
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
            Count(model, message);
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
                    CheckTool(block.Name("name"));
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
        model ??= Turn.Evidence?.Model;
        // No reply names an effort. The settings did, for the model they name.
        var effort = model is not null && state.InForce is { Model: { } set } now && Plain(set) == Plain(model) ? now.Effort : null;
        var ran = new Ran(Turn.Number, "claude", null, model, effort);
        if (Turn.Evidence != ran)
        {
            reports.Add(ran);
            Turn = Turn with { Evidence = ran };
        }
    }
}
