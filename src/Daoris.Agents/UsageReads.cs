using System.Text.Json.Nodes;
using static Daoris.Agents.Json;

namespace Daoris.Agents;

/// <summary>What one line of a usage probe's output says. Each returns null for a line that is not the answer, an empty list for an
/// answer with no window in it. One rule places every window read, a probe's and Claude's live ones (<see cref="Add"/>).</summary>
internal static class UsageReads
{
    static readonly TimeSpan FiveHours = TimeSpan.FromHours(5), Week = TimeSpan.FromDays(7);
    static readonly long MaxSeconds = DateTimeOffset.MaxValue.ToUnixTimeSeconds();
    static int saidOutOfRange;

    /// <summary>Where a reset that is no time is said, once in this process.</summary>
    internal static Action<string> Log { get; set; } = message => System.Diagnostics.Trace.TraceWarning(message);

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

    public static IReadOnlyList<WindowUse>? Codex(string line, DateTimeOffset now) =>
        Parse(line) is { } message && Number(message["id"]) == 2 ? CodexWindows(message["result"]?["rateLimits"], now) : null;

    /// <summary>The windows a Codex rate-limit snapshot holds (the read's `rateLimits`, and the same shape in `account/rateLimits/updated` during a turn): primary and secondary, named by their length.</summary>
    public static IReadOnlyList<WindowUse> CodexWindows(JsonNode? rateLimits, DateTimeOffset now)
    {
        var windows = new List<WindowUse>();
        foreach (var key in new[] { "primary", "secondary" })
        {
            if (rateLimits?[key] is not JsonObject window || Number(window["usedPercent"]) is not { } percent
                || Number(window["windowDurationMins"]) is not { } minutes || Seconds(window["resetsAt"]) is not { } resets) continue;
            var name = minutes <= FiveHours.TotalMinutes ? "five_hour" : "seven_day";
            Add(windows, name, Math.Clamp(percent / 100, 0, 1), resets.At, TimeSpan.FromMinutes(minutes), now);
        }
        return windows;
    }

    /// <summary>The windows Claude's `usage_update` carries after a model call (`_meta["_claude/rateLimit"].unifiedWindows`: `utilization` a fraction,
    /// `resetsAt` unix seconds), by the same rule; null where it carries none (Codex never does).</summary>
    public static IReadOnlyList<WindowUse>? Live(JsonNode? rateLimit, DateTimeOffset now)
    {
        if (rateLimit?["unifiedWindows"] is not JsonObject body) return null;
        var windows = new List<WindowUse>();
        foreach (var (name, value) in body)
            if (Number(value?["utilization"]) is { } share && Length(name) is { } length && Seconds(value!["resetsAt"]) is { } resets)
                Add(windows, name, Math.Clamp(share, 0, 1), resets.At, length, now);
        return windows;
    }

    readonly record struct Reset(DateTimeOffset? At);

    // A reset in unix seconds (At null where none is given), or null where the number is no time in seconds (a reset in milliseconds, say): that
    // window is left out, said once, and nothing throws.
    static Reset? Seconds(JsonNode? node)
    {
        if (Number(node) is not { } seconds) return new Reset(null);
        if (seconds >= 0 && seconds <= MaxSeconds) return new Reset(DateTimeOffset.FromUnixTimeSeconds((long)seconds));
        if (Interlocked.Exchange(ref saidOutOfRange, 1) == 0) Log($"a usage window's reset {seconds} is no time in unix seconds: the window is left out");
        return null;
    }

    /// <summary>The plan Claude's `get_usage` answer names (`response.response.subscription_type`), or null for any other line.</summary>
    public static string? ClaudePlan(string line) =>
        Parse(line) is { } message && Str(message["type"]) == "control_response" ? Str(message["response"]?["response"]?["subscription_type"]) : null;

    /// <summary>The plan Codex's `account/rateLimits/read` answer names (`result.rateLimits.planType`), or null for any other line.</summary>
    public static string? CodexPlan(string line) => Parse(line) is { } message && Number(message["id"]) == 2 ? Str(message["result"]?["rateLimits"]?["planType"]) : null;

    /// <summary>Who Codex's `account/read` answer (id 3) says is signed in (`result.account.email`; never its credential), none for a null account or an error, or null for any other line.</summary>
    public static Told? CodexWho(string line) =>
        Parse(line) is { } message && Number(message["id"]) == 3 ? new Told(AccountIdentity.Of(null, Str(message["result"]?["account"]?["email"]), null)) : null;

    /// <summary>The one rule for a window read: with no reset and nothing used it is unopened, so it resets a full length from now; with no reset
    /// and some use it cannot be placed and is left out, because unknown is not full (kept, it would count forever).</summary>
    static void Add(List<WindowUse> windows, string name, double share, DateTimeOffset? resets, TimeSpan length, DateTimeOffset now)
    {
        if (resets is null && share > 0) return;
        windows.Add(new WindowUse(name, share, resets ?? now + length));
    }

    static TimeSpan? Length(string name) => name.StartsWith("five_hour", StringComparison.Ordinal) ? FiveHours
        : name.StartsWith("seven_day", StringComparison.Ordinal) ? Week : null;
}
