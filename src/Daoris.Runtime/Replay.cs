using System.Collections.Immutable;
using Daoris.Kernel;

namespace Daoris.Runtime;

public sealed partial class RuntimeService
{
    async Task ReplayAsync()
    {
        await writes.RetryAsync(() => handle.DeclareAndJoinAsync(Requests, Served, int.MaxValue, leases.Runtime, startAtCommit: true)).ConfigureAwait(false);
        var (boot, held) = handle.AtOpen(new(Requests));
        var verbs = await Task.WhenAll(held.Select(seq => ResumeAsync(handle, Requests, new(seq, Requests)))).ConfigureAwait(false);
        const string watch = "runtime.facts";
        var through = await writes.RetryAsync(() => handle.DeclareAndJoinAsync(watch, SessionFact.Watched, fromStart: true)).ConfigureAwait(false);
        while (await handle.ReadThroughAsync(watch, through).ConfigureAwait(false) is { } read)
            table = table.Fold(SessionFact.Read(read.Message.Message), read.Message.Seq);
        await LeaveAsync(watch).ConfigureAwait(false);
        await RecoverAsync([.. table.Sessions.Values.OrderBy(s => s.RequestedAt).Select(s => s.Id)], verbs.OfType<Receipt>(), boot).ConfigureAwait(false);
    }

    // The same passes over the whole table at open or over one dead life.
    async Task RecoverAsync(string[] ids, IEnumerable<Receipt> verbs, long boot = 0, Life? previous = null)
    {
        var deadline = writes.Deadline;
        using var expiry = new CancellationTokenSource(leases.Runtime, clock);
        using var recovery = CancellationTokenSource.CreateLinkedTokenSource(expiry.Token, stop.Token);
        var until = recovery.Token;
        Task Commit(Machine.Step step) => WriteAsync(step, until: until, deadline: deadline);

        // Only a new kernel proves the previous Hal drained or died.
        var pending = ids.SelectMany(id => Table()[id].Launches).Where(l => l.Seq > boot);
        await Task.WhenAll(pending.Select(l => EndLaunchAsync(l.Fact.Launch, until, deadline))).ConfigureAwait(false);
        foreach (var id in ids)
        {
            var sessions = Table();
            await Commit(Machine.Recover(sessions[id], sessions)).ConfigureAwait(false);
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
            var s = Table().GetValueOrDefault(verb.Subject);
            var accepted = s?.Accepted(held.Message) == true;
            if (accepted && s!.HasChildren && receipt is Asked ask) { living[s.Id].Hold(ask); continue; }
            var reply = accepted ? new Message(CarriedOut, verb.Subject) : Refusal(verb, "the runtime stopped before completing it");
            await writes.RetryAsync(() => handle.Acknowledge(held.Receipt, reply), until, deadline).ConfigureAwait(false);
            renewal?.Dispose();
        }
        foreach (var s in ids.Select(id => Table()[id]).OrderBy(s => s.QueuedAt).ThenBy(s => s.RequestedAt))
        {
            if (previous is null && s.Ended && !s.Busy) continue;
            var life = previous is null ? living[s.Id] = new Life(stop.Token) : living[s.Id];
            var active = !s.Inactive && !s.Listening;
            if (active) admission.Reserve(s.Id);
            else if (previous is not null) admission.Leave(s.Id);
            if (previous is null)
            {
                var direct = handle.AtOpen(new(null), attrs => attrs["session"] == Value.Of(s.Id)).Held
                    .FirstOrDefault(seq => seq != s.TakenQuestion?.Work?.Seq);
                if (direct != 0) life.PendingDirect = new(direct, null);
            }
            if (active || s.Busy || s.Listening && (s.NeedsConsumer || life.Reading is not null || life.PendingDirect is not null))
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
