using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Hal.Service;

/// <summary>The one holder of the platform on the bus: it reads through its handle, in read order, what its groups read, its leases and watches (`hal.leases`), its acts on folders
/// (`hal.folders`) and on programs (`hal.programs`) and the ends of groups and of consumers (`hal.ends`), takes each as it reads it, and carries it out, renewing its take's lease while it runs
/// (`38-hal-service.md`, sections 3, 5, 6 and 8).</summary>
public sealed class HalService
{
    /// <summary>Its groups: file acts, leases and watches, and program acts, each under its limit of how many it carries out at once, and the ends apart, as many
    /// as there are. A folder on a share that sleeps holds its place until it answers, and no program waits for that. An end never waits behind a long act,
    /// and the time it gives a program to finish holds up no act.</summary>
    public const string Folders = "hal.folders", Resources = "hal.leases", Runs = "hal.programs", Ends = "hal.ends";
    public static Kernel.Service Member { get; } = new("hal",
        [HalProtocol.ProcEnded, HalProtocol.LeaseEnded, HalProtocol.WatchEnded],
        [.. HalProtocol.FileActs, .. HalProtocol.ProgramActs, .. HalProtocol.LeaseAndWatchActs], []);

    readonly Handle handle;
    readonly Files files;
    readonly Table table;
    readonly Programs programs;
    readonly Leases leases;
    readonly TimeSpan lease;
    readonly TimeProvider clock;

    HalService(Handle handle, IFiles files, IProcesses processes, ILoad? load, IRepositories? repositories, Func<IReadOnlyDictionary<string, string>>? person,
        TimeSpan lease, TimeProvider clock)
    {
        (this.handle, this.files, this.lease, this.clock) = (handle, new Files(files), lease, clock);
        table = new(new RecordWrites(handle, clock, lease, TimeSpan.FromMilliseconds(100)));
        (programs, leases) = (new Programs(table, processes, load, person, clock), new Leases(files, repositories, table));
    }

    /// <summary>The service at its start: it declares its groups, as at every start, and joins them. <paramref name="many"/>, how many acts it carries out at
    /// once, for each group of acts, and <paramref name="lease"/>, how long a take holds unrenewed, are its opener's to give; below one, or no time, is refused, as is a declaration or
    /// a join the gate refuses. <paramref name="clock"/>, the kernel's, times lease renewal and process cleanup. Without <paramref name="repositories"/>
    /// every Git repository is Git's to read. <paramref name="person"/> reads what the person's own programs are started with now
    /// (<see cref="IPlatform.ProgramEnvironment"/>), beside what the system needs. Without it a start is answered that alone.</summary>
    public static async Task<HalService> OpenAsync(Handle handle, IFiles files, IProcesses processes, ILoad? load, int many, TimeSpan lease, TimeProvider clock,
        CancellationToken until = default, IRepositories? repositories = null, Func<IReadOnlyDictionary<string, string>>? person = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(many, 1);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(lease, TimeSpan.Zero);
        await handle.DeclareAndJoinAsync(Folders, ["file.*"], many, lease, until: until).ConfigureAwait(false);
        await handle.DeclareAndJoinAsync(Resources, ["lease.*", "watch.*"], many, lease, until: until).ConfigureAwait(false);
        await handle.DeclareAndJoinAsync(Runs, [HalProtocol.OpenGroup, "proc.*"], many, lease, until: until).ConfigureAwait(false);
        await handle.DeclareAndJoinAsync(Ends, [HalProtocol.EndGroup, Kinds.ConsumerEnded], int.MaxValue, lease, until: until).ConfigureAwait(false);
        return new HalService(handle, files, processes, load, repositories, person, lease, clock);
    }

    /// <summary>Runs until the handle's reads end and the acts in flight have finished, then ends all it holds, telling no end. Its groups' limits bound how
    /// many acts it holds at once; its order per place is its own.</summary>
    public async Task RunAsync()
    {
        var flight = new List<(object[] Reach, Task Finished)>();
        while (await handle.ReadAsync().ConfigureAwait(false) is { } read)
        {
            flight.RemoveAll(a => a.Finished.IsCompleted);
            if (EndOf(read.Message) is { } holder)
            {
                flight.Add(([], End(holder, read)));
                continue;
            }
            var reach = Reach(read.Message.Message);
            Task[] earlier = [.. flight.Where(a => a.Reach.Any(p => reach.Any(q => Overlap(p, q)))).Select(a => a.Finished)];
            // A group's end waits for what was asked of it before. Nothing waits for the end: the table refuses what comes after it at once.
            flight.Add((read.Message.Message.Kind == HalProtocol.EndGroup ? [] : reach, Carry(read, earlier)));
        }
        await Task.WhenAll(flight.Select(a => a.Finished)).ConfigureAwait(false);
        await table.Stop().ConfigureAwait(false);
    }

