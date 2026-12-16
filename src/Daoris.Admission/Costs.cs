using System.Text.Json;
using Daoris.Hal.Protocol;

namespace Daoris.Admission;

sealed class Costs(string folder) : IDisposable
{
    const string File = "costs.json";
    Dictionary<string, Cost[]> history = [];
    ILease? home;
    public void Dispose() => home?.Dispose();

    public async Task OpenAsync(HalClient hal, DateTimeOffset deadline, CancellationToken until)
    {
        if (home is not null) return;
        var opened = await hal.OpenLeaseAsync(folder, deadline, write: true, cancel: until).ConfigureAwait(false);
        home = opened.Value ?? throw new InvalidOperationException($"admission lease refused: {opened.Reason}");
        var bytes = await home.ReadAsync(File, until).ConfigureAwait(false);
        if (bytes is not null) history = JsonSerializer.Deserialize<Dictionary<string, Cost[]>>(bytes)!;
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
        await home!.CreateFolderAsync().ConfigureAwait(false);
        await home.WriteWholeAsync(File, JsonSerializer.SerializeToUtf8Bytes(history), until).ConfigureAwait(false);
    }
}
