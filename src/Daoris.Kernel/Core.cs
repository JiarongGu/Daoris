using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Daoris.Kernel;

/// <summary>What the loop hands the core: a send through a handle (a call's among them, and whether a live object goes beside it), a read waiting, a taker
/// acknowledging, giving back or renewing a take by its receipt, the takes and calls of a handle that detached (the loop's own), and time passing.</summary>
public abstract record Command
{
    public sealed record Send(long From, Message Message, bool Call = false, bool Attached = false) : Command;
    public sealed record Read(long Consumer) : Command;
    public sealed record Ack(long Consumer, long Receipt, Message? Answer = null) : Command;
    public sealed record GiveBack(long Consumer, long Receipt, DateTimeOffset At) : Command;
    public sealed record Renew(long Consumer, long Receipt) : Command;
    public sealed record Cut(long Consumer, ImmutableArray<long> Takes, ImmutableArray<long> Calls) : Command;
    public sealed record Tick : Command;
}

/// <summary>What one command came to: what the batch writes; the answer of a send, an acknowledgement, a give-back or a renewal; the take a read made; and a
/// call's answer where it ends at once.</summary>
public sealed record Outcome(Changes Changes, Sent? Sent, Take? Took = null, Answer? Answered = null);

/// <summary>A take (D26): its receipt, which names it alone (none, 0, for a watching group's read, which takes nothing); its taker; the group it took from (none
/// where the message is about the taker) and the message's read position; whether it is a request's take, which only a taker's answer ends; the how-many-th
/// read it is; and when its lease lapses unless renewed.</summary>
public sealed record Take(long Receipt, long Taker, string? Group, long Pos, long Seq, bool Request, int Attempt, DateTimeOffset Until)
{
    public Reading At => new(Group, Group is null ? Taker : 0);
}

/// <summary>Everything the kernel holds in memory: the consumers, rules and groups, the open requests, the rows each reading holds, the groups each consumer
/// joined, the takes and the calls waiting, what waits (a message held by its ask, a timer not yet due), the keys of sends, the last ids handed out, and
/// what the opener gave (the charter's firm rules, and the lease of a take of what is about one consumer). Read from the record at the open; changed only by
/// <see cref="Core.Step"/>, whose changes the loop writes in the same batch.</summary>
public sealed class State
{
    public long LastSeq { get; set; }
    public long LastConsumer { get; set; }
    public long LastCondition { get; set; }
    public long LastPos { get; set; }
    public Dictionary<long, Consumer> Consumers { get; } = [];
    public Conditions Conditions { get; set; } = Conditions.None;
    public Conditions Firm { get; set; } = Conditions.None;
    /// <summary>How long a take of what is about one consumer holds unrenewed: the opener's. A group's takes hold the group's own.</summary>
    public TimeSpan Lease { get; set; }
    public Dictionary<string, Group> Groups { get; } = new(StringComparer.Ordinal);
    public Dictionary<long, OpenRequest> Requests { get; } = [];
    /// <summary>The rows each reading holds by read position, none taken (a group's rebuilt at the open after its cursor, beside what it gave back; what is
    /// about a consumer kept only in memory, since a consumer lives one run), the groups each consumer joined, the takes by their receipts, each until its
    /// taker acknowledges it or gives it back (a group's in its table of takes), and the calls waiting, each its caller by its send's seq: immutable, so the
    /// loop keeps them as they were before a batch the record refuses.</summary>
    public ImmutableDictionary<Reading, ImmutableSortedDictionary<long, Row>> Lanes { get; set; } = ImmutableDictionary<Reading, ImmutableSortedDictionary<long, Row>>.Empty;
    public ImmutableDictionary<long, ImmutableHashSet<string>> Joined { get; set; } = ImmutableDictionary<long, ImmutableHashSet<string>>.Empty;
    public ImmutableDictionary<long, Take> Takes { get; set; } = ImmutableDictionary<long, Take>.Empty;
    public ImmutableDictionary<long, long> Calls { get; set; } = ImmutableDictionary<long, long>.Empty;
    public long LastTake { get; set; }
    public Dictionary<long, Stored> Held { get; } = [];
    public Dictionary<long, Stored> Timers { get; } = [];
    /// <summary>What each waiting message's asks already approved (`&lt;rule&gt;@&lt;level&gt;`, and `@&lt;level&gt;` for a level no rule allowed): judged again,
    /// it is asked only what is new.</summary>
    public Dictionary<long, HashSet<string>> Approved { get; } = [];
    /// <summary>The waiting messages a live object goes beside, so each is checked again for its one possible reader when it is admitted: in memory only, as the
    /// objects are, and kept by the loop as it was before a batch the record refuses.</summary>
    public ImmutableHashSet<long> Beside { get; set; } = [];
    public Dictionary<(long From, string Key), Sent> Keys { get; } = [];

