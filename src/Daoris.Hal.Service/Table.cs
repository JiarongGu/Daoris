using Daoris.Kernel;

namespace Daoris.Hal.Service;

/// <summary>What the Hal service holds by name, a group, a tree, a lease or a watch, each under the consumer that opened or started it (`38-hal-service.md`,
/// sections 6 and 8). A group stays held through every attempt to end it. Only its name remains after success.</summary>
sealed class Table(Handle handle)
{
    readonly Dictionary<string, Held> held = new(StringComparer.Ordinal);
    readonly HashSet<string> barred = new(StringComparer.Ordinal);
    volatile bool stopping;

    sealed record Held(string Name, long Holder, IAsyncDisposable Thing)
    {
        public bool Rejected;
        public Task? Releasing;
    }

    // The open owns the name in read order. Reserve it against generated names too, without holding the table across a system call.
    public IGroup? Open(string name, long holder, Func<IGroup> open)
    {
        lock (held) if (held.ContainsKey(name) || !barred.Add(name)) return null;
        try
        {
            var group = open();
            lock (held)
            {
                barred.Remove(name);
                held.Add(name, new(name, holder, group));
            }
            return group;
        }
        catch { lock (held) barred.Remove(name); throw; }
    }

    public string Hold(string name, long holder, IAsyncDisposable thing, Action<string>? rename = null)
    {
        lock (held)
        {
            var proposed = name;
            while (held.ContainsKey(name) || barred.Contains(name)) name += "~";
            if (proposed != name) rename?.Invoke(name);
            held.Add(name, new(name, holder, thing));
            return name;
        }
    }

    /// <summary>A group or tree by its name: one unknown is NotFound.</summary>
    public T Find<T>(string name) where T : class
    {
        lock (held)
        {
            if (!held.TryGetValue(name, out var h) || h.Thing is not T thing) throw new KeyNotFoundException($"Hal holds no such thing as '{name}'");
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

    // The reply is rejected. Register cleanup before the next act, without holding up the group's own kill.
    public void RejectTree(string name, ITree tree)
    {
        lock (held)
        {
            if (!held.TryGetValue(name, out var h) || h.Thing != tree) return;
            h.Rejected = true;
            _ = Release(h);
        }
    }

    public Task EndGroup(string name)
    {
        lock (held)
        {
            if (!held.TryGetValue(name, out var h))
            {
                barred.Add(name);
                return Task.CompletedTask;
            }
            if (h.Thing is not IGroup) throw new ArgumentException($"'{name}' is not a group");
            return Release(h);
        }
    }

    // Under the table lock, share a release in flight. A fault stays with its name for the next end or shutdown.
    Task Release(Held h)
    {
        if (h.Releasing is null or { IsFaulted: true } or { IsCanceled: true }) h.Releasing = DisposeHeld(h);
        return h.Releasing;
    }

    async Task DisposeHeld(Held h)
    {
        var deadline = new GroupDeadline();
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

    public static async Task DropStreams(ITree tree)
    {
        try { await new GroupDeadline().WaitAsync(tree.DisposeAsync().AsTask()).ConfigureAwait(false); }
        catch (Exception) { }   // the tree is still held until exit or a successful release
    }
}
