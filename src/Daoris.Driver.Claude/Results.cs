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
            turn = turn with { Limited = false };
            return;
        }
        Limit(info.TryGetProperty("resetsAt", out var time) && time.ValueKind != JsonValueKind.Null
            ? DateTimeOffset.FromUnixTimeSeconds(time.GetInt64()) : null);
    }

    void Limit(DateTimeOffset? resets)
    {
        turn = turn with { Limited = true };
        Emit(new LimitHit(Resets: resets));
    }

    void Finish(JsonElement result)
    {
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
            "api_error" or null when turn.Limited && failed && result.TryGetProperty("api_error_status", out var code)
                && code.ValueKind != JsonValueKind.Null && code.GetInt32() == 429 => new TurnEnded("limited"),
            null or "completed" when !failed && subtype == "success" => new TurnEnded("yielded"),
            null or "completed" or "max_turns" or "tool_deferred" or "hook_stopped" or "stop_hook_prevented" or "background_requested"
                or "rapid_refill_breaker" or "image_error" or "model_error" or "api_error" or "malformed_tool_use_exhausted"
                or "budget_exhausted" or "structured_output_retry_exhausted" or "tool_deferred_unavailable" or "turn_setup_failed"
                => TurnEnded.ProviderFailure(Detail(result, reason ?? subtype)),
            _ => throw new JsonException()
        };

        if (!inputs.IsEmpty) Evidence();
        Reconcile();
        if (result.TryGetProperty("usage", out var usage))
            Emit(new Usage(usage.Count("input_tokens"), usage.Count("output_tokens")));
        if (end.Reason == "limited" && !turn.Limited) Emit(new LimitHit());
        CloseUses(turn);
        if (!injected && closesInjected)
        {
            CloseUses(state.Injected!);
            unnumbered.Add(_ => end);
        }
        Emit(end);
        finished = true;
        state = state with { LastResult = result };
    }

    void CloseUses(TurnState owner)
    {
        foreach (var (id, use) in owner.Open.OrderBy(pair => pair.Value.Order))
        {
            ReportUnasked(owner, id, use);
            Release(owner, use.PermissionId, id);
            Release(owner, use.CallId, id);
        }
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