    public static State From(Loaded l)
    {
        var s = new State
        {
            LastSeq = l.LastSeq, LastConsumer = l.LastConsumer, LastCondition = l.LastCondition, LastPos = l.LastPos, LastTake = l.LastTake,
            Conditions = new(l.Conditions),
        };
        foreach (var a in l.Consumers) s.Consumers[a.Id] = a;
        foreach (var g in l.Groups) s.Groups[g.Name] = g;
        foreach (var r in l.Requests) s.Requests[r.Seq] = r;
        var fresh = l.Admitted.SelectMany(a => s.Groups.Values.Where(g => a.Pos > g.Cursor && g.Reads(a.Kind)).Select(g => (Group: g.Name, a.Pos, Row: new Row(a.Seq))));
        s.Lanes = fresh.Concat(l.Rows).GroupBy(r => new Reading(r.Group)).ToImmutableDictionary(g => g.Key, g => g.ToImmutableSortedDictionary(r => r.Pos, r => r.Row));
        s.Takes = l.Takes.ToImmutableDictionary(t => t.Receipt);
        var held = l.Requests.Select(r => r.Holds).OfType<long>().ToHashSet();
        foreach (var w in l.Waiting) (held.Contains(w.Seq) ? s.Held : s.Timers)[w.Seq] = w;
        foreach (var (k, v) in l.Keys) s.Keys[k] = v;
        foreach (var (seq, keys) in l.Approved) if (s.Timers.ContainsKey(seq)) s.Approved[seq] = [.. keys];
        return s;
    }

    internal ImmutableSortedDictionary<long, Row> Lane(Reading at) => Lanes.GetValueOrDefault(at) ?? ImmutableSortedDictionary<long, Row>.Empty;

    internal bool Live(long id) => Consumers.TryGetValue(id, out var a) && a.Ended is null;

    /// <summary>The taking groups that read a kind.</summary>
    internal IEnumerable<Group> Taking(string kind) => Groups.Values.Where(g => !g.Watches && g.Reads(kind));

    /// <summary>The charter's members of this run, in the charter's order: the consumers the open made, the only ones with no parent.</summary>
    public IEnumerable<long> Members => Consumers.Values.Where(c => c.Parent is null && c.Ended is null).OrderBy(c => c.Id).Select(c => c.Id);

    /// <summary>Whether a message still waits: held, as a timer, an open request, or a row of a reading.</summary>
    internal bool Awaits(long seq) => Held.ContainsKey(seq) || Timers.ContainsKey(seq) || Requests.ContainsKey(seq) || Lanes.Values.Any(l => l.Values.Any(r => r.Seq == seq));

    /// <summary>Whether a consumer is the given one or one of its ancestors.</summary>
    internal bool AtOrAbove(long consumer, long of)
    {
        var seen = new HashSet<long>();
        var id = (long?)of;
        while (id is { } i && seen.Add(i))
        {
            if (i == consumer) return true;
            id = Consumers.TryGetValue(i, out var a) ? a.Parent : null;
        }
        return false;
    }

