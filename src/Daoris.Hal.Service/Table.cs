using System.Collections.Concurrent;
using Daoris.Kernel;

namespace Daoris.Hal.Service;

/// <summary>What the Hal service holds by name, a group, a tree, a lease or a watch, each under the principal that opened or started it (`38-hal-service.md`,
/// sections 6 and 8), and each end that reaches them: forgotten where its answer reached no one, swept with its principal, drained when Daoris stops.</summary>
sealed class Table(Seat seat)
{
    readonly ConcurrentDictionary<string, Held> held = new(StringComparer.Ordinal);
    volatile bool stopping;

    sealed record Held(long Owner, IAsyncDisposable Thing);

    /// <summary>The principal the kernel says ended (a row it wrote, of kind `kernel.ended`, carrying `principal`), or none.</summary>
    public static long? EndOf(Stored row) =>
        row.From is null && row.Message.Kind == Kinds.Ended && row.Message.Attrs["principal"] is Value.Number id ? (long)id.V : null;

    public void Hold(string name, long owner, IAsyncDisposable thing) => held[name] = new Held(owner, thing);

    /// <summary>A group or tree by its name: one unknown is NotFound.</summary>
    public T Find<T>(string name) where T : class =>
        held.TryGetValue(name, out var h) && h.Thing is T thing ? thing : throw new KeyNotFoundException($"Hal holds no such thing as '{name}'");

    public void Leave(string name) => held.TryRemove(name, out _);

    public Task Forget(string name) => held.TryRemove(name, out var h) ? Quietly(h.Thing) : Task.CompletedTask;

    /// <summary>An event, Hal's own message, judged and kept by the record (one refused is a row as well); none once Daoris stops.</summary>
    public async Task Say(Message m)
    {
        if (stopping) return;
        try { await seat.SendAsync(m).ConfigureAwait(false); }
        catch (Exception) { }   // the kernel stopped
    }

    /// <summary>A principal ended: what it holds leaves the table as the row is read, and is disposed off the reader, each end told; then the kernel's row
    /// is settled.</summary>
    public async Task Ended(long owner, Func<Task> settle)
    {
        var theirs = Sweep(h => h.Owner == owner);
        await Task.Yield();
        await Task.WhenAll(theirs.Select(Quietly)).ConfigureAwait(false);
        try { await settle().ConfigureAwait(false); }
        catch (Exception) { }   // the kernel stopped
    }

    /// <summary>Daoris stops: everything the table holds, nested groups and trees included, leaves it and is disposed once, and no end is told.</summary>
    public Task Stop()
    {
        stopping = true;
        return Task.WhenAll(Sweep(_ => true).Select(Quietly));
    }

    IAsyncDisposable[] Sweep(Func<Held, bool> which) =>
        [.. held.Where(p => which(p.Value) && held.TryRemove(p.Key, out _)).Select(p => p.Value.Thing)];

    public static async Task Quietly(IAsyncDisposable thing)
    {
        try { await thing.DisposeAsync().ConfigureAwait(false); }
        catch (Exception) { }   // one failed disposal (a group's kill, a lease's or a watch's end) is its own; the rest go on
    }
}
