using System.Text;
using Daoris.Hal.Protocol;

namespace Daoris.Runtime;

public sealed partial class RuntimeService
{
    /// <summary>The folder under Daoris's home for large results, named by session and intent or denied publication sequence.</summary>
    public const string Results = "results";

    /// <summary>A fact as it is written: an act's result longer than the policy holds whole kept whole in a file through the runtime's lease, its entry
    /// holding its head and the path or the reason the write failed. Other facts pass through unchanged.</summary>
    async Task<SessionFact> Kept(SessionFact fact)
    {
        if (fact is not SessionFact.ActEnded { Result: var result } ended || result.Text.Length <= policy.Whole) return fact;
        var path = $"{ended.Session}/{Table()[ended.Session].Open.GetValueOrDefault(ended.Act)?.Seq ?? ended.Re}.txt";
        var head = result.Head(policy.Whole);
        try
        {
            await results.CreateFolderAsync(ended.Session).ConfigureAwait(false);
            await results.WriteWholeAsync(path, Encoding.UTF8.GetBytes(result.Text)).ConfigureAwait(false);
            return ended with { Result = head with { Kept = $"{Results}/{path}" } };
        }
        catch (HalFault fault)
        {
            return ended with { Result = head with { NotKept = fault.Message } };
        }
    }

    async Task DiscardAsync(SessionFact[] facts)
    {
        foreach (var fact in facts)
            if (fact is SessionFact.ActEnded { Result.Kept: { } path })
                await writes.RetryAsync(() => new HalClient(handle).DeleteAsync($"{home}/{path}", writes.Deadline), stop.Token).ConfigureAwait(false);
    }
}