    /// <summary>When something next falls due: a timer, the deadline of a request no one has taken (a held one's among them), a take's lease, a rule's end (a
    /// tick settles each of these, so one past is due at once), or a message given back that is not yet ready again (one ready waits only for its reader).</summary>
    public DateTimeOffset? NextDue(DateTimeOffset now) => Timers.Values.Select(t => t.Message.Due)
        .Concat(Requests.Values.Where(r => !r.Taken).Select(r => (DateTimeOffset?)r.Deadline)).Concat(Held.Values.Select(h => h.Message.Deadline))
        .Concat(Takes.Values.Select(t => (DateTimeOffset?)t.Until))
        .Concat(Conditions.All.Select(c => c.Expires))
        .Concat(Lanes.Values.SelectMany(l => l.Values).Select(r => r.NextAt).Where(t => t > now))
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
        switch (c)
        {
            case Command.Send send:
                var last = s.LastSeq;
                var sent = Send(s, x, send, now);
                return new(x, sent, Answered: send.Call ? Wait(s, send.From, sent, last) : null);
            case Command.Read read: return new(x, null, Read(s, x, read.Consumer, now));
            case Command.Ack ack: return new(x, Ack(s, x, ack.Consumer, ack.Receipt, ack.Answer, now));
            case Command.GiveBack back: return new(x, GiveBack(s, x, back.Consumer, back.Receipt, back.At, now));
            case Command.Renew renew: return new(x, Renew(s, x, renew.Consumer, renew.Receipt, now));
            case Command.Cut cut:
                Cut(s, x, cut, now);
                return new(x, null);
            default:
                Tick(s, x, now);
                return new(x, null);
        }
    }

    /// <summary>The changes a run starts with: the kernel's broadcast (<see cref="Kinds.Opened"/>), so the record says where each run began; every take left in
    /// the record abandoned, all at once, since every taker went with the kernel, and every request still taken (its take, of what was about its taker, kept
    /// in memory only) interrupted, never run again: whoever carried it out reconciles; every consumer of the last run ended (it lived one run), the rules it
    /// set, what it asked and the requests waiting for it ending with it; then one consumer made for each of the charter's members, in its order.</summary>
    public static Changes Open(State s, Charter charter, TimeSpan lease, DateTimeOffset now)
    {
        var x = new Changes();
        Emit(s, x, new Message(Kinds.Opened, Itself), now);
        const string why = "the kernel stopped while it was being carried out";
        Abandon(s, x, [.. s.Takes.Values.OrderBy(t => t.Receipt)], why, now);
        foreach (var r in s.Requests.Values.Where(r => r.Taken).OrderBy(r => r.Seq).ToList()) Interrupt(s, x, r, now, why, []);
        foreach (var a in s.Consumers.Values.Where(a => a.Ended is null).OrderBy(a => a.Id).ToList())
            if (s.Live(a.Id)) End(s, x, a.Id, null, now);
        foreach (var attrs in charter.Members) Put(s, x, new Consumer(++s.LastConsumer, null, attrs, now));
        Apply(s, charter, lease);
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

    static Sent Send(State s, Changes x, Command.Send send, DateTimeOffset now)
    {
        var (from, m) = (send.From, send.Message);
        if (m.Key is { } key && s.Keys.TryGetValue((from, key), out var earlier)) return earlier;
        if (!s.Live(from)) return new Sent(0, Verdict.Denied, "the sender is not a live consumer");
        var wrong = Shape(m, now);
        // what cannot be sent is written as its bare envelope only, so nothing malformed reaches the record
        var st = Record(s, x, from, wrong is not null ? new Message(m.Kind ?? "", m.Subject ?? "") { About = m.About, Key = m.Key } : m, now);
        var sent = wrong is null ? Admit(s, x, st, send.Attached, now) : Fact(x, st.Seq, now, "denied", Verdict.Denied, reason: wrong);
        if (m.Key is { } k) s.Keys[(from, k)] = sent;
        return sent;
    }

    static Stored Record(State s, Changes x, long? from, Message m, DateTimeOffset now)
    {
        var st = new Stored(++s.LastSeq, from, now, m);
        x.Messages.Add(st);
        return st;
    }

    /// <summary>A call on a send waits where something about it is still to come (an open request, a held message, a request not yet due); else it ends at
    /// once, with this: refused (denied, unread, or a resend of a key already used), or gone where it asks nothing, with what a verb made.</summary>
    static Answer? Wait(State s, long from, Sent sent, long last)
    {
        if (sent.Verdict is Verdict.Denied or Verdict.Unread) return new(sent.Seq, null, Kinds.Refused, sent.Reason, null);
        if (sent.Seq <= last) return new(sent.Seq, null, Kinds.Refused, "a resend of a key already used is no call", null);
        if (!Waiting(s, sent.Seq) && !s.Held.ContainsKey(sent.Seq)) return new(sent.Seq, null, null, null, null, sent.Made);
        s.Calls = s.Calls.SetItem(sent.Seq, from);
        return null;
    }

    /// <summary>Whether a request is open or waits as a timer (a verb opens none).</summary>
    static bool Waiting(State s, long seq) =>
        s.Requests.ContainsKey(seq) || s.Timers.TryGetValue(seq, out var t) && t.Message.Request && !Kinds.Verbs.Contains(t.Message.Kind);

    /// <summary>A message about a consumer that ended is refused before it can be held or wait as a timer; a live object beside it needs exactly one possible
    /// reader, the consumer it is about or the one taking group that reads its kind (a watching group is never one), checked again when one held or scheduled
    /// is admitted; the gate decides the rest.</summary>
    static Sent Admit(State s, Changes x, Stored st, bool attached, DateTimeOffset now)
    {
        var m = st.Message;
        if (m.About is { } about && !s.Live(about)) return Unread(x, st, [], now);
        if (attached && Ambiguous(s, m)) return Fact(x, st.Seq, now, "denied", Verdict.Denied, reason: OneReader);
        var d = Judge(s, st, now);
        var sent = d.Judged switch
        {
            Judged.Denied => Fact(x, st.Seq, now, "denied", Verdict.Denied, d.By, reason: Why(d)),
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
    static string? Shape(Message m, DateTimeOffset now, bool answer = false)
    {
        if (m.Kind is null || m.Subject is null || m.Body is null || m.Attrs is null) return "a message has a kind, a subject, a body and attributes";
        if (m.Kind.Length == 0 || m.Subject.Length == 0) return "a message has a kind and a subject";
        if (answer && (m.About is not null || m.Re is not null)) return "an answer names no one: the kernel makes it about its request's maker";
        if (m.Attrs.All.Any(a => !WellFormed(a.Value))) return "an attribute is a text, a finite number or a list of texts";
        if (Glob.Wild(m.Kind)) return "a kind is a name, never a glob";
        if (answer && (m.Request || m.Due is not null || m.Key is not null)) return "an answer ends its request, opens none and carries no key";
        if (m.Request && (m.Deadline is not { } d || d <= now)) return "a request carries a deadline still to come";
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
        return Gate.Decide(new Request(Chain(s, st.From!.Value, now), m.Kind, m.Subject, Facts(s, m), now) { About = m.About },
            new Authority(s.Firm, s.Conditions, id => s.Live(id) ? Chain(s, id, now) : []));
    }

    /// <summary>The consumer and then its parents, eldest last, every level of it (made no deeper than <see cref="Deepest"/>; a missing parent ends it, and a
    /// cycle, which no verb makes, is cut).</summary>
    static ImmutableArray<Consumer> Chain(State s, long from, DateTimeOffset now)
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
            s.Timers[st.Seq] = st;
            return Fact(x, st.Seq, now, "scheduled", Verdict.Scheduled, by,
                approved: s.Approved.TryGetValue(st.Seq, out var approved) ? string.Join(",", approved.Order(StringComparer.Ordinal)) : null);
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
            var open = new OpenRequest(st.Seq, st.From, m.About, pos, m.Subject, m.Deadline!.Value, ask is null ? null : m.Re, ask?.Rules ?? [], ask?.Lacking ?? []);
            s.Requests[st.Seq] = open;
            x.Opened.Add(open);
        }
        return Fact(x, st.Seq, now, outcome, Verdict.Delivered, by, pos: pos);
    }

    static Sent Unread(Changes x, Stored st, ImmutableArray<long> by, DateTimeOffset now) => Fact(x, st.Seq, now, "unread", Verdict.Unread, by,
        reason: st.Message.About is { } gone ? $"no live consumer {gone}" : $"no taking group reads {st.Message.Kind}");

    /// <summary>A row of a reading; a group's, once given back, written to its table of what it gave back.</summary>
    static void Put(State s, Changes x, Reading at, long pos, Row row)
    {
        s.Lanes = s.Lanes.SetItem(at, s.Lane(at).SetItem(pos, row));
        if (at.Group is { } g && row.Attempts > 0) x.Rows.Add((g, pos, row));
    }

    static void Clear(State s, Changes x, Reading at, long pos)
    {
        if (!s.Lane(at).TryGetValue(pos, out var row)) return;
        var left = s.Lane(at).Remove(pos);
        s.Lanes = left.IsEmpty ? s.Lanes.Remove(at) : s.Lanes.SetItem(at, left);
        if (at.Group is { } g && row.Attempts > 0) x.Rows.Add((g, pos, null));
    }

    /// <summary>A message the kernel writes itself: it has no sender, is never judged, and gets its read position as any other. An ask holds the message its Re
    /// names.</summary>
    static Sent Emit(State s, Changes x, Message m, DateTimeOffset now, Asked? ask = null) =>
        Route(s, x, Record(s, x, null, m, now), [], now, "allowed", ask);

    /// <summary>A notice of the kernel's about a message (its Re), about one consumer, written only while that consumer lives.</summary>
    static void Tell(State s, Changes x, string kind, long? about, string subject, long re, DateTimeOffset now, long? made = null)
    {
        if (about is { } id && s.Live(id)) Told(s, x, Record(s, x, null, new Message(kind, subject) { About = id, Re = re }, now), kind, now, made);
    }

    /// <summary>The kernel's word on a request, or its answer, about one consumer: its call's where it calls on the request, read by no read; else a row of
    /// what is about it.</summary>
    static Sent Told(State s, Changes x, Stored st, string? word, DateTimeOffset now, long? made = null) =>
        Called(s, x, st, word, made) ? Fact(x, st.Seq, now, "allowed", Verdict.Delivered) : Route(s, x, st, [], now, "allowed");

    /// <summary>Whether a message about one consumer, the kernel's word on a request or its answer, is that consumer's call on the request, which ends with it
    /// (and what a verb released made) save at the release of what still waits. A taker's notice is never a call's: its take's (<see cref="Close"/>).</summary>
    static bool Called(State s, Changes x, Stored st, string? word, long? made)
    {
        if (st.Message is not { About: { } about, Re: { } re } || !s.Calls.TryGetValue(re, out var caller) || caller != about) return false;
        if (word != Kinds.Released || !Waiting(s, re))
        {
            s.Calls = s.Calls.Remove(re);
            x.Answers.Add(new Answer(re, word is null ? st : null, word, null, null, made));
        }
        return true;
    }

    static void Notify(State s, Changes x, string kind, Stored about, DateTimeOffset now, long? made = null) =>
        Tell(s, x, kind, about.From, about.Message.Subject, about.Seq, now, made);

    static void TellAsker(State s, Changes x, string kind, OpenRequest r, DateTimeOffset now) => Tell(s, x, kind, r.Asker, r.Subject, r.Seq, now);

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
        s.Held[st.Seq] = st;
        var sent = Fact(x, st.Seq, now, "held", Verdict.Held, d.By);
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
        if (!s.Held.TryGetValue(held, out var waiting)) return Fact(x, st.Seq, now, "late", Verdict.Denied, reason: "nothing waits on this ask");
        var (carried, wrong) = Carried(st, open);
        if (wrong is not null) return Fact(x, st.Seq, now, "denied", Verdict.Denied, reason: wrong);
        Close(s, x, open.Seq, now, answered: take.Receipt);
        Untake(s, x, take);
        var sent = Fact(x, st.Seq, now, "allowed", Verdict.Delivered);
        if (answer == "refuse")
        {
            Drop(s, x, waiting, "refused", now, $"its ask {open.Seq} was refused");
            Notify(s, x, Kinds.Refused, waiting, now);
            return sent;
        }
        if (!s.Approved.TryGetValue(held, out var approved)) s.Approved[held] = approved = [];
        approved.UnionWith([.. open.Asking.Select(p => Approval(p.Rule, p.Level)), .. open.Lacking.Select(l => Approval(null, l))]);
        if (answer == "always") Always(s, x, st, open, waiting, carried);
        Release(s, x, waiting, now);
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

    /// <summary>A held message its ask allowed: judged again under the rules now (Sol's re-check). A deny stops it; what its asks already approved is not asked
    /// again, and anything new (a rule or a level added while it waited) is asked, as a taking group reads `gate.ask` still; a request past its deadline times
    /// out.</summary>
    static void Release(State s, Changes x, Stored st, DateTimeOffset now)
    {
        s.Held.Remove(st.Seq);
        if (Lapsed(s, x, st, now)) return;
        var d = Judge(s, st, now);
        if (d.Judged == Judged.Denied)
        {
            Drop(s, x, st, "denied", now, Why(d), d.By);
            Notify(s, x, Kinds.Refused, st, now);
            return;
        }
        if (Unapproved(s, st.Seq, d) is { Ask: not null } fresh)
        {
            Hold(s, x, st, fresh, now);   // a taking group took its last ask, and a group never stops reading a kind: held again
            return;
        }
        var sent = Pass(s, x, st, d.By, now, "released");
        Notify(s, x, sent.Verdict is Verdict.Denied or Verdict.Unread ? Kinds.Refused : Kinds.Released, st, now, sent.Made);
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

    /// <summary>Expiry comes first: a request waiting (held, or a timer) whose deadline has passed ends timed out, its sender told, whatever reaches it
    /// first (its release, a late tick, its withdrawal).</summary>
    static bool Lapsed(State s, Changes x, Stored st, DateTimeOffset now)
    {
        if (!st.Message.Request || st.Message.Deadline > now) return false;
        Drop(s, x, st, "timed_out", now, "its deadline passed while it waited");
        Notify(s, x, Kinds.TimedOut, st, now);
        return true;
    }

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
        s.Held.Remove(seq);
        s.Timers.Remove(seq);
        s.Approved.Remove(seq);
        s.Beside = s.Beside.Remove(seq);
    }

    /// <summary>A request ends, owed no more where it waits: its rows go from every reading. Each take of it but the one whose answer ended it ends without its
    /// taker's answer: its token fires, and its taker is told, so an act no one waits for can stop, save the takes going with it (<see cref="Abandon"/>); the
    /// notice is its take's, read by no read and never ending a call, so a taker that also calls on the request has its call end by the answer or its own word
    /// as asker. A take lasts, and holds its place in its group's limit, until its taker acknowledges it or gives it back.</summary>
    static void Close(State s, Changes x, long seq, DateTimeOffset now, long answered = 0, IReadOnlyList<Take>? going = null)
    {
        if (!s.Requests.Remove(seq, out var r)) return;
        x.Closed.Add(seq);
        foreach (var at in r.About is { } about ? new[] { new Reading(null, about) } : [.. s.Groups.Keys.Select(g => new Reading(g))]) Clear(s, x, at, r.Pos);
        foreach (var take in s.Takes.Values.Where(t => t.Seq == seq && t.Receipt != answered).OrderBy(t => t.Receipt).ToList())
        {
            x.Fired.Add(take.Receipt);
            if (going?.Any(t => t.Receipt == take.Receipt) != true && s.Live(take.Taker))
                Fact(x, Record(s, x, null, new Message(Kinds.Ended, r.Subject) { About = take.Taker, Re = seq }, now).Seq, now, "allowed", Verdict.Delivered);
        }
    }

    // ---- time ----

    static void Tick(State s, Changes x, DateTimeOffset now)
    {
        foreach (var t in s.Timers.Values.Where(t => t.Message.Due <= now).OrderBy(t => t.Seq).ToList())
        {
            if (!s.Timers.Remove(t.Seq)) continue;   // withdrawn, or its sender ended, by one due before it
            if (Lapsed(s, x, t, now)) continue;   // a late tick: past its deadline, it never gets a read position (a group would take it)
            var d = Judge(s, t, now);
            var fresh = d.Judged == Judged.Asked ? Unapproved(s, t.Seq, d) : d;
            var fired = d.Judged switch
            {
                Judged.Denied => Drop(s, x, t, "denied", now, Why(d), d.By),
                Judged.Asked when fresh.Ask is not null => Hold(s, x, t, fresh, now),   // only what was not approved before
                _ => Route(s, x, t, d.By, now, "fired"),
            };
            if (fired.Verdict is Verdict.Denied or Verdict.Unread) Notify(s, x, Kinds.Refused, t, now);
        }
        foreach (var r in s.Requests.Values.Where(r => !r.Taken && r.Deadline <= now).OrderBy(r => r.Seq).ToList())
            if (s.Requests.ContainsKey(r.Seq)) TimeOut(s, x, r, now);
        foreach (var held in s.Held.Values.Where(h => h.Message.Deadline <= now).OrderBy(h => h.Seq).ToList()) Lapsed(s, x, held, now);   // its ask taken, its own deadline runs
        Abandon(s, x, [.. s.Takes.Values.Where(t => t.Until <= now).OrderBy(t => t.Receipt)], "its lease lapsed", now);   // the leases that lapsed, together
        foreach (var c in s.Conditions.All.Where(c => c.Expires <= now).ToList()) Remove(s, x, c.Id, now);
    }

    /// <summary>A request no one took by its deadline ends: an ask with the message it holds, any other told to its asker.</summary>
    static void TimeOut(State s, Changes x, OpenRequest r, DateTimeOffset now)
    {
        if (r.Holds is { } held && s.Held.TryGetValue(held, out var waiting))
        {
            Drop(s, x, waiting, "timed_out", now, "no answer by the deadline");
            Notify(s, x, Kinds.TimedOut, waiting, now);
        }
        else
        {
            Close(s, x, r.Seq, now);
            TellAsker(s, x, Kinds.TimedOut, r, now);
        }
    }

    // ---- reads and takes ----

    /// <summary>What a consumer may read now, in read-position order: of what is about it and of each group it joined, the first row whose time has come; of a
    /// taking group, a new one only while its takes and what it gave back are fewer than its limit.</summary>
    public static IEnumerable<(Reading At, long Pos, Row Row)> Readable(State s, long consumer, DateTimeOffset now)
    {
        (Reading At, long Pos, Row Row) First(Reading at, bool room) =>
            s.Lane(at).FirstOrDefault(p => !(p.Value.NextAt > now) && (room || p.Value.Attempts > 0)) is { Value: { } row } p ? (at, p.Key, row) : default;
        var groups = (s.Joined.GetValueOrDefault(consumer) ?? []).Select(name => s.Groups[name]).Select(g => First(new(g.Name),
            g.Watches || s.Takes.Values.Count(t => t.Group == g.Name) + s.Lane(new(g.Name)).Values.Count(r => r.Attempts > 0) < g.Limit));
        return groups.Prepend(First(new(null, consumer), true)).Where(p => p.Row is not null).OrderBy(p => p.Pos).ThenBy(p => p.At.Group, StringComparer.Ordinal);
    }

    /// <summary>A read takes the next message the consumer may read out of its reading, the take and a group's cursor written before the reader sees it; a
    /// watching group's moves its cursor past it and takes nothing. A request's take records that its act started; expiry comes first, so one past its deadline
    /// that no one took ends timed out, its rows with it, and the read goes on with what the consumer may read then.</summary>
    static Take? Read(State s, Changes x, long consumer, DateTimeOffset now)
    {
        if (!s.Live(consumer)) return null;
        while (Readable(s, consumer, now).FirstOrDefault() is (var at, var pos, { } row))
        {
            var group = at.Group is { } name ? s.Groups[name] : null;
            var open = s.Requests.GetValueOrDefault(row.Seq);
            if (group is not { Watches: true } && open is { Taken: false } && open.Deadline <= now)
            {
                TimeOut(s, x, open, now);
                continue;
            }
            Clear(s, x, at, pos);
            if (group is not null) Advance(s, x, group, pos);
            if (group is { Watches: true }) return new Take(0, consumer, group.Name, pos, row.Seq, false, 1, now);
            if (open is { Taken: false }) Mark(s, x, open with { Taken = true }, now, "started");
            var take = new Take(++s.LastTake, consumer, at.Group, pos, row.Seq, open is not null, row.Attempts + 1, now + (group?.Lease ?? s.Lease));
            s.Takes = s.Takes.SetItem(take.Receipt, take);
            x.Taken.Add(take);
            return take;
        }
        return null;
    }

    /// <summary>A group's cursor moved past a read position it took or watched.</summary>
    static void Advance(State s, Changes x, Group g, long pos)
    {
        if (pos > g.Cursor) x.Groups.Add(s.Groups[g.Name] = g with { Cursor = pos });
    }

    /// <summary>A request taken or given back: written, and its take's start or end recorded.</summary>
    static void Mark(State s, Changes x, OpenRequest r, DateTimeOffset now, string outcome)
    {
        s.Requests[r.Seq] = r;
        x.Opened.Add(r);
        Fact(x, r.Seq, now, outcome, Verdict.Delivered);
    }

    static readonly Sent Stale = new(0, Verdict.Denied, "not a take this consumer holds");

    /// <summary>The take a receipt names, where it is the consumer's: any other changes nothing. A lapse comes first: one past its lease is interrupted, as the
    /// tick would, before a renewal, an acknowledgement or a give-back that reaches it ahead of the tick could revive it, answer it or put it back.</summary>
    static Take? Current(State s, Changes x, long consumer, long receipt, DateTimeOffset now)
    {
        if (!s.Takes.TryGetValue(receipt, out var t) || t.Taker != consumer) return null;
        if (t.Until > now) return t;
        Abandon(s, x, [t], "its lease lapsed", now);
        return null;
    }

    /// <summary>A taker acknowledges its take, ending it. A request taken is acknowledged with its answer, which ends it answered and is about its maker, `re`
    /// the request (an ask's, refuse, once or always), refused late where the request already ended; anything else with none.</summary>
    static Sent Ack(State s, Changes x, long consumer, long receipt, Message? answer, DateTimeOffset now)
    {
        if (Current(s, x, consumer, receipt, now) is not { } take) return Stale;
        var open = s.Requests.GetValueOrDefault(take.Seq);
        if (answer is null)
        {
            if (open is not null) return new Sent(take.Seq, Verdict.Denied, "a request taken is acknowledged with its answer, or given back");
            Untake(s, x, take);
            return new Sent(take.Seq, Verdict.Delivered);
        }
        if (!take.Request) return new Sent(take.Seq, Verdict.Denied, "only a request is answered");
        var wrong = Shape(answer, now, answer: true);
        var st = Record(s, x, consumer, wrong is not null ? new Message(answer.Kind ?? "", answer.Subject ?? "") { Re = take.Seq }
            : answer with { About = open?.Asker, Re = take.Seq }, now);
        if (wrong is not null) return Fact(x, st.Seq, now, "denied", Verdict.Denied, reason: wrong);
        if (open is null)
        {
            Untake(s, x, take);
            return Fact(x, st.Seq, now, "late", Verdict.Denied, reason: "the request is not open");
        }
        if (open.Holds is not null) return Answer(s, x, st, open, take, now);
        Close(s, x, open.Seq, now, answered: take.Receipt);
        Untake(s, x, take);
        Fact(x, open.Seq, now, "finished", Verdict.Delivered);
        return Told(s, x, st, null, now);
    }

    /// <summary>A taker gives a message back with the time to read it again: a row again of its reading where it still waits (anything but a request that
    /// ended), read next no sooner than that time, its attempts counted; a request is untaken, its deadline holding again, only once no take holds it.</summary>
    static Sent GiveBack(State s, Changes x, long consumer, long receipt, DateTimeOffset at, DateTimeOffset now)
    {
        if (Current(s, x, consumer, receipt, now) is not { } take) return Stale;
        Untake(s, x, take);
        if (!take.Request || s.Requests.ContainsKey(take.Seq)) Put(s, x, take.At, take.Pos, new Row(take.Seq, take.Attempt, at));
        if (s.Requests.TryGetValue(take.Seq, out var r) && !s.Takes.Values.Any(t => t.Seq == r.Seq)) Mark(s, x, r with { Taken = false }, now, "given_back");
        return new Sent(take.Seq, Verdict.Delivered);
    }

    static Sent Renew(State s, Changes x, long consumer, long receipt, DateTimeOffset now)
    {
        if (Current(s, x, consumer, receipt, now) is not { } take) return Stale;
        s.Takes = s.Takes.SetItem(receipt, take with { Until = now + (take.Group is { } g ? s.Groups[g].Lease : s.Lease) });   // in memory only: a renewal writes nothing
        return new Sent(take.Seq, Verdict.Delivered);
    }

    /// <summary>A take ends (acknowledged, given back or abandoned): it holds its place in its group's limit no more.</summary>
    static void Untake(State s, Changes x, Take take)
    {
        s.Takes = s.Takes.Remove(take.Receipt);
        x.Untaken.Add(take);
    }

    /// <summary>The takes and calls of a handle that detached while its consumer lives, as they were when it detached: ended as its taker's going ends them,
    /// together, save one whose lease lapsed already, which goes as lapsed.</summary>
    static void Cut(State s, Changes x, Command.Cut cut, DateTimeOffset now)
    {
        Abandon(s, x, [.. cut.Takes.Select(receipt => Current(s, x, cut.Consumer, receipt, now)).OfType<Take>()], "its taker's handle detached", now);
        s.Calls = s.Calls.RemoveRange(cut.Calls.Where(seq => s.Calls.GetValueOrDefault(seq) == cut.Consumer));
    }

    /// <summary>The takes whose taker went, together: one whose lease lapsed, or every one its handle, its consumer or the kernel held as it went. Each ends
    /// interrupted, never handed to another, since its act may have started. A request one took is interrupted. Anything else ends in its reading alone: the
    /// decision on its message says so, naming the group, which never reads it again (or the consumer it was about), while another group that reads it reads
    /// its own; and it is announced. A take of a request that ended already ends with nothing more: its taker was told the end, or it went with the take that
    /// ended it and was announced with it.</summary>
    static void Abandon(State s, Changes x, IReadOnlyList<Take> going, string reason, DateTimeOffset now)
    {
        foreach (var take in going)
        {
            if (s.Requests.TryGetValue(take.Seq, out var r)) Interrupt(s, x, r, now, reason, going);
            else if (!take.Request)
            {
                Fact(x, take.Seq, now, "interrupted", Verdict.Denied, reason: take.Group is { } g ? $"its take in group {g}: {reason}" : reason);
                Announce(s, x, take.Seq, take.Group, now);
            }
            Untake(s, x, take);
        }
    }

    /// <summary>An act whose taker went (the kernel stopped, or its taker went): closed, owed no more, recorded as interrupted, its asker told, and announced
    /// for each group whose take of it went (once, with none, where it was about its taker); its other takers are told it ended; an ask's held message is
    /// refused, since no one allowed it.</summary>
    static void Interrupt(State s, Changes x, OpenRequest r, DateTimeOffset now, string reason, IReadOnlyList<Take> going)
    {
        Close(s, x, r.Seq, now, going: going);
        Fact(x, r.Seq, now, "interrupted", Verdict.Denied, reason: reason);
        TellAsker(s, x, Kinds.Interrupted, r, now);
        foreach (var group in going.Where(t => t.Seq == r.Seq).Select(t => t.Group).DefaultIfEmpty()) Announce(s, x, r.Seq, group, now);
        if (r.Holds is not { } held || !s.Held.TryGetValue(held, out var waiting)) return;
        Drop(s, x, waiting, "refused", now, $"its ask {r.Seq} was interrupted");
        Notify(s, x, Kinds.Refused, waiting, now);
    }

    /// <summary>The kernel's broadcast of an interrupted take, `re` its message and `group` the group it was taken from (none where it was about its taker),
    /// for whoever puts the work on the bus again: that is policy, never the kernel's.</summary>
    static void Announce(State s, Changes x, long seq, string? group, DateTimeOffset now) =>
        Emit(s, x, new Message(Kinds.Interrupted, Itself) { Re = seq, Attrs = group is null ? Attrs.None : Attrs.None.With("group", group) }, now);
}
