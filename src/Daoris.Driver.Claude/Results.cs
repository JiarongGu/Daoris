using System.Collections.Immutable;
using System.Text.Json;
using System.Text.RegularExpressions;
using Daoris.Runtime;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Claude;

public sealed partial class Codec
{
    static QuotaPeriod? PeriodOf(string? window)
    {
        if (window is null) return null;
        var parts = window.Split('_', 3);
        var model = parts.Length == 3 ? parts[2] : null;
        return parts switch
        {
            ["five", "hour", ..] => new(300, Model: model),
            ["seven", "day", ..] => new(10080, Model: model),
            _ => null
        };
    }

    void Rate(JsonElement info)
    {
        var status = info.Name("status");
        if (status is not ("rejected" or "allowed" or "allowed_warning")) throw new JsonException();
        var overage = info.Optional("overageStatus");
        var window = info.Optional("rateLimitType");
        var quota = new Quota(status, info.TryGetProperty("resetsAt", out var time) && time.ValueKind != JsonValueKind.Null
            ? DateTimeOffset.FromUnixTimeSeconds(time.GetInt64()) : null, overage,
            info.TryGetProperty("utilization", out var used) && used.ValueKind != JsonValueKind.Null ? used.GetDouble() : null,
            window, Blocks: status == "rejected" && overage is not ("allowed" or "allowed_warning")) { Period = PeriodOf(window) };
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
        int? http = result.TryGetProperty("api_error_status", out var status) && status.ValueKind == JsonValueKind.Number ? status.GetInt32() : null;
        var end = subtype is not ("success" or "error_max_turns" or "error_during_execution" or "error_max_budget_usd" or "error_max_structured_output_retries")
            ? Unknown(subtype) : reason switch
        {
            "aborted_streaming" or "aborted_tools" => new TurnEnded(Turn.Number, "interrupted"),
            // The program stops at blocking_limit before it sends a context too long for the model. No account is spent.
            "prompt_too_long" or "blocking_limit" => new TurnEnded(Turn.Number, "overflow"),
            "five_hour_line_reached" => new TurnEnded(Turn.Number, "limited"),
            "api_error" or null when Turn.Limited && failed && http == 429 => new TurnEnded(Turn.Number, "limited"),
            null or "completed" when !failed && subtype == "success" => new TurnEnded(Turn.Number, "yielded"),
            null or "completed" or "max_turns" or "tool_deferred" or "hook_stopped" or "stop_hook_prevented" or "background_requested"
                or "rapid_refill_breaker" or "image_error" or "model_error" or "api_error" or "malformed_tool_use_exhausted"
                or "budget_exhausted" or "structured_output_retry_exhausted" or "tool_deferred_unavailable" or "turn_setup_failed"
                => TurnEnded.ProviderFailure(Turn.Number, Detail(result, reason ?? subtype),
                    failed && (reason == "api_error" || reason is null && http is not null) ? TurnEnded.OutageOf(http) : null),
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
        var models = result.Field("modelUsage");
        Measure(models);
        var rested = Turn.Filled is { } left && left.Model == Turn.Evidence?.Model
            ? new Rested(left, [Plain(left.Model), .. Entries(models, left.Model).Select(e => Plain(e.Name))]) : null;
        if (rested is not null && state.Itemizes) asks = new(Turn.Number);
        if (end.Reason == "limited" && !Turn.Limited) reports.Add(new LimitHit());
        ReportOpenUses();
        Release();
        reports.Add(end);
        state = state with { Turn = null, Rested = rested, LastResult = result.Optional("uuid") is null ? null : result };

        TurnEnded Unknown(string value)
        {
            reports.Add(new Malformed(line));
            return TurnEnded.ProviderFailure(Turn.Number, value);
        }
    }

    // A reply the program wrote itself counts nothing, and takes no place in the window.
    void Count(string model, JsonElement message)
    {
        if (new Counted(model).With(message.Field("usage")) is { Tokens: > 0 } counted) Turn = Turn with { Counted = counted };
    }

    void Measure(JsonElement models = default)
    {
        if (Turn.Evidence?.Model is not { } model) return;
        if (WindowOf(models, model, state.Main) is { } size)
            state = state with { Windows = state.Windows.SetItem(model, size) };
        if (!state.Windows.TryGetValue(model, out var window)) return;
        var fill = new Fill(Turn.Number, Turn.Counted is { } count && count.Model == model ? count.Tokens : null, window, model);
        if (fill == Turn.Filled) return;
        reports.Add(fill);
        Turn = Turn with { Filled = fill };
    }

    /// <summary>The parts of the context as the program estimates them, beside the count and the window already known. Its own total is an estimate and its
    /// window can be a smaller one it would compact at, so neither replaces those. An answer that comes once the context moved on, is about another model
    /// or has a row nobody can place says nothing.</summary>
    void Itemize(Control.Context asked, JsonElement told)
    {
        if (state.Turn is not null || state.Rested is not { } rested || rested.Fill.Turn != asked.Turn
            || told.Said("model") is not { } model || !rested.Names.Contains(Plain(model))
            || told.Field("categories") is not { ValueKind: JsonValueKind.Array } rows) return;
        var parts = ImmutableArray.CreateBuilder<ContextCategory>();
        foreach (var row in rows.EnumerateArray())
        {
            if (row.Said("name") is not { } name || row.Said("kind") is not ("used" or "deferred" or "free" or "buffer")
                || row.Field("tokens") is not { ValueKind: JsonValueKind.Number } size) return;
            var tokens = (long)Math.Round(size.GetDouble());
            if (tokens > 0 && row.Said("kind") is "used" or "deferred") parts.Add(new(name, tokens, row.Said("id"), row.Said("kind") == "deferred"));
        }
        if (parts.Count > 0) reports.Add(rested.Fill with { Categories = parts.ToImmutable() });
    }

    /// <summary>The window of the model that replied. The totals also hold helpers and side calls, and one model can stand there twice, with and without
    /// its larger window. The entry the main conversation names then decides. Without it, entries that disagree tell nothing.</summary>
    static int? WindowOf(JsonElement models, string model, string? main)
    {
        var own = Entries(models, model).Select(e => (e.Name, Size: e.Value.ReadCount("contextWindow"))).Where(e => e.Size is > 0 and <= int.MaxValue).ToArray();
        var named = own.Where(e => e.Name == main).ToArray();
        return (named.Length > 0 ? named : own).Select(e => e.Size).Distinct().ToArray() is [{ } size] ? (int)size : null;
    }

    static IEnumerable<JsonProperty> Entries(JsonElement models, string model) => models.ValueKind != JsonValueKind.Object ? [] : models.EnumerateObject()
        .Where(e => Plain(e.Name) == Plain(model) || e.Value.Said("canonicalModel") is { } name && Plain(name) == Plain(model));

    // A reply gives neither the mark of the larger window nor, for every model, the date in the name it was asked under.
    internal static string Plain(string model) => Suffix().Replace(model, "");

    [GeneratedRegex(@"(-\d{8})?(\[\w+\])?$")]
    private static partial Regex Suffix();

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
