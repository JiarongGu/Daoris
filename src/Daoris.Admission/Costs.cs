using System.Text.Json;
using Daoris.Hal.Protocol;

namespace Daoris.Admission;

sealed class Costs(ILease home, Dictionary<string, Cost[]> history) : IDisposable
{
    const string File = "costs.json";
    public void Dispose() => home.Dispose();

    public static async Task<Costs> OpenAsync(ILease home, CancellationToken until)
    {
        try
        {
            var bytes = await home.ReadAsync(File, until).ConfigureAwait(false);
            return new(home, bytes is null ? [] : JsonSerializer.Deserialize<Dictionary<string, Cost[]>>(bytes)!);
        }
        catch
        {
            home.Dispose();
            throw;
        }
    }

    public Cost Estimate(Demand ask)
    {
        if (!history.TryGetValue(ask.History, out var recent))
            return ask.Estimate ?? (ask.Kind == Demand.SessionKind ? new(512L << 20, 0.5) : new(1L << 30, 1));
        return new((long)Math.Ceiling(recent.Max(c => c.Memory) * 1.1m), recent.Max(c => c.Processors) * 1.1);
    }

    public async Task LearnAsync(Ticket ticket, CancellationToken until)
    {
        if (ticket.Sample is not { } sample) return;
        var key = ticket.Ask.History;
        history[key] = [.. (history.GetValueOrDefault(key) ?? []).TakeLast(2), sample];
        await home.CreateFolderAsync().ConfigureAwait(false);
        await home.WriteWholeAsync(File, JsonSerializer.SerializeToUtf8Bytes(history), until).ConfigureAwait(false);
    }
}
