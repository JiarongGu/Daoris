using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Daoris.Kernel;

/// <summary>What the loop hands the core: a send through a handle (a call's among them, and whether a live object goes beside it), a read waiting, a taker
/// starting, acknowledging, giving back or renewing a take by its receipt, the takes and calls of a handle that detached (the loop's own), and time passing.</summary>
public abstract record Command
{
    public sealed record Send(long From, Message Message, bool Call = false, bool Attached = false) : Command;
    internal sealed record Withdraw(long From, string Key, long Owner, string? ForSubject) : Command;
    public sealed record Read(long Consumer, (string Watch, long Through)? Replay = null) : Command;
    public sealed record Start(long Consumer, long Receipt) : Command;
    public sealed record Ack(long Consumer, long Receipt, Message? Answer = null) : Command;
    public sealed record GiveBack(long Consumer, long Receipt, DateTimeOffset At) : Command;
    public sealed record Renew(long Consumer, long Receipt) : Command;
    public sealed record Cut(long Consumer, ImmutableArray<long> Takes, ImmutableArray<long> Calls) : Command;
    public sealed record Tick : Command;
}

/// <summary>What one command came to: what the batch writes; the result of a send or a receipt operation; the take a read made; and a
/// call's answer where it ends at once. A bounded read with no message either waits for the reset batch or has caught up.</summary>
public sealed record Outcome(Changes Changes, Sent? Sent, Take? Took = null, Answer? Answered = null, bool CaughtUp = false);

/// <summary>A take (D26): its receipt, which names it alone (none, 0, for a watching group's read, which takes nothing); its taker; the group it took from (none
/// where the message is about the taker) and the message's read position; whether it is a request's take, which only a taker's answer ends; the how-many-th
/// read it is; when its lease lapses unless renewed; and whether losing it interrupts the work.</summary>
public sealed record Take(long Receipt, long Taker, string? Group, long Pos, long Seq, bool Request, int Attempt, DateTimeOffset Until, bool Started)
{
    internal bool Recorded => Group is not null || Request;
}

/// <summary>Everything the kernel holds in memory: the consumers, rules and groups, the open requests, the rows each reading holds, the groups each consumer
/// joined, the takes and the calls waiting, what waits (a message held by its ask, a timer not yet due), the batch's keys, the last ids handed out, and
/// what the opener gave (the charter's firm rules, and the lease of a take of what is about one consumer). The loop reads it at the open, steps it through
/// <see cref="Core.Step"/> and rebuilds any readings whose cursors the batch reset once the batch is in the record.</summary>
public sealed class State
{
    public long LastSeq { get; set; }
    public long LastConsumer { get; set; }
    public long LastCondition { get; set; }
    public long LastPos { get; set; }
    public ImmutableDictionary<long, Consumer> Consumers { get; internal set; } = ImmutableDictionary<long, Consumer>.Empty;
    public Conditions Conditions { get; set; } = Conditions.None;
    public Conditions Firm { get; set; } = Conditions.None;
    /// <summary>How long a take of what is about one consumer holds unrenewed: the opener's. A group's takes hold the group's own.</summary>
    public TimeSpan Lease { get; set; }
    public ImmutableDictionary<string, Group> Groups { get; internal set; } = ImmutableDictionary<string, Group>.Empty;
    internal ImmutableHashSet<string> Replaying { get; set; } = [];
    public ImmutableDictionary<long, OpenRequest> Requests { get; internal set; } = ImmutableDictionary<long, OpenRequest>.Empty;
    /// <summary>The rows each reading holds by read position, none taken (a group's rebuilt after its cursor, beside what it gave back; what is
    /// about a consumer kept only in memory, since a consumer lives one run), the groups each consumer joined, the takes by their receipts, each until its
    /// taker acknowledges it or gives it back (a group's in its table of takes), and the callers waiting by send sequence: immutable, so the
    /// loop keeps them as they were before a batch the record refuses.</summary>
    public ImmutableDictionary<Reading, ImmutableSortedDictionary<long, Row>> Readings { get; set; } = ImmutableDictionary<Reading, ImmutableSortedDictionary<long, Row>>.Empty;
    public ImmutableDictionary<long, ImmutableHashSet<string>> Joined { get; set; } = ImmutableDictionary<long, ImmutableHashSet<string>>.Empty;
    public ImmutableDictionary<long, Take> Takes { get; set; } = ImmutableDictionary<long, Take>.Empty;
    public ImmutableDictionary<long, ImmutableHashSet<long>> Calls { get; set; } = ImmutableDictionary<long, ImmutableHashSet<long>>.Empty;
    public long LastTake { get; set; }
    public ImmutableDictionary<long, Stored> Held { get; internal set; } = ImmutableDictionary<long, Stored>.Empty;
    public ImmutableDictionary<long, Stored> Timers { get; internal set; } = ImmutableDictionary<long, Stored>.Empty;
    /// <summary>What each waiting message's asks already approved (`&lt;rule&gt;@&lt;level&gt;`, and `@&lt;level&gt;` for a level no rule allowed): judged again,
    /// it is asked only what is new.</summary>
    public ImmutableDictionary<long, ImmutableHashSet<string>> Approved { get; internal set; } = ImmutableDictionary<long, ImmutableHashSet<string>>.Empty;
    /// <summary>The waiting messages a live object goes beside, so each is checked again for its one possible reader when it is admitted: in memory only, as the
    /// objects are, and kept by the loop as it was before a batch the record refuses.</summary>
    public ImmutableHashSet<long> Beside { get; set; } = [];
    internal ImmutableDictionary<string, (Stored First, Sent Result)> Keys { get; set; } = ImmutableDictionary<string, (Stored, Sent)>.Empty;

    internal State Snapshot() => (State)MemberwiseClone();   // every collection, including the sets of approvals, is immutable

    internal void RemoveCaller(long seq, long consumer)
    {
        if (!Calls.TryGetValue(seq, out var callers)) return;
        var left = callers.Remove(consumer);
        Calls = left.IsEmpty ? Calls.Remove(seq) : Calls.SetItem(seq, left);
    }

    public static State From(Loaded l)
    {
        var s = new State
        {
            LastSeq = l.LastSeq, LastConsumer = l.LastConsumer, LastCondition = l.LastCondition, LastPos = l.LastPos, LastTake = l.LastTake,
            Conditions = new(l.Conditions), Groups = l.Groups.ToImmutableDictionary(g => g.Name, StringComparer.Ordinal),
            Consumers = l.Consumers.ToImmutableDictionary(a => a.Id), Requests = l.Requests.ToImmutableDictionary(r => r.Seq),
        };
        s.Restore([.. l.Groups.Where(g => !g.FromStart)], l.Admitted, l.Rows);
        s.Takes = l.Takes.ToImmutableDictionary(t => t.Receipt);
        var held = l.Requests.Select(r => r.Holds).OfType<long>().ToHashSet();
        foreach (var (w, approved) in l.Waiting)
        {
            if (held.Contains(w.Seq)) s.Held = s.Held.Add(w.Seq, w);
            else s.Timers = s.Timers.Add(w.Seq, w);
            if (approved is not null) s.Approved = s.Approved.Add(w.Seq, [.. approved.Split(',')]);
        }
        return s;
    }

