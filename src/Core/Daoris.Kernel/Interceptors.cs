using System.Collections.Immutable;

namespace Daoris.Kernel;

/// <summary>Interception (note 100): what stands between the gate and the bus. A message the gate allowed and somebody waits on, a request or a call, is held
/// for each intercepting group that reads its kind before it gets a read position. A member lets it on as it is, changes it, refuses it or answers it. A plain
/// send tells what has happened already, so a group can only follow it.</summary>
public static partial class Core
{
    /// <summary>The next group the message has yet to pass, none where it goes on to the bus. They stand in the order of the charter, a service's own before
    /// those of the consumers it opened, and only while a member is there. What an interceptor sends itself goes on from where it stands, so it can ask the
    /// service behind it, and two of them never answer each other in a circle. The kernel's verbs pass none: they are how a group is made, joined and left.</summary>
    static string? Interceptor(State s, Stored st)
    {
        if (Kinds.Verbs.Contains(st.Message.Kind)) return null;
        var standing = s.Groups.Values.Where(g => g.Intercepts && g.Reads(st.Message.Kind))
            .Select(g => (g.Name, Members: s.Joined.Where(j => j.Value.Contains(g.Name)).Select(j => j.Key).ToList()))
            .Where(g => g.Members.Count > 0).ToList();
        if (standing.Count == 0) return null;
        var line = standing.OrderBy(g => g.Members.Min(m => (Root(s, m), m))).ThenBy(g => g.Name, StringComparer.Ordinal).ToList();
        var sender = Chain(s, st.From!.Value).Select(c => c.Id).ToHashSet();
        var passed = s.Passed.GetValueOrDefault(st.Seq) ?? [];
        return line.Skip(line.FindLastIndex(g => g.Members.Exists(sender.Contains)) + 1).Select(g => g.Name).FirstOrDefault(name => !passed.Contains(name));
    }

    /// <summary>The service a consumer descends from, or itself.</summary>
    internal static long Root(State s, long id) => Chain(s, id) is [.., var root] ? root.Id : id;

    static Sent Offer(State s, Changes x, Stored st, string group, ImmutableArray<long> by, DateTimeOffset now)
    {
        var at = new Reading(group);
        if (s.Rows(at).IsEmpty && !s.Takes.Values.Any(t => t.Group == group)) s.Heard = s.Heard.SetItem(group, now);
        s.Timers = s.Timers.Remove(st.Seq);
        s.Held = s.Held.SetItem(st.Seq, st);
        s.Offers = s.Offers.SetItem(st.Seq, group);
        x.Offers.Add((st.Seq, group));
        Put(s, x, at, st.Seq, new Row(st.Seq));   // it has no read position yet: its sequence orders it among what the group has
        return Fact(x, st.Seq, now, "held", Verdict.Held, by, reason: $"{group} intercepts it", approved: Approvals(s, st.Seq));
    }

    /// <summary>The message waits for its interceptor no more. A take of it ends, and its token fires unless the taker itself settled it.</summary>
    static void Recall(State s, Changes x, long seq, DateTimeOffset now, long settled = 0)
    {
        if (!s.Offers.TryGetValue(seq, out var group)) return;
        s.Offers = s.Offers.Remove(seq);
        x.Offers.Add((seq, null));
        Clear(s, x, new(group), seq);
        foreach (var take in s.Takes.Values.Where(t => t.Offered && t.Seq == seq).ToList())
        {
            if (take.Receipt != settled) x.Fired.Add(take.Receipt);
            Untake(s, x, take, now);
        }
    }

    /// <summary>The message goes on past the group that had it. The gate judges it again, since it or the rules may have changed, and then the next interceptor
    /// has it or it gets its read position. A request's sender hears nothing until it ends; a call that asks nothing hears it may go.</summary>
    static void GoOn(State s, Changes x, long seq, DateTimeOffset now, long settled = 0)
    {
        var (group, waiting) = (s.Offers[seq], s.Held[seq]);
        Recall(s, x, seq, now, settled);
        s.Passed = s.Passed.SetItem(seq, (s.Passed.GetValueOrDefault(seq) ?? []).Add(group));
        var sent = Again(s, x, waiting, now, "released");
        if (sent.Verdict == Verdict.Admitted && !waiting.Message.Request) Notify(s, x, Kinds.Released, waiting, now, sent.Made);
    }

