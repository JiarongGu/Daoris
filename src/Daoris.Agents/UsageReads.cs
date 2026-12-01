using System.Text.Json.Nodes;
using static Daoris.Agents.Json;

namespace Daoris.Agents;

/// <summary>What one line of a usage probe's output says. Each returns null for a line that is not the answer, an empty list for an
/// answer with no window in it. A window with no reset and nothing used is unopened, so it resets a full length from now; one with no
/// reset and some use cannot be placed and is left out, because unknown is not full.</summary>
internal static class UsageReads
{
    static readonly TimeSpan FiveHours = TimeSpan.FromHours(5), Week = TimeSpan.FromDays(7);

    public static IReadOnlyList<WindowUse>? Claude(string line, DateTimeOffset now)
    {
        if (Parse(line) is not { } message || message["type"]?.GetValue<string>() != "control_response") return null;
        // The windows are `response.response.rate_limits` (recorded 2026-12-01); the rest of the answer is behaviours and costs.
        if (message["response"]?["response"]?["rate_limits"] is not JsonObject body) return [];
        var windows = new List<WindowUse>();
        foreach (var (name, value) in body)
        {
            if (value is not JsonObject window || Number(window["utilization"]) is not { } percent) continue;
            var share = Math.Clamp(percent / 100, 0, 1);
            if (name == "extra_usage") windows.Add(new WindowUse("extra", share, null));
            else if (Length(name) is { } length) Add(windows, name, share, Time(window["resets_at"]), length, now);
        }
        return windows;
    }

    public static IReadOnlyList<WindowUse>? Codex(string line, DateTimeOffset now)
    {
        if (Parse(line) is not { } message || Number(message["id"]) != 2) return null;
        var windows = new List<WindowUse>();
        foreach (var key in new[] { "primary", "secondary" })
        {
            if (message["result"]?["rateLimits"]?[key] is not JsonObject window || Number(window["usedPercent"]) is not { } percent
                || Number(window["windowDurationMins"]) is not { } minutes) continue;
            var resets = Number(window["resetsAt"]) is { } seconds ? DateTimeOffset.FromUnixTimeSeconds((long)seconds) : (DateTimeOffset?)null;
            var name = minutes <= FiveHours.TotalMinutes ? "five_hour" : "seven_day";
            Add(windows, name, Math.Clamp(percent / 100, 0, 1), resets, TimeSpan.FromMinutes(minutes), now);
        }
        return windows;
    }

    /// <summary>The plan Claude's `get_usage` answer names (`response.response.subscription_type`), or null for any other line.</summary>
    public static string? ClaudePlan(string line) =>
        Parse(line) is { } message && Str(message["type"]) == "control_response" ? Str(message["response"]?["response"]?["subscription_type"]) : null;

    /// <summary>The plan Codex's `account/rateLimits/read` answer names (`result.rateLimits.planType`), or null for any other line.</summary>
    public static string? CodexPlan(string line) => Parse(line) is { } message && Number(message["id"]) == 2 ? Str(message["result"]?["rateLimits"]?["planType"]) : null;

    static void Add(List<WindowUse> windows, string name, double share, DateTimeOffset? resets, TimeSpan length, DateTimeOffset now)
    {
        if (resets is null && share > 0) return;
        windows.Add(new WindowUse(name, share, resets ?? now + length));
    }

    static TimeSpan? Length(string name) => name.StartsWith("five_hour", StringComparison.Ordinal) ? FiveHours
        : name.StartsWith("seven_day", StringComparison.Ordinal) ? Week : null;
}