    internal void Restore(IReadOnlyCollection<Group> groups, IReadOnlyList<(long Pos, long Seq, string Kind)> admitted,
        IReadOnlyList<(string Group, long Pos, Row Row)> givenBack)
    {
        foreach (var group in groups)
        {
            var matching = group.FromStart && groups.Count == 1
                ? admitted
                : admitted.Where(a => a.Pos > group.Cursor && group.Reads(a.Kind));
            var fresh = matching.Select(a => (a.Pos, Row: new Row(a.Seq)));
            var back = givenBack.Where(r => r.Group == group.Name).Select(r => (r.Pos, r.Row));
            var rows = fresh.Concat(back).ToImmutableSortedDictionary(r => r.Pos, r => r.Row);
            var at = new Reading(group.Name);
            Readings = rows.IsEmpty ? Readings.Remove(at) : Readings.SetItem(at, rows);
        }
    }

    internal ImmutableSortedDictionary<long, Row> Rows(Reading at) => Readings.GetValueOrDefault(at) ?? ImmutableSortedDictionary<long, Row>.Empty;

    internal void Put(Changes changes, Group group)
    {
        if (!group.FromStart || !Groups.ContainsKey(group.Name)) changes.Groups.Add(group);
        Groups = Groups.SetItem(group.Name, group);
    }

    internal bool Live(long id) => Consumers.TryGetValue(id, out var a) && a.Ended is null;

    /// <summary>The taking groups that read a kind.</summary>
    internal IEnumerable<Group> Taking(string kind) => Groups.Values.Where(g => !g.Watches && g.Reads(kind));

    /// <summary>The charter's members of this run, in the charter's order: the consumers the open made, the only ones with no parent.</summary>
    public IEnumerable<long> Members => Consumers.Values.Where(c => c.Parent is null && c.Ended is null).OrderBy(c => c.Id).Select(c => c.Id);

    /// <summary>Only a row that can be taken can carry an attachment or a give-back time.</summary>
    IEnumerable<Row> TakingRows => Readings.Where(p => p.Key.Group is not { } name || !Groups[name].Watches).SelectMany(p => p.Value.Values);

    internal bool Awaits(long seq) => Held.ContainsKey(seq) || Timers.ContainsKey(seq) || Requests.ContainsKey(seq) || TakingRows.Any(r => r.Seq == seq);

    /// <summary>When something next falls due: a timer, the deadline of a request no one has taken (a held request's among them), a take's lease, a rule's end
    /// (a step settles each of these, so one past is due at once), or a message given back that is not yet ready again (one ready waits only for its reader).</summary>
    public DateTimeOffset? NextDue(DateTimeOffset now) => Timers.Values.Select(t => t.Message.Due)
        .Concat(Requests.Values.Where(r => !r.Taken).Select(r => (DateTimeOffset?)r.Deadline)).Concat(Held.Values.Where(h => h.Message.Request).Select(h => h.Message.Deadline))
        .Concat(Takes.Values.Select(t => (DateTimeOffset?)t.Until))
        .Concat(Conditions.All.Select(c => c.Expires))
        .Concat(TakingRows.Select(r => r.NextAt).Where(t => t > now))
        .Where(t => t is not null).Min();
}

/// <summary>The kernel's logic, all of it in one pure function (design 52): <see cref="Step"/> reads and changes only the state it is given and returns what the
/// batch must write; it does no input or output, reads no clock and never throws for anything a sender wrote. The loop around it is thin.</summary>
public static partial class Core
{
    /// <summary>How long an ask waits where its rules say nothing.</summary>
    public static readonly TimeSpan AskWait = TimeSpan.FromDays(1);

    /// <summary>How deep a chain of consumers goes: the gate judges every level, so the chain is bounded where consumers are made.</summary>
    public const int Deepest = 32;

    /// <summary>The subject of the kernel's own broadcasts.</summary>
    const string Itself = "kernel";

    public static Outcome Step(State s, Command c, DateTimeOffset now)
    {
        var x = new Changes();
        Due(s, x, now);
        switch (c)
        {
            case Command.Send send:
                var sent = Send(s, x, send, now);
                return new(x, sent, Answered: send.Call ? Wait(s, send, sent) : null);
            case Command.Withdraw w: return new(x, Withdraw(s, x, w, now));
            case Command.Read read:
                if (!s.Live(read.Consumer)) return new(x, null);
                var took = Read(s, x, read, now);
                return new(x, null, took, CaughtUp: took is null && read.Replay is { } range && !s.Replaying.Contains(range.Watch));
            case Command.Start start: return new(x, StartTake(s, x, start.Consumer, start.Receipt, now));
            case Command.Ack ack: return new(x, Ack(s, x, ack.Consumer, ack.Receipt, ack.Answer, now));
            case Command.GiveBack back: return new(x, GiveBack(s, x, back.Consumer, back.Receipt, back.At, now));
            case Command.Renew renew: return new(x, Renew(s, x, renew.Consumer, renew.Receipt, now));
            case Command.Cut cut:
                Cut(s, x, cut, now);
                return new(x, null);
            default:
                return new(x, null);
        }
    }

    /// <summary>A committed start or a direct request can survive its taker for one lease. An already held take keeps its bound.</summary>
    public static Changes Open(State s, Charter charter, TimeSpan lease, DateTimeOffset now)
    {
        var x = new Changes();
        Apply(s, charter, lease);
        Emit(s, x, new Message(Kinds.Opened, Itself), now);
        bool Lost(Take t) => !t.Started || t.Group is { } group && !s.Groups[group].StartAtCommit
            || t.Request && s.Requests.GetValueOrDefault(t.Seq) is not { Keyed: true };
        Abandon(s, x, [.. s.Takes.Values.Where(Lost).OrderBy(t => t.Receipt)], "the kernel stopped while it was being carried out", now);
        foreach (var take in s.Takes.Values)
            if (!take.Recorded || take.Request && !s.Requests.ContainsKey(take.Seq)) Untake(s, x, take, now);
            else if (s.Live(take.Taker))
            {
                var held = take with { Until = now + Lease(s, take.Group) };
                s.Takes = s.Takes.SetItem(take.Receipt, held);
                x.Held.Add(held);
            }
        foreach (var a in s.Consumers.Values.Where(a => a.Ended is null).OrderBy(a => a.Id).ToList())
            if (s.Live(a.Id)) End(s, x, a.Id, null, now);
        foreach (var attrs in charter.Members) Put(s, x, new Consumer(++s.LastConsumer, null, attrs, now));
        return x;
    }

    /// <summary>Puts what the opener gave in force: the charter's rules (ids below zero, by their place in it, no setter), and the lease of a take of what is
    /// about one consumer.</summary>
    public static void Apply(State s, Charter charter, TimeSpan lease)
    {
        s.Lease = lease;
        var rules = charter.Rules.Select((c, i) => c with { Id = -1 - i, SetBy = null, Origin = "charter" }).ToList();
        if (rules.SelectMany(c => Gate.Validate(c)).ToList() is { Count: > 0 } wrong) throw new ArgumentException($"the charter's rules: {string.Join("; ", wrong)}");
        s.Firm = new Conditions(rules);
    }

    // ---- a send ----

    internal static Command.Send? Withdrawal(State s, long seq)
    {
        var request = s.Requests.GetValueOrDefault(seq);
        var waiting = s.Held.GetValueOrDefault(seq) ?? s.Timers.GetValueOrDefault(seq);
        if ((request?.Maker ?? waiting?.From) is not { } from) return null;
        return new(from, new Message(Kinds.Withdraw, request?.Subject ?? waiting!.Message.Subject) { Body = $$"""{"seq":{{seq}}}""" });
    }

