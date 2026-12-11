using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Hal.Service;

/// <summary>The one holder of the platform on the bus: it reads the `hal` seat in order and carries out its acts (`38-hal-service.md`, sections 3, 5,
/// 6 and 8).</summary>
public sealed class HalService
{
    readonly Seat seat;
    readonly Files files;
    readonly Table table;
    readonly Programs programs;
    readonly Leases leases;
    readonly int many;

    /// <summary><paramref name="many"/>, how many acts it carries out at once, is its opener's to give; below one is refused.</summary>
    public HalService(Seat seat, IFiles files, IProcesses processes, int many)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(many, 1);
        (this.seat, this.files, this.many, table) = (seat, new Files(files), many, new Table(seat));
        (programs, leases) = (new Programs(table, processes), new Leases(files, table));
    }

    /// <summary>Runs until the seat's inbox ends and the acts in flight have finished, then ends all it holds, telling no end.</summary>
    public async Task RunAsync()
    {
        using var free = new SemaphoreSlim(many);
        var flight = new List<(object[] Reach, Task Finished)>();
        await free.WaitAsync().ConfigureAwait(false);
        await foreach (var d in seat.Inbox.ReadAllAsync().ConfigureAwait(false))
        {
            flight.RemoveAll(a => a.Finished.IsCompleted);
            if (EndOf(d.Message) is { } owner)
            {
                flight.Add(([], table.Ended(owner, () => Settle(d))));   // at once, taking no place
                continue;
            }
            var reach = Reach(d.Message.Message);
            Task[] earlier = [.. flight.Where(a => a.Reach.Any(p => reach.Any(q => Overlap(p, q)))).Select(a => a.Finished)];
            flight.Add((reach, Carry(d, earlier, free)));
            await free.WaitAsync().ConfigureAwait(false);
        }
        await Task.WhenAll(flight.Select(a => a.Finished)).ConfigureAwait(false);
        await table.Stop().ConfigureAwait(false);
    }

    async Task Carry(Delivery d, Task[] earlier, SemaphoreSlim free)
    {
        try
        {
            await Task.Yield();   // off the inbox's reader, even where a take is answered at once
            await Task.WhenAll(earlier).ConfigureAwait(false);
            await Serve(d).ConfigureAwait(false);
        }
        catch (Exception) { }   // one act's failure (a commit refused, an attachment failing as it closes) is its own; the others go on
        finally { free.Release(); }
    }

    async Task Serve(Delivery d)
    {
        var m = d.Message.Message;
        if (m.Request && d.Message.From is { } asker)
        {
            Func<Taken, Task<Reply>>? act = m.To != HalProtocol.Address ? null
                : HalProtocol.FileActs.Contains(m.Kind) ? files.Act
                : HalProtocol.ProgramActs.Contains(m.Kind) ? taken => programs.Act(taken, asker)
                : HalProtocol.LeaseAndWatchActs.Contains(m.Kind) ? taken => leases.Act(taken, asker)
                : null;
            if (act is null)
                await Answer(d.Message, asker, Reply.Failed(FileFaultKind.Other, $"Hal does {m.Kind} only when it is sent to {HalProtocol.Address}")).ConfigureAwait(false);
            else if (await seat.Take(d).ConfigureAwait(false) is { } taken)
                using (taken.Attachment)
                    await Answer(d.Message, asker, await act(taken).ConfigureAwait(false)).ConfigureAwait(false);
        }
        await Settle(d).ConfigureAwait(false);
    }

    async Task Settle(Delivery d) => (await seat.Done(d).ConfigureAwait(false))?.Dispose();

    /// <summary>The principal the kernel says ended (a row it wrote, of kind `kernel.ended`, carrying `principal`), or none.</summary>
    static long? EndOf(Stored row) =>
        row.From is null && row.Message.Kind == Kinds.Ended && row.Message.Attrs["principal"] is Value.Number id ? (long)id.V : null;

    /// <summary>The places an act reaches: its paths (a lease's or a watch's its folder), or the name of the group or tree it reaches; none where it names
    /// none.</summary>
    static object[] Reach(Message m) => HalProtocol.ProgramActs.Contains(m.Kind) ? Programs.Reach(m) : Files.Reach(m);

    /// <summary>Two places overlap where one is the other or under it, a path a path's, a name a name's (`5120/5133` under `5120`); a path and a name never.</summary>
    static bool Overlap(object a, object b) => (a, b) switch
    {
        (FilePath p, FilePath q) => p.IsUnder(q) || q.IsUnder(p),
        (string m, string n) => Programs.Within(m, n) || Programs.Within(n, m),
        _ => false,
    };

    /// <summary>Replies to the asker, then tells the act whether the reply was delivered; a send that throws is told as not delivered.</summary>
    async Task Answer(Stored request, long asker, Reply reply)
    {
        var to = Boxes.Of(asker);
        var delivered = false;
        try
        {
            delivered = (await seat.SendAsync(reply.Fault is { } fault
                ? new Message(HalProtocol.Fault, to, request.Message.Subject)
                {
                    ReplyTo = request.Seq, Attrs = Attrs.None.With(HalProtocol.AttrNames.Fault, fault), Text = reply.Said.ReplaceLineEndings(" "),
                }
                : new Message(HalProtocol.Done, to, request.Message.Subject) { ReplyTo = request.Seq, Body = reply.Said }, reply.Beside).ConfigureAwait(false))
                .Verdict == Verdict.Delivered;
        }
        finally
        {
            if (reply.After is { } after) await after(delivered).ConfigureAwait(false);
        }
    }
}

/// <summary>An act's answer: done, its body and what goes beside it, or a fault's kind and why; and what the act does once its reply was sent, given
/// whether it was delivered.</summary>
sealed record Reply(string? Fault, string Said, IDisposable? Beside = null, Func<bool, Task>? After = null)
{
    public static Reply Failed(Enum kind, string why) => new(kind.ToString(), why);
}
