using Daoris.Kernel;

namespace Daoris.Hal.Service;

/// <summary>What the Hal service holds by name, a group, a tree, a lease or a watch, each under the consumer that opened or started it (`38-hal-service.md`,
/// sections 6 and 8). A group stays held through every attempt to end it. Only its name remains after success.</summary>
sealed class Table(RecordWrites writes)
{
    readonly Dictionary<string, Held> held = new(StringComparer.Ordinal);
    readonly HashSet<string> barred = new(StringComparer.Ordinal);
    readonly CancellationTokenSource stopping = new();

    sealed record Held(string Name, long Holder, IAsyncDisposable Thing, Grace Grace = default)
    {
        public bool Unclaimed;
        public Task? Giving, Releasing;
    }

    const char Marker = '~';

    public static string Generated(long seq, string? group = null) =>
        group is null ? $"{Marker}{seq}" : $"{group}/{Marker}{seq}";

    public static string GroupName(string? name) =>
        name is not { Length: > 0 } || name[0] == Marker || name.Contains('/')
            ? throw new ArgumentException("a group's name is not empty, does not start with '~' and holds no '/'") : name;

    /// <summary>The group itself, or a tree started in it.</summary>
    public static bool Within(string name, string group) => name == group || name.StartsWith(group + "/", StringComparison.Ordinal);

    // The service orders acts on this group. No unrelated act can generate its name.
    public bool Open(string name, long holder, Func<IGroup> open)
    {
        lock (held) if (held.ContainsKey(name) || barred.Contains(name)) return false;
        Hold(name, holder, open());
        return true;
    }

    public void Hold(string name, long holder, IAsyncDisposable thing) => Add(new(name, holder, thing));

    void Add(Held entry)
    {
        lock (held) held.Add(entry.Name, entry);
    }

    // Snapshot before measuring. A group still ending uses the machine until its last program is gone.
    public List<(string Name, IGroup Group)> LiveGroups(IEnumerable<string> names)
    {
        List<(string, IGroup)> live = [];
        lock (held)
            foreach (var name in names)
                if (held.GetValueOrDefault(GroupName(name)) is { Thing: IGroup group })
                    live.Add((name, group));
        return live;
    }

    /// <summary>A group to start in: one unknown is NotFound, one ending GroupEnded.</summary>
    public IGroup Group(string name)
    {
        lock (held)
        {
            if (held.GetValueOrDefault(name) is not { Thing: IGroup group } h) throw new KeyNotFoundException($"Hal holds no group '{name}'");
            ObjectDisposedException.ThrowIf(h.Releasing is not null, group);
            return group;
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

    // The kernel can dispose the streams before it reports rejection. Keep the tree in every drain,
    // and in its group's end until some caller has its streams.
    public (Action Drop, Action<bool> Answer) HoldTree(string name, long holder, ITree tree, Grace grace)
    {
        var entry = new Held(name, holder, tree, grace) { Unclaimed = true };
        Add(entry);
        return (Drop, Answer);

        void Answer(bool accepted)
        {
            if (!accepted) Drop();
            else lock (held) entry.Unclaimed = false;
        }

        void Drop()
        {
            // Nobody reads it from here on, and a program stuck on a full pipe cannot finish.
            foreach (var output in new[] { tree.Output, tree.Error }) _ = Quietly(output.CopyToAsync(Stream.Null));
            Task release;
            lock (held) release = Release(entry);
            _ = Quietly(release);   // the group's end or the drain retries a failed release
        }
    }

    static async Task Quietly(Task work)
    {
        try { await work.ConfigureAwait(false); }
        catch (Exception) { }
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

    /// <summary>The one way anything here ends. Every program it reaches gets its starter's grace, all at once; what still runs then is killed, and proved gone
    /// within one deadline.</summary>
    async Task DisposeHeld(Held h)
    {
        await Task.Yield();   // off the reader and outside the table lock
        await Quietly(Task.WhenAll(Give(h))).ConfigureAwait(false);
        var deadline = new GroupDeadline(writes.Clock);
        if (h.Thing is IGroup group)
        {
            var ending = group.EndAsync(deadline);
            // A caller still reads the streams it was given. Those that reached none are closed here.
            var rejected = Sweep(other => other.Unclaimed && Within(other.Name, h.Name));
            await deadline.WaitAsync(Task.WhenAll(rejected.Append(ending))).ConfigureAwait(false);
        }
        else if (h.Thing is ITree tree) await deadline.WaitAsync(tree.DisposeAsync().AsTask()).ConfigureAwait(false);
        else await h.Thing.DisposeAsync().ConfigureAwait(false);
        Leave(h.Name, h.Thing);
    }

    // A program ended from two sides at once (its group's end and its starter's) is given one grace.
    Task[] Give(Held h)
    {
        lock (held)
        {
            var ending = h.Thing is IGroup ? held.Values.Where(t => t.Thing is ITree && Within(t.Name, h.Name)) : h.Thing is ITree ? [h] : [];
            return [.. ending.Select(t => t.Giving ??= Task.Run(() => t.Grace.GiveAsync((ITree)t.Thing, writes.Clock)))];
        }
    }

    /// <summary>An event, Hal's own message, judged and kept by the record (one refused is a row as well); none once Daoris stops.</summary>
    public async Task Say(Message m)
    {
        if (stopping.IsCancellationRequested) return;
        // The program or watch ends once. Only its rolled-back notification can be tried again.
        try { await writes.RetryAsync(() => writes.Handle.SendAsync(m), stopping.Token).ConfigureAwait(false); }
        catch (Exception) { }   // shutdown, a permanent failure or the end of the write lease
    }

    /// <summary>Take the consumer's things for release as the note is read. A failed release remains held.</summary>
    public async Task Ended(long holder, Func<Task> acknowledge)
    {
        await Quietly(Task.WhenAll(Sweep(h => h.Holder == holder))).ConfigureAwait(false);   // the notification is consumed even when an end needs another attempt
        try { await acknowledge().ConfigureAwait(false); }
        catch (Exception) { }   // the kernel stopped
    }

    /// <summary>Wait for every release, including retries. A failed drain faults the service.</summary>
    public Task Stop()
    {
        stopping.Cancel();
        return Task.WhenAll(Sweep(_ => true));
    }

    Task[] Sweep(Func<Held, bool> which)
    {
        lock (held) return [.. held.Values.Where(which).Select(Release)];
    }
}