    static Sent Withdraw(State s, Changes x, Command.Withdraw w, DateTimeOffset now)
    {
        if (!s.Keys.TryGetValue(w.Key, out var keyed) || Withdrawal(s, keyed.First.Seq) is not { } send)
            return new(0, Verdict.Admitted);
        if (send.From != w.From)
        {
            if (!keyed.First.Message.Request || w.ForSubject is not { } subject || s.Consumers.GetValueOrDefault(w.Owner) is not { Parent: null, Ended: null })
                return new(0, Verdict.Denied, "the send still waits under another maker");
            var act = new Message(Kinds.WithdrawFor, subject) { Attrs = Previous(s, send.From).With("seq", keyed.First.Seq) };
            if (Judge(s, new Stored(0, w.Owner, now, act), now).Judged != Judged.Allowed)
                return new(0, Verdict.Denied, "the unit cannot withdraw for this maker");
        }
        // The maker may have ended at open. Only this kernel-built withdrawal can still act as that maker.
        return Admit(s, x, Record(s, x, send.From, send.Message, now), false, now, immediate: true);
    }

    static Sent Send(State s, Changes x, Command.Send send, DateTimeOffset now)
    {
        var (from, m) = (send.From, send.Message);
        if (!s.Live(from)) return new Sent(0, Verdict.Denied, "the sender is not a live consumer");
        if (m.Key is { } key && s.Keys.TryGetValue(key, out var earlier))
        {
            if (Shape(m, now, resend: true) is { } error) return new Sent(0, Verdict.Denied, error);
            return Resend(s, x, from, earlier.First, earlier.Result, now);
        }
        var wrong = Shape(m, now);
        // what cannot be sent is written as its bare envelope only, so nothing malformed reaches the record
        var st = Record(s, x, from, wrong is not null ? new Message(m.Kind ?? "", m.Subject ?? "") { About = m.About, Key = m.Key } : m, now);
        var sent = wrong is null ? Admit(s, x, st, send.Attached, now, immediate: false) : Fact(x, st.Seq, now, "denied", Verdict.Denied, reason: wrong);
        return Remember(s, st, sent);
    }

    static Sent Resend(State s, Changes x, long from, Stored first, Sent result, DateTimeOffset now)
    {
        var decision = Judge(s, first with { From = from }, now);
        if (decision.Judged == Judged.Denied) return new(0, Verdict.Denied, Why(decision));
        var open = s.Requests.GetValueOrDefault(first.Seq);
        var maker = open?.Maker ?? first.From!.Value;
        if (maker == from || decision.Judged == Judged.Allowed && (open is null || s.Live(maker))) return result;
        if (!s.Live(maker) && first.Message.Request)
        {
            var rehome = new Message(Kinds.RequestRehome, first.Message.Subject) { Attrs = Previous(s, maker).With("seq", first.Seq) };
            var permission = Judge(s, new Stored(0, from, now, rehome), now);
            if (permission.Judged == Judged.Denied) return new(0, Verdict.Denied, Why(permission));
            if (permission.Judged == Judged.Allowed)
            {
                if (open is not null) Keep(s, x, open with { Maker = from });
                return result;
            }
        }
        return new(0, Verdict.Denied, "A resend cannot wait for approval. Send a new message with a new key.");
    }

    static Attrs Previous(State s, long id)
    {
        var attrs = Attrs.None;
        foreach (var (key, value) in s.Consumers[id].Attrs.All) attrs = attrs.With($"previous.{key}", value);
        return attrs;
    }

    static Sent Remember(State s, Stored st, Sent sent)
    {
        if (st.Message.Key is { } key) s.Keys = s.Keys.Add(key, (st, sent));
        return sent;
    }

    /// <summary>Keep the refusal as judged, even if an earlier member changed the rules.</summary>
    internal static Sent KeepRefusal(State s, Changes x, Command command, Outcome outcome, bool followsMember)
    {
        var before = s.LastCondition;
        s.LastCondition = Math.Max(before, x.LastCondition);
        var sent = outcome.Sent!;
        if (sent.Seq <= s.LastSeq) return sent;
        var message = outcome.Changes.Messages.Single(m => m.Seq == sent.Seq);
        var decision = outcome.Changes.Decisions.Single(d => d.Seq == sent.Seq);
        var undone = decision.By.Where(id => id > before).ToArray();
        if (undone.Length > 0)
            decision = decision with { Error = $"{decision.Error} (rule ids {string.Join(", ", undone)} were registered in the undone unit)" };
        if (decision.Outcome == "late" && command is Command.Ack ack)
        {
            var take = s.Takes[ack.Receipt];
            if (!s.Requests.ContainsKey(take.Seq)) Untake(s, x, take, message.At);
        }
        var m = message.Message;
        if (followsMember && m.Re > s.LastSeq) m = m with { Re = null };
        var kept = Record(s, x, message.From, m, message.At);
        x.Decisions.Add(decision with { Seq = kept.Seq });
        return Remember(s, kept, sent with { Seq = kept.Seq, Reason = decision.Error });
    }

    static Stored Record(State s, Changes x, long? from, Message m, DateTimeOffset now)
    {
        var st = new Stored(++s.LastSeq, from, now, m);
        x.Messages.Add(st);
        return st;
    }

    /// <summary>Wait on the original request. For a resend that no longer waits the writer supplies the recorded ending.</summary>
    static Answer? Wait(State s, Command.Send send, Sent sent)
    {
        if (sent.Verdict is Verdict.Denied or Verdict.Unread) return new(sent.Seq, null, Kinds.Refused, sent.Reason, null);
        var held = s.Held.TryGetValue(sent.Seq, out var message) && (send.Message.Key is null || message.KeyPending);
        if (!Waiting(s, sent.Seq) && !held) return new(sent.Seq, null, null, null, null, sent.Made);
        s.Calls = s.Calls.SetItem(sent.Seq, (s.Calls.GetValueOrDefault(sent.Seq) ?? []).Add(send.From));
        return null;
    }

    /// <summary>Whether a request is open or waits as a timer (a verb opens none).</summary>
    static bool Waiting(State s, long seq) =>
        s.Requests.ContainsKey(seq) || s.Timers.TryGetValue(seq, out var t) && t.Message.Request && !Kinds.Verbs.Contains(t.Message.Kind);

    /// <summary>A message about a consumer that ended is refused before it can be held or wait as a timer; a live object beside it needs exactly one possible
    /// reader, the consumer it is about or the one taking group that reads its kind (a watching group is never one), checked again when one held or scheduled
    /// is admitted; the gate decides the rest.</summary>
    static Sent Admit(State s, Changes x, Stored st, bool attached, DateTimeOffset now, bool immediate)
    {
        var m = st.Message;
        if (m.About is { } about && !s.Live(about)) return Unread(x, st, [], now);
        if (attached && Ambiguous(s, m)) return Fact(x, st.Seq, now, "denied", Verdict.Denied, reason: OneReader);
        var d = Judge(s, st, now);
        var sent = d.Judged switch
        {
            Judged.Denied => Fact(x, st.Seq, now, "denied", Verdict.Denied, d.By, reason: Why(d)),
            Judged.Asked when immediate => Fact(x, st.Seq, now, "denied", Verdict.Denied, d.By, reason: "a unit withdrawal cannot wait for approval"),
            Judged.Asked => Hold(s, x, st, d, now),
            _ => Pass(s, x, st, d.By, now, "allowed"),
        };
        if (attached && sent.Verdict is Verdict.Held or Verdict.Scheduled) s.Beside = s.Beside.Add(st.Seq);
        return sent;
    }