    /// <summary>Whatever waits, not begun, for a group that is gone or has stopped reading goes on as if the group had never stood there.</summary>
    static void GoPast(State s, Changes x, Func<string, bool> absent, DateTimeOffset now)
    {
        foreach (var (seq, group) in s.Offers.OrderBy(o => o.Key))
            if (s.Rows(new(group)).ContainsKey(seq) && absent(group)) GoOn(s, x, seq, now);
    }

    /// <summary>An interceptor is done with a message. Without an answer it goes on. With one it ends here, answered in place of whoever serves it.</summary>
    static Sent Settle(State s, Changes x, Take take, Message? answer, DateTimeOffset now)
    {
        if (answer is null)
        {
            GoOn(s, x, take.Seq, now, take.Receipt);
            return new Sent(take.Seq, Verdict.Admitted);
        }
        var waiting = s.Held[take.Seq];
        if (!waiting.Message.Request) return new Sent(take.Seq, Verdict.Denied, "only a request is answered: acknowledge it alone or refuse it");
        if (Shape(answer, now, answer: true) is { } wrong) return new Sent(take.Seq, Verdict.Denied, wrong);
        var reply = Record(s, x, take.Taker, answer with { About = waiting.From, Re = take.Seq }, now);
        Recall(s, x, take.Seq, now, take.Receipt);
        Forget(s, take.Seq);
        Tell(s, x, new Answer(take.Seq, reply, null, null, null), waiting.From, waiting.Message.Subject, now, recordEnding: true);
        Fact(x, take.Seq, now, "finished", Verdict.Admitted);
        return new Sent(reply.Seq, Verdict.Admitted);
    }

    /// <summary>A request goes on with another subject, attributes, text and body. What its sender wrote stays, and the change is recorded as the interceptor's
    /// own message. It is still the sender's act: what the sender may not send is no change, and the interceptor holds the message as it was. What the person
    /// approved was the earlier wording, so an approval does not carry over. An act its sender carries out itself has nothing to change here.</summary>
    static Sent Change(State s, Changes x, long consumer, long receipt, Message change, DateTimeOffset now)
    {
        if (Current(s, consumer, receipt) is not { Offered: true } take) return Stale;
        var waiting = s.Held[take.Seq];
        var carried = waiting.Message with { Subject = change.Subject, Attrs = change.Attrs, Text = change.Text, Body = change.Body };
        var wrong = !carried.Request ? "its sender carries it out as it wrote it: acknowledge it or refuse it"
            : change.Kind != carried.Kind ? "a change keeps the kind" : Shape(carried, now, resend: true);
        if (wrong is not null) return new Sent(take.Seq, Verdict.Denied, wrong);
        var changed = waiting with { Message = carried, Original = waiting.Written };
        if (Judge(s, changed, now) is { Judged: Judged.Denied } refusal) return new Sent(take.Seq, Verdict.Denied, Why(refusal));
        var own = Record(s, x, consumer, new Message(carried.Kind, carried.Subject)
            { Attrs = carried.Attrs, Text = carried.Text, Body = carried.Body, Re = take.Seq }, now);
        var sent = Fact(x, own.Seq, now, "allowed", Verdict.Admitted);
        x.Amended.Add((take.Seq, own.Seq));
        s.Held = s.Held.SetItem(take.Seq, changed);
        s.Approved = s.Approved.Remove(take.Seq);
        GoOn(s, x, take.Seq, now, receipt);
        return sent;
    }

    /// <summary>The message ends here, and its sender hears why.</summary>
    static Sent Refuse(State s, Changes x, long consumer, long receipt, string reason, DateTimeOffset now)
    {
        if (Current(s, consumer, receipt) is not { Offered: true } take) return Stale;
        var waiting = s.Held[take.Seq];
        Recall(s, x, take.Seq, now, receipt);
        EndWait(s, x, waiting, Kinds.Refused, now, $"{take.Group} refused it: {reason}", text: reason);
        return new Sent(take.Seq, Verdict.Admitted);
    }
}
