using System.Collections.Concurrent;
using Daoris.Kernel;

namespace Daoris.Hal.Service;

/// <summary>What the Hal service holds by name, a group, a tree, a lease or a watch, each under the consumer that opened or started it (`38-hal-service.md`,
/// sections 6 and 8), and each end that reaches them: forgotten where its answer reached no one, swept with its consumer, drained when Daoris stops.</summary>
sealed class Table(Handle handle)
{
    readonly ConcurrentDictionary<string, Held> held = new(StringComparer.Ordinal);
    volatile bool stopping;

    sealed record Held(long Holder, IAsyncDisposable Thing)
    {
        public volatile bool Rejected;
    }

    public void Hold(string name, long holder, IAsyncDisposable thing) => held[name] = new Held(holder, thing);

    /// <summary>A group or tree by its name: one unknown is NotFound.</summary>
    public T Find<T>(string name) where T : class =>
        held.TryGetValue(name, out var h) && h.Thing is T thing ? thing : throw new KeyNotFoundException($"Hal holds no such thing as '{name}'");

    public void Leave(string name) => held.TryRemove(name, out _);

    public Task Forget(string name) => held.TryRemove(name, out var h) ? Quietly(h.Thing) : Task.CompletedTask;

    // The reply is rejected. Register cleanup before the next act, without holding up the group's own kill.
    public void RejectTree(string name)
    {
        if (!held.TryGetValue(name, out var h)) return;
        h.Rejected = true;
        _ = Release();

        async Task Release()
        {
            try { await new GroupDeadline().WaitAsync(ReleaseTree(name, h)).ConfigureAwait(false); }
            catch (Exception) { }   // still held for the group or shutdown
        }
    }

    async Task ReleaseTree(string name, Held h)
    {
        await h.Thing.DisposeAsync().ConfigureAwait(false);
        held.TryRemove(new(name, h));
    }

    public async Task EndGroup(string name)
    {
        var group = Find<IGroup>(name);
        var deadline = new GroupDeadline();
        var ending = group.EndAsync(deadline);
        var rejected = held.Where(p => p.Value.Rejected && Programs.Within(p.Key, name)).Select(p => ReleaseTree(p.Key, p.Value));
        await deadline.WaitAsync(Task.WhenAll(rejected.Append(ending))).ConfigureAwait(false);
        Leave(name);
    }

    /// <summary>An event, Hal's own message, judged and kept by the record (one refused is a row as well); none once Daoris stops.</summary>
    public async Task Say(Message m)
    {
        if (stopping) return;
        try { await handle.SendAsync(m).ConfigureAwait(false); }
        catch (Exception) { }   // the kernel stopped
    }

    /// <summary>A consumer ended: what it holds leaves the table as the note is read, and is disposed off the reader, each end told; then the note is
    /// acknowledged.</summary>
    public async Task Ended(long holder, Func<Task> acknowledge)
    {
        var theirs = Sweep(h => h.Holder == holder);
        await Task.Yield();
        await Task.WhenAll(theirs.Select(Quietly)).ConfigureAwait(false);
        try { await acknowledge().ConfigureAwait(false); }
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