    const string OneReader = "what goes beside a message has exactly one possible reader: one consumer, or one taking group";

    /// <summary>Whether a broadcast has other than one possible reader of what goes beside it: one taking group that reads its kind.</summary>
    static bool Ambiguous(State s, Message m) => m.About is null && s.Taking(m.Kind).Count() != 1;

    /// <summary>What makes a sent message, or an answer, unsendable whatever the rules say.</summary>
    static string? Shape(Message m, DateTimeOffset now, bool answer = false, bool resend = false)
    {
        if (m.Kind is null || m.Subject is null || m.Body is null || m.Attrs is null) return "a message has a kind, a subject, a body and attributes";
        if (m.Kind.Length == 0 || m.Subject.Length == 0) return "a message has a kind and a subject";
        if (answer && (m.About is not null || m.Re is not null)) return "an answer names no one: the kernel makes it about its request's maker";
        if (m.Attrs.All.Any(a => !WellFormed(a.Value))) return "an attribute is a text, a finite number or a list of texts";
        if (Glob.Wild(m.Kind)) return "a kind is a name, never a glob";
        if (answer && (m.Request || m.Due is not null || m.Key is not null)) return "an answer ends its request, opens none and carries no key";
        if (m.Request && !resend && (m.Deadline is not { } d || d <= now)) return "a request carries a deadline still to come";
        if (m.Request && m.Due >= m.Deadline) return "a request comes due before its deadline";
        if (m.Kind == Kinds.Ask || m.Kind.StartsWith("kernel.", StringComparison.Ordinal) && (answer || !Kinds.Verbs.Contains(m.Kind)))
            return "the kernel's kinds are the kernel's: a sender sends only its verbs";
        if (Kinds.Verbs.Contains(m.Kind) && m.About is not null) return "a verb is about no consumer";
        return null;
    }

    static bool WellFormed(Value? v) => v switch
    {
        Value.Text t => t.V is not null,
        Value.Number n => double.IsFinite(n.V),
        Value.Texts l => !l.V.IsDefault && l.V.All(e => e is not null),
        _ => false,
    };

    /// <summary>The gate's decision on a sent message (a send always has its sender).</summary>
    static Decision Judge(State s, Stored st, DateTimeOffset now)
    {
        var m = st.Message;
        return Gate.Decide(new Request(Chain(s, st.From!.Value), m.Kind, m.Subject, Facts(s, m), now) { About = m.About },
            new Authority(s.Firm, s.Conditions, id => Chain(s, id)));
    }

    /// <summary>The consumer and then its parents, eldest last, every level of it (made no deeper than <see cref="Deepest"/>; a missing parent ends it, and a
    /// cycle, which no verb makes, is cut).</summary>
    static ImmutableArray<Consumer> Chain(State s, long from)
    {
        var chain = ImmutableArray.CreateBuilder<Consumer>();
        var id = (long?)from;
        while (id is { } i && s.Consumers.TryGetValue(i, out var a) && chain.All(p => p.Id != i))
        {
            chain.Add(a);
            id = a.Parent;
        }
        return chain.ToImmutable();
    }

    /// <summary>The attributes the gate reads: the sender's, and for a kernel verb the fields of its body over them (a list of texts among them), so the gate
    /// judges what the kernel will do; a join gains its group's kinds.</summary>
    static Attrs Facts(State s, Message m)
    {
        if (!Kinds.Verbs.Contains(m.Kind) || Body(m) is not { } body) return m.Attrs;
        if (m.Kind == Kinds.TakeResume && HeldTake(s, body) is { } held)
        {
            var facts = Previous(s, held.Taker).With("seq", held.Seq);
            return held.Group is { } nameOfGroup ? facts.With("group", nameOfGroup) : facts;
        }
        var attrs = m.Attrs;
        foreach (var (name, node) in body)
            attrs = node switch
            {
                JsonValue v => v.GetValueKind() switch
                {
                    JsonValueKind.String => attrs.With(name, v.GetValue<string>()),
                    JsonValueKind.Number => v.TryGetValue<double>(out var n) && double.IsFinite(n) ? attrs.With(name, n) : attrs,
                    JsonValueKind.True or JsonValueKind.False => attrs.With(name, v.GetValue<bool>() ? "true" : "false"),
                    _ => attrs,
                },
                JsonArray list when Texts(list) is { } texts => attrs.With(name, Value.List(texts)),
                _ => attrs,
            };
        if (m.Kind == Kinds.ConditionRegister && body["conditions"] is JsonArray set)
            attrs = attrs.With("effects", Value.List(set.Select(c => c is JsonObject o ? o["effect"]?.ToString() ?? "" : "").Distinct()));
        if (m.Kind == Kinds.GroupJoin && Text(body, "group") is { } joined && s.Groups.TryGetValue(joined, out var group)) attrs = attrs.With("kinds", Value.List(group.Kinds));
        return attrs;
    }

    static JsonObject? Body(Message m)
    {
        try { return JsonNode.Parse(m.Body) as JsonObject; }
        catch (JsonException) { return null; }
    }

    static string Why(Decision d) => d.Errors.Length > 0 ? string.Join("; ", d.Errors) : $"denied by rule {string.Join(", ", d.By)}";

    // ---- the way through: a timer waits, a verb is carried out, anything else gets its read position where it is read ----

    static Sent Pass(State s, Changes x, Stored st, ImmutableArray<long> by, DateTimeOffset now, string outcome)
    {
        if (st.Message.Due is { } at && at > now)
        {
            s.Timers = s.Timers.SetItem(st.Seq, st);
            return Fact(x, st.Seq, now, "scheduled", Verdict.Scheduled, by, approved: Approvals(s, st.Seq));
        }
        return Route(s, x, st, by, now, outcome);
    }

    /// <summary>The gate's admission gives a message its read position, and it waits no more: one about a live consumer is a row of what is about it alone; a
    /// broadcast is a row of each group that reads its kind. One about a consumer that ended while it waited, or a request no taking group reads, is unread;
    /// one held or scheduled with a live object beside it whose kind another taking group now reads is refused `ambiguous`; any other broadcast no group reads
    /// stays in the record.</summary>
    static Sent Route(State s, Changes x, Stored st, ImmutableArray<long> by, DateTimeOffset now, string outcome, Asked? ask = null)
    {
        var m = st.Message;
        var beside = s.Beside.Contains(st.Seq);
        Forget(s, st.Seq);
        if (beside && Ambiguous(s, m)) return Fact(x, st.Seq, now, "ambiguous", Verdict.Denied, by, reason: OneReader);
        if (Kinds.Verbs.Contains(m.Kind)) return Verb(s, x, st, by, now, outcome);
        Reading[] readers = m.About is { } about ? s.Live(about) ? [new(null, about)] : [] : [.. s.Groups.Values.Where(g => g.Reads(m.Kind)).Select(g => new Reading(g.Name))];
        if (m.About is not null && readers.Length == 0 || m.Request && m.About is null && !s.Taking(m.Kind).Any()) return Unread(x, st, by, now);
        var pos = ++s.LastPos;
        foreach (var at in readers) Put(s, x, at, pos, new Row(st.Seq));
        if (m.Request)
        {
            Keep(s, x, new OpenRequest(st.Seq, st.From, m.About, pos, m.Subject, m.Deadline!.Value, ask is null ? null : m.Re,
                ask?.Rules ?? [], ask?.Lacking ?? [], Keyed: m.Key is not null));
        }
        return Fact(x, st.Seq, now, outcome, Verdict.Admitted, by, pos: pos);
    }

