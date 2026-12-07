using System.Globalization;
using System.Text.Json.Nodes;
using static Daoris.Drivers.Json;

namespace Daoris.Drivers;

/// <summary>What a usage probe's answer says. A line from outside the answer returns null. The probes and live updates share the rule for placing windows.</summary>
internal static class UsageReads
{
    internal const string ClaudeModelGroup = "models";
    static readonly (string Key, TimeSpan Length)[] ClaudePeriods = [("five_hour", WindowUse.FiveHours), ("seven_day", WindowUse.Week)];
    static readonly long MaxSeconds = DateTimeOffset.MaxValue.ToUnixTimeSeconds();
    static int saidOutOfRange;

    /// <summary>Where a reset that is no time is said, once in this process.</summary>
    internal static Action<string> Log { get; set; } = message => System.Diagnostics.Trace.TraceWarning(message);

    public static Used? Claude(string line, DateTimeOffset now)
    {
        if (Parse(line) is not { } message || Str(message["type"]) != "control_response") return null;
        // The windows are `response.response.rate_limits` (recorded 2026-12-01); the rest of the answer is behaviours and costs.
        var answer = (message["response"] as JsonObject)?["response"] as JsonObject;
        var body = answer?["rate_limits"] as JsonObject;
        return new Used(now, body is null ? [] : ClaudeWindows(body, now, live: false), UsageSource.Cli,
            Str(answer?["subscription_type"]), ClaudeBalance(body?["extra_usage"] as JsonObject));
    }

    public static Used? Codex(string line, DateTimeOffset now)
    {
        if (Parse(line) is not { } message || Number(message["id"]) != 2) return null;
        var limits = (message["result"] as JsonObject)?["rateLimits"] as JsonObject;
        return new Used(now, CodexWindows(limits, now), UsageSource.AppServer, Str(limits?["planType"]), CodexBalance(limits?["credits"] as JsonObject), SpendCapped: CodexSpendCapped(limits));
    }

    /// <summary>Whether a Codex rate-limit snapshot says the workspace's spend cap is reached: `spendControlReached`, or an `individualLimit` with nothing remaining.</summary>
    public static bool CodexSpendCapped(JsonNode? rateLimits) =>
        rateLimits is JsonObject limits && (limits["spendControlReached"] is JsonValue flag && flag.TryGetValue<bool>(out var reached) && reached
            || (limits["individualLimit"] as JsonObject)?["remainingPercent"] is { } left && Number(left) == 0);

    /// <summary>The windows a Codex rate-limit snapshot holds (the read's `rateLimits`, and the same shape in `account/rateLimits/updated` during a turn): primary and secondary.</summary>
    public static IReadOnlyList<WindowUse> CodexWindows(JsonNode? rateLimits, DateTimeOffset now)
    {
        var windows = new List<WindowUse>();
        foreach (var key in new[] { "primary", "secondary" })
        {
            if (rateLimits is not JsonObject limits || limits[key] is not JsonObject window || Number(window["usedPercent"]) is not { } percent
                || Number(window["windowDurationMins"]) is not { } minutes || !double.IsFinite(minutes)
                || minutes <= 0 || minutes >= TimeSpan.MaxValue.TotalMinutes || Seconds(window["resetsAt"]) is not { } resets) continue;
            Add(windows, percent / 100, resets.At, TimeSpan.FromMinutes(minutes), now);
        }
        return windows;
    }

    /// <summary>The windows Claude's `usage_update` carries after a model call (`_meta["_claude/rateLimit"].unifiedWindows`: `utilization` a fraction,
    /// `resetsAt` unix seconds), by the same rule; null where it carries none (Codex never does).</summary>
    public static IReadOnlyList<WindowUse>? Live(JsonNode? rateLimit, DateTimeOffset now) =>
        (rateLimit as JsonObject)?["unifiedWindows"] is JsonObject body ? ClaudeWindows(body, now, live: true) : null;

    static IReadOnlyList<WindowUse> ClaudeWindows(JsonObject body, DateTimeOffset now, bool live)
    {
        var windows = new List<WindowUse>();
        foreach (var (name, value) in body)
        {
            if (value is not JsonObject window || Number(window["utilization"]) is not { } used) continue;
            var share = live ? used : used / 100;
            if (!live && name == "extra_usage")
                windows.Add(new WindowUse(null, share, null, Extra: true));
            else if (ClaudePeriod(name) is { } period && (live ? Seconds(window["resetsAt"]) : new Reset(Time(window["resets_at"]))) is { } reset)
                Add(windows, share, reset.At, period.Length, now, period.Bucket);
        }
        return windows;
    }

    static (TimeSpan Length, UsageBucket? Bucket)? ClaudePeriod(string name)
    {
        foreach (var (key, length) in ClaudePeriods)
        {
            if (name == key) return (length, null);
            if (name.Length > key.Length + 1 && name.StartsWith(key + "_", StringComparison.Ordinal))
                return (length, new UsageBucket(name[(key.Length + 1)..], ClaudeModelGroup));
        }
        return null;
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

    /// <summary>Who Codex's `account/read` answer (id 3) says is signed in (`result.account.email`; never its credential), none for a null account or an error, or null for any other line.</summary>
    public static Told? CodexWho(string line) =>
        Parse(line) is { } message && Number(message["id"]) == 3 ? new Told(AccountIdentity.Of(null, Str(message["result"]?["account"]?["email"]), null)) : null;

    /// <summary>The one rule for a window read: with no reset and nothing used it is unopened, so it resets a full length from now; with no reset
    /// and some use it cannot be placed and is left out, because unknown is not full (kept, it would count forever).</summary>
    static void Add(List<WindowUse> windows, double share, DateTimeOffset? resets, TimeSpan length, DateTimeOffset now, UsageBucket? bucket = null)
    {
        if (resets is null && share > 0) return;
        if (resets is null && length <= DateTimeOffset.MaxValue - now) resets = now.ToUniversalTime() + length;
        windows.Add(new WindowUse(length, share, resets, Bucket: bucket));
    }

    // Claude reports minor currency units. XXX denotes that no currency was given. Only a spend limit is a balance worth showing: the share already stands in the extra window.
    static CurrencyBalance? ClaudeBalance(JsonObject? extra)
    {
        if (extra is null || Str(extra["currency"]) is not { Length: 3 } currency || currency == "XXX" || !currency.All(char.IsAsciiLetterUpper)
            || Number(extra["decimal_places"]) is not { } places || places is < 0 or > 28 || places != Math.Truncate(places)) return null;
        decimal scale = 1;
        for (var i = 0; i < places; i++) scale *= 10;
        var spent = Amount(extra["used_credits"]) / scale;
        var limit = Amount(extra["monthly_limit"]) / scale;
        return limit is null or 0 ? null : new(currency, null, spent, limit);
    }

    // A zero or absent balance says nothing (Codex reports zero credits on most accounts).
    static CreditBalance? CodexBalance(JsonObject? credits)
    {
        if (credits is null) return null;
        var unlimited = credits["unlimited"] is JsonValue flag && flag.TryGetValue<bool>(out var value) && value;
        var balance = Amount(credits["balance"]);
        return balance is null or 0 && !unlimited ? null : new(balance, unlimited);
    }

    static decimal? Amount(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<decimal>(out var amount) ? amount
            : decimal.TryParse(Str(node), NumberStyles.Float, CultureInfo.InvariantCulture, out amount) ? amount : null;
}
