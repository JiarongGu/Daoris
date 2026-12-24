using System.Text.Json;
using Daoris.Runtime;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Codex;

public sealed partial class Codec
{
    static Counts ReadCounts(JsonElement data) => new(data.GetProperty("inputTokens").GetInt64(), data.GetProperty("cachedInputTokens").GetInt64(),
        data.GetProperty("outputTokens").GetInt64(), data.GetProperty("reasoningOutputTokens").GetInt64(), data.GetProperty("totalTokens").GetInt64());

    static bool Consistent(Counts c) => c.Cached >= 0 && c.Cached <= c.Input && c.Reasoning >= 0 && c.Reasoning <= c.Output
        && c.Total >= 0 && c.Total - c.Input == c.Output;

    static bool Advances(Counts? prior, Counts next) => Consistent(next) && (prior == null || next.Input >= prior.Input && next.Output >= prior.Output
        && next.Cached >= prior.Cached && next.Cached - prior.Cached <= next.Input - prior.Input
        && next.Reasoning >= prior.Reasoning && next.Reasoning - prior.Reasoning <= next.Output - prior.Output);

    void Snapshot(JsonElement parameters, string line, bool replay = false)
    {
        try
        {
            var usage = parameters.GetProperty("tokenUsage");
            if (replay)
            {
                var total = ReadCounts(usage.GetProperty("total"));
                if (!Advances(state.Total, total)) throw new JsonException();
                if (state.Turn?.Latest is { } live && !Advances(total, live))
                    Current = Current with { BadCounts = Current.BadCounts ?? line };
                state = state with { Total = total };
            }
            else ReadSnapshot(usage, line);
        }
        catch (Exception e) when (InvalidData(e))
        {
            // The old total no longer describes the boundary, even if an earlier snapshot was sound.
            state = state with { Total = null, ReplayTurns = null };
            if (!replay) Current = Current with { Latest = null };
            reports.Add(new Malformed(line));
        }
    }

    void ReadSnapshot(JsonElement usage, string line)
    {
        var last = ReadCounts(usage.GetProperty("last"));
        var measured = Consistent(last);
        int? window = usage.Has("modelContextWindow") ? usage.GetProperty("modelContextWindow").GetInt32() : null;
        if (window <= 0 || window != null && last.Total < 0) throw new JsonException();
        if (measured) Filled(last, window);
        // Overflow can overwrite even an earlier good snapshot. Only the end tells us whether to charge or diagnose.
        var total = ReadCounts(usage.GetProperty("total"));
        var sound = Advances(Current.Latest ?? state.Total, total);
        // After compacting, Codex gives its own estimate of what is left, as a total without parts. An overflow writes the same shape, and over the thread's total too.
        var left = sound && !measured && last == new Counts(0, 0, 0, 0, last.Total);
        if (left) Filled(last, window);
        Current = Current with { Latest = total, BadCounts = Current.BadCounts ?? (sound && (measured || left) ? null : line) };
    }

    // Every request reads at least the instructions, so zero measures nothing.
    void Filled(Counts last, int? window)
    {
        if (window is { } size && last.Total > 0 && (state.Model ?? state.LastModel) is { } model) reports.Add(new Fill(Current.Number, last.Total, size, model));
    }

    void Account(bool overflow)
    {
        if (Current.Latest is not { } total)
        {
            if (Current.Confirmed) state = state with { Total = null };
            return;
        }
        if (!overflow)
        {
            if (Current.BadCounts is { } raw) reports.Add(new Malformed(raw));
            else if (state.Total is { } prior)
                reports.Add(new Usage(Current.Number, total.Input - prior.Input - (total.Cached - prior.Cached), total.Output - prior.Output));
        }
        state = state with { Total = Current.BadCounts == null ? total : null };
    }

    void Quotas(JsonElement p)
    {
        foreach (var (id, name, quota) in ReadLimits(p))
        {
            // Rolling updates are sparse. A missing secondary tells us nothing about its recovery.
            state = state with { Limits = state.Limits.SetItem((id, name), quota) };
            reports.Add(quota);
        }
    }

    internal static IEnumerable<(string, string, Quota)> ReadLimits(JsonElement p)
    {
        var buckets = p.Field("rateLimitsByLimitId");
        if (buckets.ValueKind == JsonValueKind.Object && buckets.GetPropertyCount() > 0)
        {
            // rateLimits mirrors one of these buckets.
            return buckets.EnumerateObject().SelectMany(bucket => Bucket(bucket.Value, bucket.Name));
        }
        else
        {
            var snapshot = p.GetProperty("rateLimits");
            return Bucket(snapshot, snapshot.Optional("limitId") ?? "codex");
        }
    }

    static IEnumerable<(string, string, Quota)> Bucket(JsonElement snapshot, string id)
    {
        foreach (var name in new[] { "primary", "secondary" })
        {
            if (!snapshot.Has(name)) continue;
            var window = snapshot.GetProperty(name);
            var percent = window.GetProperty("usedPercent").GetInt32();
            if (percent < 0) throw new JsonException();
            long? minutes = window.Has("windowDurationMins") ? window.GetProperty("windowDurationMins").GetInt64() : null;
            var duration = minutes is null ? name : $"{minutes}m";
            var blocks = percent >= 100;
            var quota = new Quota(blocks ? "rejected" : "allowed",
                window.Has("resetsAt") ? DateTimeOffset.FromUnixTimeSeconds(window.GetProperty("resetsAt").GetInt64()) : null,
                Utilization: percent / 100d, Window: $"{id}/{duration}", Blocks: blocks)
            {
                Period = minutes is > 0 ? new(minutes.Value, Allowance: id) : null
            };
            yield return (id, name, quota);
        }
    }

    DateTimeOffset? Reset()
    {
        var spent = state.Limits.Values.Where(q => q.Blocks).ToArray();
        return spent.Any(q => q.Resets is null) ? null : spent.Max(q => q.Resets);
    }
}