    static Sent Unread(Changes x, Stored st, ImmutableArray<long> by, DateTimeOffset now) => Fact(x, st.Seq, now, "unread", Verdict.Unread, by,
        reason: st.Message.About is { } gone ? $"no live consumer {gone}" : $"no taking group reads {st.Message.Kind}");

    /// <summary>A row of a reading; a group's, once given back, written to its table of what it gave back.</summary>
    static void Put(State s, Changes x, Reading at, long pos, Row row)
    {
        s.Readings = s.Readings.SetItem(at, s.Rows(at).SetItem(pos, row));
        if (at.Group is { } g && row.Attempts > 0) x.Rows.Add((g, pos, row));
    }

    static void Clear(State s, Changes x, Reading at, long pos)
    {
        if (!s.Rows(at).TryGetValue(pos, out var row)) return;
        var left = s.Rows(at).Remove(pos);
        s.Readings = left.IsEmpty ? s.Readings.Remove(at) : s.Readings.SetItem(at, left);
        if (at.Group is { } g && row.Attempts > 0) x.Rows.Add((g, pos, null));
    }

    /// <summary>A message the kernel writes itself: it has no sender, is never judged, and gets its read position as any other. An ask holds the message its Re
    /// names.</summary>
    static Sent Emit(State s, Changes x, Message m, DateTimeOffset now, Asked? ask = null) =>
        Route(s, x, Record(s, x, null, m, now), [], now, "allowed", ask);

    /// <summary>Record the ending even without a caller or a live maker. Only a live maker gets a notice.</summary>
    static void Tell(State s, Changes x, Answer answer, long? maker, string subject, DateTimeOffset now, bool recordEnding)
    {
        var callers = s.Calls.GetValueOrDefault(answer.Seq);
        if (answer.Word != Kinds.Released || !Waiting(s, answer.Seq))
        {
            if (recordEnding)
            {
                x.Closed.Add(answer.Seq, answer);
                if (s.Timers.TryGetValue(answer.Seq, out var timer))
                    s.Timers = s.Timers.SetItem(answer.Seq, timer with { KeyPending = false });
            }
            if (callers is not null)
            {
                s.Calls = s.Calls.Remove(answer.Seq);
                foreach (var caller in callers) x.Answers.Add((caller, answer));
            }
        }
        if (maker is not { } id) return;
        if (!s.Live(id))
        {
            if (answer.Reply is { } reply) Fact(x, reply.Seq, now, "allowed", Verdict.Admitted);
            return;
        }
        var st = answer.Reply ?? Record(s, x, null, new Message(answer.Word!, subject) { About = id, Re = answer.Seq, Text = answer.Reason }, now);
        if (callers?.Contains(id) == true) Fact(x, st.Seq, now, "allowed", Verdict.Admitted);
        else Route(s, x, st, [], now, "allowed");
    }

    static void Notify(State s, Changes x, string kind, Stored about, DateTimeOffset now, long? made = null, string? text = null) =>
        Tell(s, x, new Answer(about.Seq, null, kind, text, null, made), about.From, about.Message.Subject, now,
            about.KeyPending || about.Message.Request && !Kinds.Verbs.Contains(about.Message.Kind));

    static Sent Fact(Changes x, long seq, DateTimeOffset now, string outcome, Verdict verdict, ImmutableArray<long> by = default, string? reason = null,
        string? approved = null, long? made = null, long? pos = null)
    {
        x.Decisions.Add(new DecisionRow(seq, now, outcome, by.IsDefault ? [] : by, approved, reason, made, pos));
        return new Sent(seq, verdict, reason, made);
    }

    // ---- asks: a held message, put in one `gate.ask`; released once its taker allows it, refused if it refuses ----

    /// <summary>A message held by one `gate.ask`, whose body shows the act (its kind, the consumer it is about, its subject, its sender, the attributes the gate
    /// read and its body) and what is asked of it: each rule asked with the level it stood at (`asked`), and the levels no rule allowed (`lacking`), so its
    /// reader may name an asked rule in an "always".</summary>
    static Sent Hold(State s, Changes x, Stored st, Decision d, DateTimeOffset now)
    {
        if (!s.Taking(Kinds.Ask).Any()) return Drop(s, x, st, "denied", now, $"it is asked and no taking group reads {Kinds.Ask}", d.By);
        s.Held = s.Held.SetItem(st.Seq, st);
        var sent = Fact(x, st.Seq, now, "held", Verdict.Held, d.By, approved: Approvals(s, st.Seq));
        var m = st.Message;
        var shown = new JsonObject
        {
            ["kind"] = m.Kind, ["about"] = m.About, ["subject"] = m.Subject, ["from"] = st.From, ["attrs"] = JsonNode.Parse(Facts(s, m).ToJson()), ["body"] = m.Body,
            ["asked"] = new JsonArray([.. d.Ask!.Rules.Select(p => (JsonNode?)new JsonObject { ["rule"] = p.Rule, ["level"] = p.Level })]),
            ["lacking"] = new JsonArray([.. d.Ask.Lacking.Select(l => (JsonNode?)l)]),
        }.ToJsonString();
        var held = Attrs.None.With("held.kind", m.Kind).With("held.from", st.From!.Value);
        if (m.About is { } about) held = held.With("held.about", about);
        var wait = now + (d.AskFor ?? AskWait);   // a request held is asked no longer than its own deadline, which ends it and its ask
        Emit(s, x, new Message(Kinds.Ask, m.Subject)
        {
            Request = true, Deadline = m.Request && m.Deadline < wait ? m.Deadline : wait, Re = st.Seq, Body = shown, Text = m.Text, Attrs = held,
        }, now, d.Ask);
        return sent;
    }

    /// <summary>An ask's answer, its `answer` refuse, once or always, ends the ask; the held message is refused, or released.</summary>
    static Sent Answer(State s, Changes x, Stored st, OpenRequest open, Take take, DateTimeOffset now)
    {
        var answer = (st.Message.Attrs["answer"] as Value.Text)?.V;
        if (answer is not ("refuse" or "once" or "always")) return Fact(x, st.Seq, now, "denied", Verdict.Denied, reason: "an ask is answered refuse, once or always");
        var held = open.Holds!.Value;
        var waiting = s.Held[held];
        var (carried, wrong) = Carried(st, open);
        if (wrong is not null) return Fact(x, st.Seq, now, "denied", Verdict.Denied, reason: wrong);
        Close(s, x, open.Seq, now, answered: take.Receipt, reply: st);
        Untake(s, x, take, now);
        var sent = Fact(x, st.Seq, now, "allowed", Verdict.Admitted);
        if (answer == "refuse")
        {
            Drop(s, x, waiting, "refused", now, $"its ask {open.Seq} was refused");
            Notify(s, x, Kinds.Refused, waiting, now, text: st.Message.Text);
            return sent;
        }
        var approved = s.Approved.GetValueOrDefault(held) ?? [];
        s.Approved = s.Approved.SetItem(held, approved.Union([.. open.Asking.Select(p => Approval(p.Rule, p.Level)), .. open.Lacking.Select(l => Approval(null, l))]));
        if (answer == "always") Always(s, x, st, open, waiting, carried);
        if (Again(s, x, waiting, now, "released") is { Verdict: Verdict.Admitted or Verdict.Scheduled } released)
            Notify(s, x, Kinds.Released, waiting, now, released.Made);
        return sent;
    }