    async Task Carry(Read read, Task[] earlier)
    {
        using var renewing = Renewing(read);   // taken as read: renewed while it waits its turn and runs
        try
        {
            await Task.Yield();   // off the reader, even where an act is answered at once
            await Task.WhenAll(earlier).ConfigureAwait(false);
            await Serve(read).ConfigureAwait(false);
        }
        catch (Exception) { }   // one act's failure (a commit refused, an attachment failing as it closes) is its own; the others go on
    }

    /// <summary>A consumer's end starts a sweep. Renew the note's take while the sweep runs, then acknowledge it.</summary>
    async Task End(long holder, Read read)
    {
        using var renewing = Renewing(read);
        await table.Ended(holder, () => Acknowledge(read)).ConfigureAwait(false);
    }

    /// <summary>Renews a take every half lease on the kernel's clock until disposed, each renewal once the last is in: one refused with its batch is asked
    /// again at once, and none follows one the kernel no longer takes (the take ended, the handle detached, the kernel stopped).</summary>
    ITimer Renewing(Read read)
    {
        var every = lease / 2;
        ITimer timer = null!;
        async Task Renew()
        {
            TimeSpan next;
            try { next = (await handle.Renew(read.Receipt).ConfigureAwait(false)).Verdict == Verdict.Admitted ? every : Timeout.InfiniteTimeSpan; }
            catch (Exception e) { next = e is ObjectDisposedException or InvalidOperationException ? Timeout.InfiniteTimeSpan : TimeSpan.Zero; }
            try { timer.Change(next, Timeout.InfiniteTimeSpan); }
            catch (ObjectDisposedException) { }   // its work ended
        }
        timer = clock.CreateTimer(_ => _ = Renew(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        timer.Change(read.RenewAfter(clock.GetUtcNow()), Timeout.InfiniteTimeSpan);
        return timer;
    }

    /// <summary>Only the act Hal took runs, its take of the request: a watching group's read of it, or anything else read, is only acknowledged, as is an act
    /// whose request ended while it waited its turn (its token fired).</summary>
    async Task Serve(Read read)
    {
        using var beside = read.Attachment;
        var m = read.Message.Message;
        if (!read.Request || read.Message.From is not { } asker || read.Ended.IsCancellationRequested)
        {
            await Acknowledge(read).ConfigureAwait(false);
            return;
        }
        Func<Read, Task<Reply>>? act = HalProtocol.FileActs.Contains(m.Kind) ? files.Act
            : HalProtocol.ProgramActs.Contains(m.Kind) ? taken => programs.Act(taken, asker)
            : HalProtocol.LeaseAndWatchActs.Contains(m.Kind) ? taken => leases.Act(taken, asker)
            : null;
        await Answer(read, act is null ? Reply.Failed(FileFaultKind.Other, $"Hal does no {m.Kind}") : await act(read).ConfigureAwait(false)).ConfigureAwait(false);
    }

    Task Acknowledge(Read read) => handle.Acknowledge(read.Receipt);

    /// <summary>The consumer the kernel broadcast ended (a row it wrote, of kind `kernel.consumer.ended`, carrying `consumer`), or none.</summary>
    static long? EndOf(Stored row) =>
        row.From is null && row.Message.Kind == Kinds.ConsumerEnded && row.Message.Attrs["consumer"] is Value.Number id ? (long)id.V : null;

    /// <summary>The places an act reaches: its paths (a lease's or a watch's its folder), or the name of its group; none where it names none.</summary>
    static object[] Reach(Message m) => HalProtocol.ProgramActs.Contains(m.Kind) ? Programs.Reach(m) : Files.Reach(m);

    /// <summary>Two paths overlap where one is the other or under it, two groups where they are one; a path and a group never.</summary>
    static bool Overlap(object a, object b) => (a, b) switch
    {
        (FilePath p, FilePath q) => p.IsUnder(q) || q.IsUnder(p),
        _ => a.Equals(b),
    };

    /// <summary>Acknowledges the take with the answer, which the kernel makes about the asker, then tells the act whether the answer was accepted; an
    /// acknowledgement that throws is told as not accepted.</summary>
    async Task Answer(Read read, Reply reply)
    {
        var accepted = false;
        var subject = read.Message.Message.Subject;
        try
        {
            accepted = (await handle.Acknowledge(read.Receipt, reply.Fault is { } fault
                ? new Message(HalProtocol.Fault, subject) { Attrs = Attrs.None.With(HalProtocol.AttrNames.Fault, fault), Text = reply.Said.ReplaceLineEndings(" ") }
                : new Message(HalProtocol.Done, subject) { Body = reply.Said }, reply.Beside).ConfigureAwait(false)).Verdict == Verdict.Admitted;
        }
        finally
        {
            if (reply.After is { } after) await after(accepted).ConfigureAwait(false);
        }
    }
}

/// <summary>An act's answer: done, its body and what goes beside it, or a fault's kind and why; and what the act does once its answer was sent, given
/// whether it was accepted.</summary>
sealed record Reply(string? Fault, string Said, IDisposable? Beside = null, Func<bool, Task>? After = null)
{
    public static Reply Failed(Enum kind, string why) => new(kind.ToString(), why);
}
