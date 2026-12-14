using System.Text.Json;
using Daoris.Runtime;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Claude;

public sealed partial class Codec
{
    void Rate(JsonElement info)
    {
        var rejected = info.Name("status") switch
        {
            "rejected" => true,
            "allowed" or "allowed_warning" => false,
            _ => throw new JsonException()
        };
        if (!rejected || info.Optional("overageStatus") is "allowed" or "allowed_warning")
        {
            state = state with { Limited = false };
            return;
        }
        Limit(info.TryGetProperty("resetsAt", out var time) && time.ValueKind != JsonValueKind.Null
            ? DateTimeOffset.FromUnixTimeSeconds(time.GetInt64()) : null);
    }

    void Limit(DateTimeOffset? resets)
    {
        state = state with { Limited = true };
        reports.Add(new LimitHit(Resets: resets));
    }

    void Finish(JsonElement result)
    {
        if (state.Turn is null) throw new JsonException();
        var subtype = result.Name("subtype");
        var failed = result.GetProperty("is_error").GetBoolean();
        if (subtype is not ("success" or "error_max_turns" or "error_during_execution" or "error_max_budget_usd" or "error_max_structured_output_retries"))
            throw new JsonException();

        var reason = result.Optional("terminal_reason");
        var end = reason switch
        {
            "aborted_streaming" or "aborted_tools" => new TurnEnded("interrupted"),
            "prompt_too_long" => new TurnEnded("overflow"),
            "blocking_limit" => new TurnEnded("limited"),
            "api_error" or null when state.Limited && failed && result.TryGetProperty("api_error_status", out var code)
                && code.ValueKind != JsonValueKind.Null && code.GetInt32() == 429 => new TurnEnded("limited"),
            null or "completed" when !failed && subtype == "success" => new TurnEnded("yielded"),
            null or "completed" or "max_turns" or "tool_deferred" or "hook_stopped" or "stop_hook_prevented" or "background_requested"
                or "rapid_refill_breaker" or "image_error" or "model_error" or "api_error" or "malformed_tool_use_exhausted"
                or "budget_exhausted" or "structured_output_retry_exhausted" or "tool_deferred_unavailable" or "turn_setup_failed"
                => TurnEnded.ProviderFailure(Detail(result, reason ?? subtype)),
            _ => throw new JsonException()
        };

        if (end.Reason == "yielded" && (result.Optional("user_message_uuid") != null ||
            result.TryGetProperty("user_message_uuids", out var ids) && ids.GetArrayLength() > 0)) Evidence(result);
        if (result.TryGetProperty("usage", out var usage))
            reports.Add(new Usage(usage.Count("input_tokens"), usage.Count("output_tokens")));
        if (end.Reason == "limited" && !state.Limited) reports.Add(new LimitHit());
        foreach (var (id, use) in state.Open.OrderBy(pair => pair.Value.Order))
        {
            ReportUnasked(id, use);
            Release(use.PermissionId, id);
            Release(use.CallId, id);
        }
        reports.Add(end);
        state = state with
        {
            Turn = null, Evidence = null, Limited = false, Open = state.Open.Clear(), Completed = []
        };
    }

    static string Detail(JsonElement result, string fallback)
    {
        if (result.TryGetProperty("errors", out var errors))
        {
            var detail = string.Join("\n", errors.EnumerateArray().Select(e => e.GetString()));
            if (detail.Length != 0) return detail;
        }
        return result.TryGetProperty("result", out var text) && text.GetString() is { Length: > 0 } why ? why : fallback;
    }
}