    /// <summary>The rule an "always" carries in its body (`rule`), if any: it may answer only a rule its ask asked.</summary>
    static (Condition? Rule, string? Wrong) Carried(Stored st, OpenRequest open)
    {
        if (Body(st.Message)?["rule"] is not JsonObject node) return (null, null);
        Condition rule;
        try { rule = Rules.FromJson(node.ToJsonString(), 0); }
        catch (FormatException e) { return (null, $"the rule does not read: {e.Message}"); }
        if (Gate.Validate(rule) is { Length: > 0 } errors) return (null, string.Join("; ", errors));
        if (rule.Effect != Effect.Allow) return (null, "an answer adds an allow, never a deny or an ask");
        if (rule.Answers is { } a && !open.Asking.Any(p => p.Rule == a)) return (null, "an answer's rule answers only a rule its ask asked");
        return (rule, null);
    }

    /// <summary>"Always": the rule the answer carries, or else a grant discharging each rule its ask asked at the level it stood at, and the exact act for each
    /// level no rule allowed, all for the same sender. Each is set by the answerer, so an allow among them counts as far as the answerer holds the act.</summary>
    static void Always(State s, Changes x, Stored answer, OpenRequest open, Stored waiting, Condition? carried)
    {
        var by = answer.From!.Value;
        var origin = $"answer/{answer.Seq}";
        if (carried is not null)
        {
            Add(s, x, carried with { Id = ++s.LastCondition, SetBy = by, Origin = origin });
            return;
        }
        var sender = waiting.From!.Value;
        foreach (var (asked, level) in open.Asking)
            Add(s, x, new Condition(++s.LastCondition, Effect.Allow, Exactly(s, waiting.Message, level, sender)) { Answers = asked, SetBy = by, Origin = origin });
        foreach (var level in open.Lacking)
            Add(s, x, new Condition(++s.LastCondition, Effect.Allow, Exactly(s, waiting.Message, level, sender)) { SetBy = by, Origin = origin });
    }

    /// <summary>A rule for exactly the act its ask showed: its kind, the consumer it is about, its subject and every attribute, at one level, sent by one
    /// consumer.</summary>
    static Match Exactly(State s, Message m, long level, long sender) => new(m.Kind, [
        new Test("consumer.id", Op.Eq, Value.Of(level)), new Test("msg.sender", Op.Eq, Value.Of(sender)), new Test("msg.subject", Op.Eq, Value.Of(m.Subject)),
        .. m.About is { } about ? [new Test("msg.about", Op.Eq, Value.Of(about))] : Array.Empty<Test>(),
        .. Facts(s, m).All.Select(a => new Test("msg." + a.Key, Op.Eq, a.Value)),
    ]);

    /// <summary>A waiting message judged again under the rules now (Sol's re-check): one held that its ask allowed, or a timer come due. A deny stops it; what its
    /// asks already approved is not asked again, and anything new (a rule or a level added while it waited) is asked; else it goes on its way. Its sender is told
    /// where it is refused.</summary>
    static Sent Again(State s, Changes x, Stored st, DateTimeOffset now, string outcome)
    {
        s.Held = s.Held.Remove(st.Seq);
        s.Timers = s.Timers.Remove(st.Seq);
        var d = Unapproved(s, st.Seq, Judge(s, st, now));
        var sent = d.Judged == Judged.Denied ? Drop(s, x, st, "denied", now, Why(d), d.By)
            : d.Ask is not null ? Hold(s, x, st, d, now) : Pass(s, x, st, d.By, now, outcome);
        if (sent.Verdict is Verdict.Denied or Verdict.Unread) Notify(s, x, Kinds.Refused, st, now);
        return sent;
    }

    /// <summary>The part of an ask a waiting message's asks have not approved yet, none where they approved it all.</summary>
    static Decision Unapproved(State s, long seq, Decision d)
    {
        if (d.Ask is not { } ask) return d;
        var approved = s.Approved.GetValueOrDefault(seq) ?? [];
        var fresh = new Asked([.. ask.Rules.Where(p => !approved.Contains(Approval(p.Rule, p.Level)))], [.. ask.Lacking.Where(l => !approved.Contains(Approval(null, l)))]);
        return d with { Ask = fresh.Rules.Length + fresh.Lacking.Length > 0 ? fresh : null };
    }

    /// <summary>What an answer approves, one at a time: a rule at the level it stood at, or a level no rule allowed.</summary>
    static string Approval(long? rule, long level) => $"{rule}@{level}";

    static string? Approvals(State s, long seq) =>
        s.Approved.TryGetValue(seq, out var approved) ? string.Join(",", approved.Order(StringComparer.Ordinal)) : null;

    /// <summary>A message held, or a timer, ended without its admission: its ask closed, what it waited with forgotten, and the decision recorded.</summary>
    static Sent Drop(State s, Changes x, Stored waiting, string outcome, DateTimeOffset now, string reason, ImmutableArray<long> by = default)
    {
        foreach (var r in s.Requests.Values.Where(r => r.Holds == waiting.Seq).ToList()) Close(s, x, r.Seq, now);
        Forget(s, waiting.Seq);
        return Fact(x, waiting.Seq, now, outcome, Verdict.Denied, by, reason: reason);
    }

    /// <summary>A message admitted or ended waits no more: it is held or a timer no more, and what it waited with (what its asks approved, the live object
    /// beside it) is forgotten. The one place a waiting message's state goes.</summary>
    static void Forget(State s, long seq)
    {
        s.Held = s.Held.Remove(seq);
        s.Timers = s.Timers.Remove(seq);
        s.Approved = s.Approved.Remove(seq);
        s.Beside = s.Beside.Remove(seq);
    }

    /// <summary>A request ends, owed no more where it waits: its rows go from every reading. Each take of it but the one whose answer ended it ends without its
    /// taker's answer: its token fires, and its taker is told, so an act no one waits for can stop, save the takes going with it (<see cref="Abandon"/>); the
    /// notice is its take's, read by no read and never ending a call, so a taker that also calls on the request has its call end by the answer or its own word
    /// as maker. A take lasts, and holds its place in its group's limit, until its taker acknowledges it or gives it back.</summary>
    static void Close(State s, Changes x, long seq, DateTimeOffset now, string word = Kinds.Ended, long answered = 0, Stored? reply = null,
        IReadOnlyList<Take>? going = null)
    {
        if (!s.Requests.TryGetValue(seq, out var r)) return;
        s.Requests = s.Requests.Remove(seq);
        foreach (var at in r.About is { } about ? new[] { new Reading(null, about) } : [.. s.Groups.Keys.Select(g => new Reading(g))]) Clear(s, x, at, r.Pos);
        foreach (var take in s.Takes.Values.Where(t => t.Seq == seq && t.Receipt != answered).OrderBy(t => t.Receipt).ToList())
        {
            x.Fired.Add(take.Receipt);
            if (going?.Any(t => t.Receipt == take.Receipt) == true) continue;
            if (s.Live(take.Taker))
                Fact(x, Record(s, x, null, new Message(Kinds.Ended, r.Subject) { About = take.Taker, Re = seq }, now).Seq, now, "allowed", Verdict.Admitted);
            else Untake(s, x, take, now);
        }
        Tell(s, x, new Answer(seq, reply, reply is null ? word : null, null, null), r.Maker, r.Subject, now, recordEnding: true);
    }

