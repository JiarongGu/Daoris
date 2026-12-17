using System.Text.Json;
using Daoris.Runtime;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Claude;

public sealed partial class Codec
{
    void Rate(JsonElement info)
    {
        var status = info.Name("status");
        if (status is not ("rejected" or "allowed" or "allowed_warning")) throw new JsonException();
        var overage = info.Optional("overageStatus");
        var quota = new Quota(status, info.TryGetProperty("resetsAt", out var time) && time.ValueKind != JsonValueKind.Null
            ? DateTimeOffset.FromUnixTimeSeconds(time.GetInt64()) : null, overage,
            info.TryGetProperty("utilization", out var used) && used.ValueKind != JsonValueKind.Null ? used.GetDouble() : null,
            info.Optional("rateLimitType"), Blocks: status == "rejected" && overage is not ("allowed" or "allowed_warning"));
        reports.Add(quota);
        if (!quota.Blocks)
        {
            if (state.Turn != null) Turn = Turn with { Limited = false };
            return;
        }
        Limit(quota.Resets);
    }

    void Limit(DateTimeOffset? resets)
    {
        if (state.Turn != null) Turn = Turn with { Limited = true };
        reports.Add(new LimitHit(Resets: resets));
    }

    void Finish(JsonElement result, string line)
    {
        if (result.TryGetProperty("queued_turn_count", out _) && result.Count("queued_turn_count") > 0) throw new BrokenLaunch();
        if (stamped) Evidence();
        var subtype = result.Name("subtype");
        var failed = result.GetProperty("is_error").GetBoolean();
        var reason = result.Optional("terminal_reason");
        var end = subtype is not ("success" or "error_max_turns" or "error_during_execution" or "error_max_budget_usd" or "error_max_structured_output_retries")
            ? Unknown(subtype) : reason switch
        {
            "aborted_streaming" or "aborted_tools" => new TurnEnded(Turn.Number, "interrupted"),
            "prompt_too_long" => new TurnEnded(Turn.Number, "overflow"),
            "blocking_limit" or "five_hour_line_reached" => new TurnEnded(Turn.Number, "limited"),
            "api_error" or null when Turn.Limited && failed && result.TryGetProperty("api_error_status", out var code)
                && code.ValueKind != JsonValueKind.Null && code.GetInt32() == 429 => new TurnEnded(Turn.Number, "limited"),
            null or "completed" when !failed && subtype == "success" => new TurnEnded(Turn.Number, "yielded"),
            null or "completed" or "max_turns" or "tool_deferred" or "hook_stopped" or "stop_hook_prevented" or "background_requested"
                or "rapid_refill_breaker" or "image_error" or "model_error" or "api_error" or "malformed_tool_use_exhausted"
                or "budget_exhausted" or "structured_output_retry_exhausted" or "tool_deferred_unavailable" or "turn_setup_failed"
                => TurnEnded.ProviderFailure(Turn.Number, Detail(result, reason ?? subtype)),
            _ => Unknown(reason)
        };

        // The provider's total can span turns. Preserve its precision and unit even without tokens.
        var cost = result.TryGetProperty("total_cost_usd", out var amount) && amount.ValueKind == JsonValueKind.Number
            ? new ReportedCost(amount.GetRawText(), "USD") : null;
        Usage? reading = null;
        if (result.TryGetProperty("usage", out var usage))
        {
            if (usage.ReadCount("input_tokens") is { } input && usage.ReadCount("output_tokens") is { } output)
                reading = new(Turn.Number, input, output);
            else if (reports is not [.., Malformed]) reports.Add(new Malformed(line));
        }
        if (cost is not null || reading is not null)
            reports.Add((reading ?? new Usage(Turn.Number, null, null)) with { Cost = cost });
        if (end.Reason == "limited" && !Turn.Limited) reports.Add(new LimitHit());
        ReportOpenUses();
        Release();
        reports.Add(end);
        state = state with { Turn = null, LastResult = result.Optional("uuid") is null ? null : result };

        TurnEnded Unknown(string value)
        {
            reports.Add(new Malformed(line));
            return TurnEnded.ProviderFailure(Turn.Number, value);
        }
    }

    void ReportOpenUses()
    {
        if (state.Turn is { } turn)
            foreach (var (id, use) in turn.Open.OrderBy(pair => pair.Value.Order)) ReportUnasked(id, use);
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
