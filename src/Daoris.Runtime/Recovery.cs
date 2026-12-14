using System.Collections.Immutable;
using Daoris.Kernel;
using static Daoris.Runtime.SessionState;

namespace Daoris.Runtime;

public sealed partial class RuntimeService
{
    async Task ReplayAsync()
    {
        await handle.DeclareAndJoinAsync(Requests, Served, int.MaxValue, leases.Runtime, startAtCommit: true).ConfigureAwait(false);
        const string watch = "runtime.facts";
        var verbs = new List<Stored>();
        string[] recoverable = [Stop, Interrupt, Resume, ChangeLimit];
        var through = await handle.DeclareAndJoinAsync(watch, [.. SessionFact.Watched, .. recoverable], fromStart: true).ConfigureAwait(false);
        while (await handle.ReadThroughAsync(watch, through).ConfigureAwait(false) is { } read)
        {
            var m = read.Message.Message;
            if (!recoverable.Contains(m.Kind)) Fold(SessionFact.Read(m), read.Message.Seq);
            else if (m.Request && m.Key is not null) verbs.Add(read.Message);
        }
        await LeaveAsync(watch).ConfigureAwait(false);
        var parentsFirst = table.Keys.OrderBy(id => table[id].RequestedAt).ToArray();
        foreach (var id in parentsFirst)
            await WriteAsync(Machine.Recover(table[id], table)).ConfigureAwait(false);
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
        if (fact is SessionFact.Used && seq <= before!.UsageSeq) return;
        if (fact is SessionFact.TurnEnded { Reason: "limited" }) before = BeforeEnd(before!);
        var session = Session.Fold(before, fact, seq);
        Measure(before, session, fact, seq);
        table = table.SetItem(fact.Session, session);
    }

    ImmutableDictionary<string, Session> Table()
    {
        lock (gate) return table;
    }
}

public static partial class Machine
{
    static string ParentFailure(Parent parent) => $"parent session {parent.Session} ended or stopped";

    internal static Message Recovered(Session s, Message verb) => s.State == Stopped && (verb.Kind == RuntimeService.Stop
        || verb.Kind == RuntimeService.ChangeLimit && s.LimitChanged && s.OnLimit is { } recorded
            && RuntimeService.ReadSteps(verb) is { } requested && recorded.SequenceEqual(requested))
        ? new(RuntimeService.CarriedOut, s.Id) : RuntimeService.Refusal(verb, "the runtime stopped before completing it");

    /// <summary>A lost run has no driver to call and no consumer to release.</summary>
    internal static Step Recover(Session s, IReadOnlyDictionary<string, Session> sessions)
    {
        var lost = new Step([.. Closed(s, new SessionFact.RunClosed(s.Id, s.Run, "lost"))], []);
        s = lost.After(s);
        if (s.Ended) return lost;
        if (HandBack(s) is { } close) return HandedBack(s, null, [.. lost.Written], close);
        if (s.Parent is { } parent)
        {
            var owner = sessions[parent.Session];
            if (owner.Inactive) return Fail(s, null, ParentFailure(parent), before: [.. lost.Written]);
            if (!owner.Open.ContainsKey(parent.Act)) return Fail(s, null, "the parent act already ended", before: [.. lost.Written]);
        }
        if (s.State == Stopped) return lost;
        if (s.TakenQuestion is { Work.Group: not null } offer && s.Waiting.Contains(offer.Entry.N))
            return Write(s, [.. lost.Written], WaitingOnPerson, []);
        if (s.State is Working or Acting && s.Runs.LastOrDefault()?.Summary is not null)
            return Write(s, [.. lost.Written], s.Waiting.IsEmpty ? WaitingOnPerson : Starting, []);
        return s.Cuts > 0 && !s.Continuing ? new([.. lost.Written, Continue(s)], []) : lost;
    }
}
