using System.Collections.Immutable;
using Daoris.Kernel;

namespace Daoris.Runtime;

public sealed partial class RuntimeService
{
    async Task ReplayAsync()
    {
        await writes.RetryAsync(() => handle.DeclareAndJoinAsync(Requests, Served, int.MaxValue, leases.Runtime, startAtCommit: true)).ConfigureAwait(false);
        async Task<Receipt?> ResumeAsync(long seq)
        {
            var resume = ResumeTake(Requests, new(seq, Requests));
            var answer = await writes.RetryAsync(() => handle.CallAsync(resume)).ConfigureAwait(false);
            return answer.Resumed is { } read ? new(read, Renewing(handle, read, leases.Runtime)) : null;
        }
        var (boot, held) = handle.AtOpen(new(Requests));
        var verbs = await Task.WhenAll(held.Select(ResumeAsync)).ConfigureAwait(false);
        const string watch = "runtime.facts";
        var through = await writes.RetryAsync(() => handle.DeclareAndJoinAsync(watch, SessionFact.Watched, fromStart: true)).ConfigureAwait(false);
        while (await handle.ReadThroughAsync(watch, through).ConfigureAwait(false) is { } read)
            Fold(SessionFact.Read(read.Message.Message), read.Message.Seq);
        await LeaveAsync(watch).ConfigureAwait(false);
        await RecoverAsync([.. table.Keys.OrderBy(id => table[id].RequestedAt)], verbs.OfType<Receipt>(), boot).ConfigureAwait(false);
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
            if (active) admission.Reserve(life, previous: previous);
            else if (previous is not null) admission.Leave(previous);
            var direct = previous is null ? handle.AtOpen(new(null, s.Consumer)).Held.FirstOrDefault(seq => seq != s.TakenQuestion?.Work?.Seq) : 0;
            if (active || s.Busy || s.Listening && (s.NeedsConsumer || life.Reading is not null || direct != 0))
                life.Seed(Machine.Prepare(s) with { Direct = direct == 0 ? null : new(direct, null) });
            else if (life.Agent is not null && !s.HasChildren) life.Seed(new Do.Release());
        }
    }

    static Input.Returned? Returned(Session s) => s is { Parent: { } parent, Close: { } close }
        ? new(parent.Act, close.Fact, close.Seq) : null;

    internal void Fold(SessionFact fact, long seq)
    {
        if (fact is SessionFact.Requested { Parent: { } parent })
            table = table.SetItem(parent.Session, Session.Fold(table[parent.Session], fact, seq));
        var before = table.GetValueOrDefault(fact.Session);
        if (fact is SessionFact.TurnEnded { Reason: "limited" }) before = BeforeEnd(before!);
        var session = Session.Fold(before, fact, seq);
        if (fact is SessionFact.TurnEnded end) Measure(session, end, seq);
        table = table.SetItem(fact.Session, session);
    }

    ImmutableDictionary<string, Session> Table()
    {
        lock (gate) return table;
    }
}