    // ---- time ----

    /// <summary>What has fallen due, first in every step, so expiry and lapse come before anything that would reach them, and in the order it fell due, the
    /// earliest time first, so a late step settles it as steps on time would have, each recorded now. At each time: a request no one took by it times out,
    /// one held (its ask taken or not) or waiting as a timer among them. Leases lapse together and any deadlines they restore apply before
    /// rules expire and timers fire. Each time settles everything due by it, and the clock is the earliest left, so the times only rise.</summary>
    static void Due(State s, Changes x, DateTimeOffset now)
    {
        for (var due = s.NextDue(now); due <= now; due = s.NextDue(now))
        {
            void ExpireUntaken()
            {
                foreach (var r in s.Requests.Values.Where(r => !r.Taken && r.Deadline <= due).OrderBy(r => r.Seq).ToList())
                    if (s.Requests.ContainsKey(r.Seq)) TimeOut(s, x, r, now);
            }
            ExpireUntaken();
            foreach (var w in s.Held.Values.Concat(s.Timers.Values).Where(w => w.Message.Request && w.Message.Deadline <= due).OrderBy(w => w.Seq).ToList())
            {
                Drop(s, x, w, "timed_out", now, "its deadline passed while it waited");
                Notify(s, x, Kinds.TimedOut, w, now);
            }
            var lapsed = s.Takes.Values.Where(t => t.Until <= due).OrderBy(t => t.Receipt).ToList();
            Abandon(s, x, lapsed, "its lease lapsed", now);
            if (lapsed.Any(t => t.Request && !t.Started)) ExpireUntaken();
            foreach (var c in s.Conditions.All.Where(c => c.Expires <= due).ToList()) Remove(s, x, c.Id, now);
            foreach (var t in s.Timers.Values.Where(t => t.Message.Due <= due).OrderBy(t => t.Seq).ToList())
                if (s.Timers.ContainsKey(t.Seq)) Again(s, x, t, now, "fired");   // unless one due before it withdrew it or ended its sender
        }
    }

    /// <summary>A request no one took by its deadline ends: an ask with the message it holds, any other told to its maker.</summary>
    static void TimeOut(State s, Changes x, OpenRequest r, DateTimeOffset now)
    {
        Close(s, x, r.Seq, now, Kinds.TimedOut);
        if (r.Holds is { } held && s.Held.TryGetValue(held, out var waiting))
        {
            Drop(s, x, waiting, "timed_out", now, "no answer by the deadline");
            Notify(s, x, Kinds.TimedOut, waiting, now);
        }
    }

    // ---- reads and takes ----

    /// <summary>What a consumer may read now, in read-position order: of what is about it and of each group it joined, the first row whose time has come; of a
    /// taking group, a new one only while its takes and what it gave back are fewer than its limit. A replay reads its watch alone.</summary>
    public static IEnumerable<(Reading At, long Pos, Row Row)> Readable(State s, long consumer, DateTimeOffset now, (string Watch, long Through)? replay = null)
    {
        (Reading At, long Pos, Row Row) First(Reading at, bool room) =>
            s.Rows(at).FirstOrDefault(p => !(p.Value.NextAt > now) && (room || p.Value.Attempts > 0)) is { Value: { } row } p ? (at, p.Key, row) : default;
        var joined = s.Joined.GetValueOrDefault(consumer) ?? [];
        if (replay is { } range)
        {
            if (!joined.Contains(range.Watch) || !s.Groups[range.Watch].FromStart || s.Replaying.Contains(range.Watch)) return [];
            var next = First(new(range.Watch), true);
            return next.Row is not null && next.Pos <= range.Through ? [next] : [];
        }
        if (s.Replaying.Overlaps(joined)) return [];
        var groups = joined.Select(name => s.Groups[name]).Select(g => First(new(g.Name),
            g.Watches || s.Takes.Values.Count(t => t.Group == g.Name) + s.Rows(new(g.Name)).Values.Count(r => r.Attempts > 0) < g.Limit));
        return groups.Prepend(First(new(null, consumer), true)).Where(p => p.Row is not null).OrderBy(p => p.Pos).ThenBy(p => p.At.Group, StringComparer.Ordinal);
    }

    /// <summary>A watch only advances its cursor. Any real take stops the request's deadline, even before work starts.</summary>
    static Take? Read(State s, Changes x, Command.Read read, DateTimeOffset now)
    {
        var consumer = read.Consumer;
        if (Readable(s, consumer, now, read.Replay).FirstOrDefault() is not (var at, var pos, { } row)) return null;
        var group = at.Group is { } name ? s.Groups[name] : null;
        Clear(s, x, at, pos);
        if (group is not null && pos > group.Cursor) s.Put(x, group with { Cursor = pos });
        if (group is { Watches: true }) return new Take(0, consumer, group.Name, pos, row.Seq, false, 1, now, Started: false);
        var open = s.Requests.GetValueOrDefault(row.Seq);
        var take = new Take(++s.LastTake, consumer, at.Group, pos, row.Seq, open is not null, row.Attempts + 1,
            now + (group?.Lease ?? s.Lease), Started: group?.StartAtCommit != true);
        if (open is { Taken: false }) Mark(s, x, open with { Taken = true }, now, take.Started ? "started" : "taken");
        else if (open is not null && take.Started && !s.Takes.Values.Any(t => t.Seq == take.Seq && t.Started))
            Fact(x, take.Seq, now, "started", Verdict.Admitted);
        s.Takes = s.Takes.SetItem(take.Receipt, take);
        x.Taken.Add(take);
        return take;
    }

    static void Keep(State s, Changes x, OpenRequest r)
    {
        s.Requests = s.Requests.SetItem(r.Seq, r);
        x.Opened.Add(r);
    }

    static void Mark(State s, Changes x, OpenRequest r, DateTimeOffset now, string outcome)
    {
        Keep(s, x, r);
        Fact(x, r.Seq, now, outcome, Verdict.Admitted);
    }

    static readonly Sent Stale = new(0, Verdict.Denied, "not a take this consumer holds");

    /// <summary>The take a receipt names, where it is the consumer's: any other changes nothing.</summary>
    static Take? Current(State s, long consumer, long receipt) => s.Takes.TryGetValue(receipt, out var t) && t.Taker == consumer && s.Live(consumer) ? t : null;

    static Sent StartTake(State s, Changes x, long consumer, long receipt, DateTimeOffset now)
    {
        if (Current(s, consumer, receipt) is not { } take) return Stale;
        if (take.Started) return new Sent(take.Seq, Verdict.Denied, "the take has already started");
        if (take.Request && !s.Requests.ContainsKey(take.Seq)) return new Sent(take.Seq, Verdict.Denied, "the request is not open");
        s.Takes = s.Takes.SetItem(receipt, take with { Started = true });
        x.Started.Add(receipt);
        return take.Request ? Fact(x, take.Seq, now, "started", Verdict.Admitted) : new Sent(take.Seq, Verdict.Admitted);
    }

