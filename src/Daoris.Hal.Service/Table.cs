using Daoris.Kernel;

namespace Daoris.Hal.Service;

/// <summary>What the Hal service holds by name, a group, a tree, a lease or a watch, each under the consumer that opened or started it (`38-hal-service.md`,
/// sections 6 and 8). A group stays held through every attempt to end it. Only its name remains after success.</summary>
sealed class Table(Handle handle, TimeProvider clock)
{
    readonly Dictionary<string, Held> held = new(StringComparer.Ordinal);
    readonly HashSet<string> barred = new(StringComparer.Ordinal);
    volatile bool stopping;

    sealed record Held(string Name, long Holder, IAsyncDisposable Thing)
    {
        public bool Rejected;
        public Task? Releasing;
    }

    const char Marker = '~';

    public static string Generated(long seq, string? group = null) =>
        group is null ? $"{Marker}{seq}" : $"{group}/{Marker}{seq}";

    public static string GroupName(string? name) =>
        name is null || name.Split('/').Any(part => part.Length == 0 || part[0] == Marker)
            ? throw new ArgumentException("group components must be nonempty and cannot start with '~'") : name;

    // The service orders acts on this group. No unrelated act can generate its name.
    public IGroup? Open(string name, long holder, Func<IGroup> open)
    {
        lock (held) if (held.ContainsKey(name) || barred.Contains(name)) return null;
        var group = open();
        Hold(name, holder, group);
        return group;
    }

    public void Hold(string name, long holder, IAsyncDisposable thing) => Add(new(name, holder, thing));

    void Add(Held entry)
    {
        lock (held) held.Add(entry.Name, entry);
    }

    // Snapshot before measuring. A group can wait for a start and keeps its last reading after release.
    public List<(string Name, IGroup Group)> LiveGroups(IEnumerable<string> names)
    {
        List<(string, IGroup)> live = [];
        lock (held)
            foreach (var name in names)
                if (held.GetValueOrDefault(GroupName(name)) is { Releasing: null, Thing: IGroup group })
                    live.Add((name, group));
        return live;
    }

    /// <summary>A group or tree by its name: one unknown is NotFound.</summary>
    public T Find<T>(string name) where T : class
    {
        lock (held)
        {
            // A rejected start remains in the drain until release, but no caller acquired its tree.
            if (!held.TryGetValue(name, out var h) || h.Rejected || h.Thing is not T thing)
                throw new KeyNotFoundException($"Hal holds no such thing as '{name}'");
            ObjectDisposedException.ThrowIf(h.Releasing is not null, thing);
            return thing;
        }
    }

    public void Leave(string name, IAsyncDisposable thing)
    {
        lock (held)
            if (held.TryGetValue(name, out var h) && ReferenceEquals(thing, h.Thing))
            {
                held.Remove(name);
                if (thing is IGroup) barred.Add(name);
            }
    }

    // The streams retain the entry even after exit removes it from the table. A rejected
    // reply marks the same release for the group end before the next overlapping act.
    public delegate void DropTree(bool rejected);

    public DropTree HoldTree(string name, long holder, ITree tree)
    {
        var entry = new Held(name, holder, tree);
        Add(entry);
        return rejected => _ = DropAsync(rejected);

        async Task DropAsync(bool rejected)
        {
            Task release;
            lock (held)
            {
                entry.Rejected |= rejected;
                release = Release(entry);
            }
            try { await release.ConfigureAwait(false); }
            catch (Exception) { }   // The group end or drain retries a failed release.
        }
    }

    public async Task<IGroup?> EndGroup(string name)
    {
        Held entry;
        Task ending;
        lock (held)
        {
            if (!held.TryGetValue(name, out var h))
            {
                barred.Add(name);
                return null;
            }
            entry = h;
            ending = Release(h);
        }
        await ending.ConfigureAwait(false);
        return (IGroup)entry.Thing;
    }

    // Under the table lock, share a release in flight. A fault stays with its name for the next end or shutdown.
    Task Release(Held h)
    {
        if (h.Releasing is null or { IsFaulted: true } or { IsCanceled: true }) h.Releasing = DisposeHeld(h);
        return h.Releasing;
    }

    async Task DisposeHeld(Held h)
    {
        var deadline = new GroupDeadline(clock);
        await Task.Yield();   // off the reader and outside the table lock
        if (h.Thing is IGroup group)
        {
            var ending = group.EndAsync(deadline);
            var rejected = Sweep(other => other.Rejected && Programs.Within(other.Name, h.Name));
            await deadline.WaitAsync(Task.WhenAll(rejected.Append(ending))).ConfigureAwait(false);
        }
        else if (h.Thing is ITree tree) await deadline.WaitAsync(tree.DisposeAsync().AsTask()).ConfigureAwait(false);
        else await h.Thing.DisposeAsync().ConfigureAwait(false);
        Leave(h.Name, h.Thing);
    }

    /// <summary>An event, Hal's own message, judged and kept by the record (one refused is a row as well); none once Daoris stops.</summary>
    public async Task Say(Message m)
    {
        if (stopping) return;
        try { await handle.SendAsync(m).ConfigureAwait(false); }
        catch (Exception) { }   // the kernel stopped
    }

    /// <summary>Take the consumer's things for release as the note is read. A failed release remains held.</summary>
    public async Task Ended(long holder, Func<Task> acknowledge)
    {
        var theirs = Sweep(h => h.Holder == holder);
        try { await Task.WhenAll(theirs).ConfigureAwait(false); }
        catch (Exception) { }   // the notification is consumed even when an end needs another attempt
        try { await acknowledge().ConfigureAwait(false); }
        catch (Exception) { }   // the kernel stopped
    }

    /// <summary>Wait for every release, including retries. A failed drain faults the service.</summary>
    public Task Stop()
    {
        stopping = true;
        return Task.WhenAll(Sweep(_ => true));
    }

    Task[] Sweep(Func<Held, bool> which)
    {
        lock (held) return [.. held.Values.Where(which).Select(Release)];
    }
}
