using System.Collections.Immutable;
using Daoris.Kernel;

namespace Daoris.Runtime;

public sealed partial class RuntimeService
{
    async Task ReplayAsync()
    {
        await handle.DeclareAndJoinAsync(Requests, Served, int.MaxValue, leases.Runtime, startAtCommit: true).ConfigureAwait(false);
        const string watch = "runtime.facts";
        var verbs = new List<Stored>();
        string[] recoverable = [Stop, Interrupt, Resume, ChangeLimit];
        long boot = 0;
        var through = await handle.DeclareAndJoinAsync(watch, [Kinds.Opened, .. SessionFact.Watched, .. recoverable], fromStart: true).ConfigureAwait(false);
        while (await handle.ReadThroughAsync(watch, through).ConfigureAwait(false) is { } read)
        {
            var m = read.Message.Message;
            if (m.Kind == Kinds.Opened)
            {
                if (read.Message.From is null) boot = read.Message.Seq;
            }
            else if (!recoverable.Contains(m.Kind)) Fold(SessionFact.Read(m), read.Message.Seq);
            else if (m.Request && m.Key is not null) verbs.Add(read.Message);
        }
        await LeaveAsync(watch).ConfigureAwait(false);
        var parentsFirst = table.Keys.OrderBy(id => table[id].RequestedAt).ToArray();
        // A new kernel follows the old Hal's drain or death. A new handle alone proves neither.
        // Dispatch across sessions before waiting for any retry. Only facts need parent order.
        var deadline = clock.GetUtcNow() + leases.Runtime;
        using (var recovery = new CancellationTokenSource(leases.Runtime, clock))
        {
            var pending = parentsFirst.SelectMany(id => table[id].Launches).Where(l => l.Seq > boot);
            await Task.WhenAll(pending.Select(l => EndLaunchAsync(l.Fact.Launch, recovery.Token, deadline))).ConfigureAwait(false);
        }
        foreach (var id in parentsFirst) await WriteAsync(Machine.Recover(table[id], table)).ConfigureAwait(false);
        foreach (var id in parentsFirst.Reverse())
        {
            var returns = table[id].Open.Values.Where(a => a.Child is not null).Select(a => Returned(table[a.Child!]));
            foreach (var result in returns.OfType<Input.Returned>().OrderBy(r => r.Seq))
                await WriteAsync(Machine.On(table[id], null, result)).ConfigureAwait(false);
        }
        foreach (var (seq, _, _, verb) in verbs)
        {
            var resume = ResumeTake(verb.Subject, new(seq, Requests));
            if ((await handle.CallAsync(resume).ConfigureAwait(false)).Resumed is { } held)
                await handle.Acknowledge(held.Receipt, Machine.Recovered(table[verb.Subject], verb)).ConfigureAwait(false);
        }
        foreach (var s in table.Values.OrderBy(s => s.QueuedAt).ThenBy(s => s.RequestedAt))
        {
            if (s.Ended && !s.Busy) continue;
            var active = !s.Inactive && !s.Listening;
            var prepare = active || s.Busy || s.Listening && s.NeedsConsumer;
            var life = living[s.Id] = new Life(stop.Token, prepare ? [Machine.Prepare(s)] : []);
            if (active) admission.Reserve(life);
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