    /// <summary>A taker acknowledges its take, ending it. A request taken is acknowledged with its answer, which ends it answered and is about its maker, `re`
    /// the request (an ask's, refuse, once or always), refused late where the request already ended; anything else with none.</summary>
    static Sent Ack(State s, Changes x, long consumer, long receipt, Message? answer, DateTimeOffset now)
    {
        if (Current(s, consumer, receipt) is not { } take) return Stale;
        var open = s.Requests.GetValueOrDefault(take.Seq);
        if (answer is null)
        {
            if (open is not null) return new Sent(take.Seq, Verdict.Denied, "acknowledging an open request requires its answer");
            Untake(s, x, take, now);
            return new Sent(take.Seq, Verdict.Admitted);
        }
        if (!take.Request) return new Sent(take.Seq, Verdict.Denied, "only a request is answered");
        var wrong = Shape(answer, now, answer: true);
        var st = Record(s, x, consumer, wrong is not null ? new Message(answer.Kind ?? "", answer.Subject ?? "") { Re = take.Seq }
            : answer with { About = open?.Maker, Re = take.Seq }, now);
        if (wrong is not null) return Fact(x, st.Seq, now, "denied", Verdict.Denied, reason: wrong);
        if (open is null)
        {
            Untake(s, x, take, now);
            return Fact(x, st.Seq, now, "late", Verdict.Denied, reason: "the request is not open");
        }
        if (open.Holds is not null) return Answer(s, x, st, open, take, now);
        Close(s, x, open.Seq, now, answered: take.Receipt, reply: st);
        Untake(s, x, take, now);
        Fact(x, open.Seq, now, "finished", Verdict.Admitted);
        return new Sent(st.Seq, Verdict.Admitted);
    }

    /// <summary>A taker gives a message back with the time to read it again: a row again of its reading where it still waits (anything but a request that
    /// ended), read next no sooner than that time, its attempts counted; a request is untaken, its deadline holding again, only once no take holds it.</summary>
    static Sent GiveBack(State s, Changes x, long consumer, long receipt, DateTimeOffset at, DateTimeOffset now)
    {
        if (Current(s, consumer, receipt) is not { } take) return Stale;
        if (take.Started && take.Group is { } group && s.Groups[group].StartAtCommit)
            return new Sent(take.Seq, Verdict.Denied, "the take has already started");
        ReturnTake(s, x, take, at, now);
        return new Sent(take.Seq, Verdict.Admitted);
    }

    static void ReturnTake(State s, Changes x, Take take, DateTimeOffset at, DateTimeOffset now)
    {
        Untake(s, x, take, now);
        x.GivenBack.Add(take.Receipt);
        var request = s.Requests.GetValueOrDefault(take.Seq);
        if (take.Request && request is null) return;

        var reading = take.Group is { } group ? new Reading(group) : new Reading(null, take.Taker);
        Put(s, x, reading, take.Pos, new Row(take.Seq, take.Attempt, at));
        if (request is not null && !s.Takes.Values.Any(t => t.Seq == request.Seq))
            Mark(s, x, request with { Taken = false }, now, "given_back");
    }

    static TimeSpan Lease(State s, string? group) => group is null ? s.Lease : s.Groups[group].Lease;

    static Sent Renew(State s, Changes x, long consumer, long receipt, DateTimeOffset now)
    {
        if (Current(s, consumer, receipt) is not { } take) return Stale;
        s.Takes = s.Takes.SetItem(receipt, take with { Until = now + Lease(s, take.Group) });   // in memory only: a renewal writes nothing
        return new Sent(take.Seq, Verdict.Admitted);
    }

    /// <summary>A take ends (acknowledged, given back or abandoned): it holds its place in its group's limit no more.</summary>
    static void Untake(State s, Changes x, Take take, DateTimeOffset now)
    {
        if (!s.Live(take.Taker))
            foreach (var resume in s.Held.Values.Where(w => w.Message.Kind == Kinds.TakeResume
                && Body(w.Message) is { } body && HeldTake(s, body) == take).OrderBy(w => w.Seq))
            {
                Drop(s, x, resume, "cancelled", now, "the take is no longer held");
                Notify(s, x, Kinds.Ended, resume, now);
            }
        s.Takes = s.Takes.Remove(take.Receipt);
        x.Untaken.Add(take);
    }

    /// <summary>The takes and calls of a handle that detached while its consumer lives, as they were when it detached: ended as its taker's going ends them,
    /// together (one whose lease lapsed went already, as lapsed).</summary>
    static void Cut(State s, Changes x, Command.Cut cut, DateTimeOffset now)
    {
        Abandon(s, x, [.. cut.Takes.Select(receipt => Current(s, cut.Consumer, receipt)).OfType<Take>()], "its taker's handle detached", now);
        foreach (var seq in cut.Calls) s.RemoveCaller(seq, cut.Consumer);
    }

    /// <summary>The takes whose taker went, together: one whose lease lapsed, or every one its handle, its consumer or the kernel held as it went. An unstarted
    /// take goes back. A started take interrupts its request. Anything else ends in its reading alone: the
    /// decision on its message says so, naming the group, which never reads it again (or the consumer it was about), while another group that reads it reads
    /// its own; and it is announced. A take of a request that ended already ends with nothing more: its taker was told the end, or it went with the take that
    /// ended it and was announced with it.</summary>
    static void Abandon(State s, Changes x, IReadOnlyList<Take> going, string reason, DateTimeOffset now)
    {
        foreach (var take in going)
        {
            if (!take.Started)
            {
                if (take.Request && s.Requests.ContainsKey(take.Seq)) x.Fired.Add(take.Receipt);
                ReturnTake(s, x, take, now, now);
                continue;
            }
            if (s.Requests.TryGetValue(take.Seq, out var r)) Interrupt(s, x, r, now, reason, going);
            else if (!take.Request)
            {
                Fact(x, take.Seq, now, "interrupted", Verdict.Denied, reason: take.Group is { } g ? $"its take in group {g}: {reason}" : reason);
                Announce(s, x, take.Seq, take.Group, now);
            }
            Untake(s, x, take, now);
        }
    }

    /// <summary>An act whose taker went (the kernel stopped, or its taker went): closed, owed no more, recorded as interrupted, its maker told, and announced
    /// for each group whose started take of it went (once, with none, where it was about its taker); its other takers are told it ended; an ask's held message is
    /// refused, since no one allowed it.</summary>
    static void Interrupt(State s, Changes x, OpenRequest r, DateTimeOffset now, string reason, IReadOnlyList<Take> going)
    {
        Close(s, x, r.Seq, now, Kinds.Interrupted, going: going);
        Fact(x, r.Seq, now, "interrupted", Verdict.Denied, reason: reason);
        var interrupted = going.Where(t => t.Seq == r.Seq && t.Started);
        foreach (var group in interrupted.Select(t => t.Group).DefaultIfEmpty())
            Announce(s, x, r.Seq, group, now);
        if (r.Holds is not { } held || !s.Held.TryGetValue(held, out var waiting)) return;
        Drop(s, x, waiting, "refused", now, $"its ask {r.Seq} was interrupted");
        Notify(s, x, Kinds.Refused, waiting, now);
    }

    /// <summary>The kernel's broadcast of an interrupted take, `re` its message and `group` the group it was taken from (none where it was about its taker),
    /// for whoever puts the work on the bus again: that is policy, never the kernel's.</summary>
    static void Announce(State s, Changes x, long seq, string? group, DateTimeOffset now) =>
        Emit(s, x, new Message(Kinds.Interrupted, Itself) { Re = seq, Attrs = group is null ? Attrs.None : Attrs.None.With("group", group) }, now);
}
