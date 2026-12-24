using System.Text.Json.Serialization;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

/// <summary>Who a size comes from. A maker's own count and Daoris's estimate are never told as one: an act has its result counted by its maker and its
/// input estimated.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SizeSource>))]
public enum SizeSource
{
    [JsonStringEnumMemberName("estimate")] Estimate,
    [JsonStringEnumMemberName("provider")] Provider,
    [JsonStringEnumMemberName("provider and estimate")] Both,
}

/// <summary>How full a conversation was held to be: what its entries come to by Daoris's estimate, what the next input adds, the line it was held to,
/// and the maker's own count, where one stands. Neither number replaces the other. The larger of them decides.</summary>
public sealed record Pressure(long Fill, long Next, long Threshold, long? Live)
{
    internal long Full => Math.Max(Fill, Live ?? 0);

    /// <summary>With its next input it is past the line.</summary>
    internal bool Over => Full > Threshold - Next;
}

/// <summary>Consecutive entry numbers, inclusive. Spans follow delivery order, so a later span can have earlier numbers.</summary>
public readonly record struct EntrySpan(int First, int Last, int? Replacement = null)
{
    public IEnumerable<int> Numbers() => Enumerable.Range(First, Last - First + 1);
}

public static class MakerCount
{
    /// <summary>What the maker counted in the window, none where it told only the window's size. One that names only the parts has counted at least their
    /// sum. What is loaded on demand is not in there yet.</summary>
    public static long? Held(this Report.Fill fill) => fill.Tokens
        ?? (fill.Categories is { IsDefaultOrEmpty: false } parts && parts.Where(p => !p.Deferred).Sum(p => p.Tokens) is > 0 and var sum ? sum : null);
}
