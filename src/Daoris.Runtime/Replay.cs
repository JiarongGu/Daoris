using System.Collections.Immutable;
using Daoris.Configuration;
using Daoris.Kernel;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Runtime;

public sealed partial class RuntimeService
{
    async Task ReplayAsync(long boot, IEnumerable<Receipt> verbs, CancellationToken until)
    {
        const string watch = "runtime.facts";
        var through = await writes.RetryAsync(() => handle.DeclareAndJoinAsync(watch, SessionFact.Watched, fromStart: true), until).ConfigureAwait(false);
        // The first watch read waits for the kernel to load the whole history in batches.
        // Service startup has finished. Quit still interrupts the wait.
        while (await handle.ReadThroughAsync(watch, through).WaitAsync(until).ConfigureAwait(false) is { } read)
            table = table.Fold(SessionFact.Read(read.Message.Message), read.Message.Seq, read.Message.At);
        await LeaveAsync(watch).ConfigureAwait(false);
        // These two stay. The service's own loop reads on from here.
        through = await writes.RetryAsync(() => handle.DeclareAndJoinAsync(CardsWatch, OpenCards.Watched, fromStart: true), until).ConfigureAwait(false);
        while (await handle.ReadThroughAsync(CardsWatch, through).WaitAsync(until).ConfigureAwait(false) is { } card) cards.Fold(card.Message);
        through = await writes.RetryAsync(() => handle.DeclareAndJoinAsync(GuidanceWatch, [Learned], fromStart: true), until).ConfigureAwait(false);
        while (await handle.ReadThroughAsync(GuidanceWatch, through).WaitAsync(until).ConfigureAwait(false) is { } learned) guidance.Fold(learned.Message.Message);
        until.ThrowIfCancellationRequested();
        await RecoverAsync([.. table.Sessions.Values.OrderBy(s => s.RequestedAt).Select(s => s.Id)], verbs, boot, starting: until).ConfigureAwait(false);
    }

    // The same passes over the whole table at open or over one dead life.
    async Task RecoverAsync(string[] ids, IEnumerable<Receipt> verbs, long boot = 0, Life? previous = null, CancellationToken starting = default)
    {
        var deadline = writes.Deadline;
        using var expiry = new CancellationTokenSource(leases.Runtime, clock);
        using var recovery = CancellationTokenSource.CreateLinkedTokenSource(expiry.Token, stop.Token, starting);
        var until = recovery.Token;
        Task Commit(Machine.Step step) => WriteAsync(step, until: until, deadline: deadline);

        // Only a new kernel proves the previous Hal drained or died.
        var pending = ids.SelectMany(id => Table()[id].Launches).Where(l => l.Seq > boot);
        await Task.WhenAll(pending.Select(l => EndLaunchAsync(l.Fact.Launch, until, deadline,
            previous is null ? null : living[l.Fact.Session].Place))).ConfigureAwait(false);
        foreach (var id in ids)
        {
            var sessions = Table();
            await Commit(Machine.Recover(sessions[id], sessions, boot)).ConfigureAwait(false);
            if (previous is not null && Table()[id].Inactive) EndChildren(Table()[id]);
        }
        foreach (var id in ids.Reverse())
        {
            var sessions = Table();
            var returns = sessions[id].Open.Values.Where(a => a.Child is not null).Select(a => Returned(sessions[a.Child!]));
            foreach (var result in returns.OfType<Input.Returned>().OrderBy(r => r.Seq))
                await Commit(Machine.On(Table()[id], null, result)).ConfigureAwait(false);
        }
        foreach (var receipt in verbs)
        {
            var (held, renewal) = receipt;
            var verb = held.Message.Message;
            // What the runtime passes on to one of several was taken, and its entry never written: the loop takes it again.
            if (Passed(held))
            {
                await writes.RetryAsync(() => handle.GiveBack(held.Receipt, clock.GetUtcNow()), until, deadline).ConfigureAwait(false);
                renewal?.Dispose();
                continue;
            }
            var s = Table().GetValueOrDefault(verb.Subject);
            var accepted = s?.Accepted(held.Message) == true;
            if (accepted && s!.HasChildren && receipt is Asked ask) { living[s.Id].Hold(ask); continue; }
            var reply = accepted ? new Message(CarriedOut, verb.Subject) : Refusal(verb, "the runtime stopped before completing it");
            await writes.RetryAsync(() => handle.Acknowledge(held.Receipt, reply), until, deadline).ConfigureAwait(false);
            renewal?.Dispose();
        }
        // Only a fresh kernel hands out holds. A replacement life inherits
        // its predecessor's queues, including any approvals in progress.
        var direct = previous is null ? handle.AtOpen(new(null)).Held.ToLookup(r => r.Taker["session"]) : null;
        foreach (var s in ids.Select(id => Table()[id]).OrderBy(s => s.QueuedAt).ThenBy(s => s.RequestedAt))
        {
            if (previous is null && s.Ended && !s.Busy) continue;
            var life = previous is null ? living[s.Id] = new Life(stop.Token) : living[s.Id];
            var active = !s.Inactive && !s.Listening;
            if (active) await PlaceAsync(s, life, until).ConfigureAwait(false);
            else life.Leave();
            if (s.Inactive) life.Direct.Release();
            else if (direct is not null && direct.Contains(Value.Of(s.Id)))
                life.Direct.Recover(s, handle, direct[Value.Of(s.Id)]);
            if (active || s.Busy || s.Listening && (s.NeedsConsumer || life.Reading is not null || life.Direct.NeedsConsumer))
                life.Seed(Machine.Prepare(s));
            else if (life.Agent is not null && !s.HasChildren) life.Seed(new Do.Release());
        }
    }

    static Input.Returned? Returned(Session s) => s is { Parent: { } parent, Close: { } close }
        ? new(parent.Act, close.Fact, close.Seq) : null;

    ImmutableDictionary<string, Session> Table()
    {
        lock (gate) return table.Sessions;
    }
}
