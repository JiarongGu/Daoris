using System.Collections.Immutable;
using Daoris.Kernel;

namespace Daoris.Runtime;

public sealed partial class RuntimeService
{
    async Task ReplayAsync()
    {
        await writes.RetryAsync(() => handle.DeclareAndJoinAsync(Requests, Served, int.MaxValue, leases.Runtime, startAtCommit: true)).ConfigureAwait(false);
        const string watch = "runtime.facts";
        var verbs = new List<(Stored, Asked?)>();
        string[] recoverable = [Stop, Interrupt, Resume, ChangeLimit];
        long boot = 0;
        var through = await writes.RetryAsync(() =>
            handle.DeclareAndJoinAsync(watch, [Kinds.Opened, .. SessionFact.Watched, .. recoverable], fromStart: true)).ConfigureAwait(false);
        while (await handle.ReadThroughAsync(watch, through).ConfigureAwait(false) is { } read)
        {
            var m = read.Message.Message;
            if (m.Kind == Kinds.Opened)
            {
                if (read.Message.From is null) boot = read.Message.Seq;
            }
            else if (recoverable.Contains(m.Kind))
            {
                if (m.Request && m.Key is not null) verbs.Add((read.Message, null));
            }
            else Fold(SessionFact.Read(m), read.Message.Seq);
        }
        await LeaveAsync(watch).ConfigureAwait(false);
        await RecoverAsync([.. table.Keys.OrderBy(id => table[id].RequestedAt)], verbs, boot).ConfigureAwait(false);
    }

    // The same passes over the whole table at open or over one dead life.
    async Task RecoverAsync(string[] ids, IEnumerable<(Stored, Asked?)> verbs, long boot = 0, Life? previous = null)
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
        foreach (var (request, ask) in verbs)
        {
            var verb = request.Message;
            var held = ask?.Read ?? (await writes.RetryAsync(() => handle.CallAsync(
                ResumeTake(verb.Subject, new(request.Seq, Requests)), cancel: until), until, deadline).ConfigureAwait(false)).Resumed;
            if (held is null) continue;
            var s = Table().GetValueOrDefault(verb.Subject);
            var accepted = s?.Accepted(request) == true;
            if (accepted && s!.HasChildren && ask is not null) { living[s.Id].Hold(ask); continue; }
            var reply = accepted ? new Message(CarriedOut, verb.Subject) : Refusal(verb, "the runtime stopped before completing it");
            await writes.RetryAsync(() => handle.Acknowledge(held.Receipt, reply), until, deadline).ConfigureAwait(false);
            ask?.Renewal.Dispose();
        }
        foreach (var s in ids.Select(id => Table()[id]).OrderBy(s => s.QueuedAt).ThenBy(s => s.RequestedAt))
        {
            if (previous is null && s.Ended && !s.Busy) continue;
            var life = previous is null ? living[s.Id] = new Life(stop.Token) : living[s.Id];
            if (previous is not null) life.Inherit(previous);
            var active = !s.Inactive && !s.Listening;
            if (active) admission.Reserve(life, previous: previous);
            else if (previous is not null) admission.Leave(previous);
            if (active || s.Busy || s.Listening && s.NeedsConsumer) life.Seed(Machine.Prepare(s));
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
