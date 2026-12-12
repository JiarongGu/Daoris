using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Daoris.Kernel;

/// <summary>What the loop hands the core: a send through a handle (a call's among them), a read waiting, a taker acknowledging, giving back or renewing a
/// take by its receipt, the takes and calls of a handle that detached (the loop's own), and time passing.</summary>
public abstract record Command
{
    public sealed record Send(long From, Message Message, bool Call = false) : Command;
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

/// <summary>A take (D26): its receipt, which names it alone; its taker; the message, read at an address (none where it is about the taker); whether it is a
/// request's take where the request waits, which only its taker's answer ends; the how-many-th read it is; and when its lease lapses unless renewed.</summary>
public sealed record Take(long Receipt, long Taker, string? Reader, long Seq, bool Request, int Attempt, DateTimeOffset Until);

/// <summary>Everything the kernel holds in memory: the consumers, rules and addresses, the open requests, what is owed at each address and what is about each
/// consumer, the takes and the calls waiting, what waits (a message held by asks, a timer not yet due), the keys of sends, the last ids handed out, and what
/// the opener gave (the charter's firm rules and fallback, and the lease's length). Read from the record at the open; changed only by
/// <see cref="Core.Step"/>, whose changes the loop writes in the same batch.</summary>
public sealed class State
{
    public long LastSeq { get; set; }
    public long LastConsumer { get; set; }
    public long LastCondition { get; set; }
    public Dictionary<long, Consumer> Consumers { get; } = [];
    public Conditions Conditions { get; set; } = Conditions.None;
    public Conditions Firm { get; set; } = Conditions.None;
    public string? Fallback { get; set; }
    /// <summary>How long a take holds unrenewed: the opener's, until groups give their own.</summary>
    public TimeSpan Lease { get; set; }
    public Dictionary<string, Address> Addresses { get; } = new(StringComparer.Ordinal);
    public Dictionary<long, OpenRequest> Requests { get; } = [];
    public Dictionary<string, SortedDictionary<long, PendingRow>> Pending { get; } = new(StringComparer.Ordinal);
    /// <summary>What is about each consumer and not yet acknowledged, the takes by their receipts, and the calls waiting, each its caller by its send's seq: in
    /// memory only, since a consumer lives one run, and immutable, so the loop keeps them as they were before a batch the record refuses.</summary>
    public ImmutableDictionary<long, ImmutableSortedDictionary<long, PendingRow>> Unread { get; set; } = ImmutableDictionary<long, ImmutableSortedDictionary<long, PendingRow>>.Empty;
    public ImmutableDictionary<long, Take> Takes { get; set; } = ImmutableDictionary<long, Take>.Empty;
    public ImmutableDictionary<long, long> Calls { get; set; } = ImmutableDictionary<long, long>.Empty;
    public long LastTake { get; set; }
    public Dictionary<long, Stored> Held { get; } = [];
    public Dictionary<long, Stored> Timers { get; } = [];
    /// <summary>What each waiting message's holders already approved (`rule:&lt;id&gt;`, `level:&lt;consumer&gt;`): judged again, it is asked only what is new.</summary>
    public Dictionary<long, HashSet<string>> Approved { get; } = [];
    public Dictionary<(long From, string Key), Sent> Keys { get; } = [];

    public static State From(Loaded l)
    {
        var s = new State { LastSeq = l.LastSeq, LastConsumer = l.LastConsumer, LastCondition = l.LastCondition, Conditions = new(l.Conditions) };
        foreach (var a in l.Consumers) s.Consumers[a.Id] = a;
        foreach (var a in l.Addresses) s.Addresses[a.Name] = a;
        foreach (var r in l.Requests) s.Requests[r.Seq] = r;
        foreach (var p in l.Pending) s.Lane(p.Reader!)[p.Seq] = p;
        var held = l.Requests.Select(r => r.Holds).OfType<long>().ToHashSet();
        foreach (var w in l.Waiting) (held.Contains(w.Seq) ? s.Held : s.Timers)[w.Seq] = w;
        foreach (var (k, v) in l.Keys) s.Keys[k] = v;
        foreach (var (seq, keys) in l.Approved) if (s.Timers.ContainsKey(seq)) s.Approved[seq] = [.. keys];
        return s;
    }

    internal SortedDictionary<long, PendingRow> Lane(string address) =>
        Pending.TryGetValue(address, out var lane) ? lane : Pending[address] = [];

    internal bool Live(long id) => Consumers.TryGetValue(id, out var a) && a.Ended is null;

    /// <summary>The charter's members of this run, in the charter's order: the consumers the open made, the only ones with no parent.</summary>
    public IEnumerable<long> Members => Consumers.Values.Where(c => c.Parent is null && c.Ended is null).OrderBy(c => c.Id).Select(c => c.Id);

    /// <summary>The row owed where a message waits: at an address, or, where none is named, as what is about the consumer given.</summary>
    internal PendingRow? Row(long? about, string? at, long seq) => at is not null
        ? Pending.TryGetValue(at, out var lane) && lane.TryGetValue(seq, out var row) ? row : null
        : about is { } id && Unread.TryGetValue(id, out var mine) && mine.TryGetValue(seq, out var owed) ? owed : null;

    /// <summary>Whether a message still waits to be read where it went, or held, or as a timer.</summary>
    internal bool Awaits(long seq, Message m) => Held.ContainsKey(seq) || Timers.ContainsKey(seq) || Row(m.About, m.To, seq) is not null;

    /// <summary>Whether the consumer reads the address: it is bound to it.</summary>
    internal bool Reads(long consumer, string address) => Addresses.TryGetValue(address, out var a) && a.Holder == consumer;

    /// <summary>The addresses bound to the consumer.</summary>
    internal IEnumerable<string> Readers(long consumer) => Addresses.Values.Where(a => a.Holder == consumer).Select(a => a.Name);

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

    /// <summary>When something next falls due: a timer, the deadline of a request no one has taken, a take's lease, a rule's end (a tick settles each of
    /// these, so one past is due at once), or a message given back that is not yet ready again (one ready waits only for its reader).</summary>
    public DateTimeOffset? NextDue(DateTimeOffset now) => Timers.Values.Select(t => t.Message.Due)
        .Concat(Requests.Values.Where(r => r.TakenBy is null).Select(r => (DateTimeOffset?)r.Deadline))
        .Concat(Takes.Values.Select(t => (DateTimeOffset?)t.Until))
        .Concat(Conditions.All.Select(c => c.Expires))
        .Concat(Pending.Values.SelectMany(l => l.Values).Concat(Unread.Values.SelectMany(l => l.Values)).Select(p => p.NextAt).Where(t => t > now))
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

    public static Outcome Step(State s, Command c, DateTimeOffset now)
    {
        var x = new Changes();
        switch (c)
        {
            case Command.Send send:
                var last = s.LastSeq;
                var sent = Send(s, x, send.From, send.Message, now);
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

    /// <summary>The changes a run starts with: the kernel's note (<see cref="Kinds.Opened"/>), so the record says where each run began; every act that was
    /// being carried out when the kernel stopped interrupted (never run again: whoever carried it out reconciles); every consumer of the last run ended (it
    /// lived one run), the rules it set, what it asked and the requests waiting for it ending with it; then one consumer made for each of the charter's
    /// members, in its order.</summary>
    public static Changes Open(State s, Charter charter, TimeSpan lease, DateTimeOffset now)
    {
        var x = new Changes();
        Note(s, x, Record(s, x, null, new Message(Kinds.Opened, Kinds.Record, Kinds.Kernel), now), now);
        foreach (var r in s.Requests.Values.Where(r => r.TakenBy is not null).OrderBy(r => r.Seq).ToList())
            Interrupt(s, x, r, now, "the kernel stopped while it was being carried out");
        foreach (var a in s.Consumers.Values.Where(a => a.Ended is null).OrderBy(a => a.Id).ToList())
            if (s.Live(a.Id)) End(s, x, a.Id, null, now);
        foreach (var attrs in charter.Members) Put(s, x, new Consumer(++s.LastConsumer, null, attrs, now));
        Apply(s, charter, lease);
        return x;
    }

    /// <summary>Puts what the opener gave in force: the charter's rules (ids below zero, by their place in it, no setter) and its fallback, and the lease's
    /// length.</summary>
    public static void Apply(State s, Charter charter, TimeSpan lease)
    {
        s.Lease = lease;
        var rules = charter.Rules.Select((c, i) => c with { Id = -1 - i, SetBy = null, Origin = "charter" }).ToList();
        if (rules.SelectMany(c => Gate.Validate(c)).ToList() is { Count: > 0 } wrong) throw new ArgumentException($"the charter's rules: {string.Join("; ", wrong)}");
        s.Firm = new Conditions(rules);
        s.Fallback = charter.Fallback;
    }

    // ---- a send ----

    static Sent Send(State s, Changes x, long from, Message m, DateTimeOffset now)
    {
        if (m.Key is { } key && s.Keys.TryGetValue((from, key), out var earlier)) return earlier;
        if (!s.Live(from)) return new Sent(0, Verdict.Denied, "the sender is not a live consumer");
        var wrong = Shape(m, now);
        // what cannot be sent is written as its bare envelope only, so nothing malformed reaches the record
        var st = Record(s, x, from, wrong is not null ? new Message(m.Kind ?? "", m.To, m.Subject ?? "") { About = m.About, Key = m.Key } : m, now);
        var sent = wrong is null ? Admit(s, x, st, now) : Fact(x, st.Seq, now, "denied", Verdict.Denied, reason: wrong);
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
    /// once, with this: refused (denied, unread, or a resend of a key already used), or gone where it asks nothing.</summary>
    static Answer? Wait(State s, long from, Sent sent, long last)
    {
        if (sent.Verdict is Verdict.Denied or Verdict.Unread) return new(sent.Seq, null, Kinds.Refused, sent.Reason, null);
        if (sent.Seq <= last) return new(sent.Seq, null, Kinds.Refused, "a resend of a key already used is no call", null);
        if (!Waiting(s, sent.Seq) && !s.Held.ContainsKey(sent.Seq)) return new(sent.Seq, null, null, null, null);
        s.Calls = s.Calls.SetItem(sent.Seq, from);
        return null;
    }

    /// <summary>Whether a request is open or waits as a timer (a verb opens none).</summary>
    static bool Waiting(State s, long seq) =>
        s.Requests.ContainsKey(seq) || s.Timers.TryGetValue(seq, out var t) && t.Message.Request && t.Message.To != Kinds.Kernel;

    static Sent Admit(State s, Changes x, Stored st, DateTimeOffset now)
    {
        if (st.Message.To == Kinds.Record) return Note(s, x, st, now);
        if (st.Message.About is { } about && !s.Live(about)) return Unread(x, st, [], now);   // before it can be held or wait as a timer
        var d = Judge(s, st, now);
        return d.Judged switch
        {
            Judged.Denied => Fact(x, st.Seq, now, "denied", Verdict.Denied, d.By, reason: Why(d)),
            Judged.Asked => Hold(s, x, st, d, now),
            _ => Pass(s, x, st, d.By, now, "allowed"),
        };
    }

    /// <summary>A note reports what already happened: written, read by observers, decided by no rule.</summary>
    static Sent Note(State s, Changes x, Stored st, DateTimeOffset now)
    {
        Observe(s, x, st, null);
        return Fact(x, st.Seq, now, "noted", Verdict.Delivered);
    }

    /// <summary>What makes a sent message, or an answer, unsendable whatever the rules say.</summary>
    static string? Shape(Message m, DateTimeOffset now, bool answer = false)
    {
        if (m.Kind is null || m.Subject is null || m.Body is null || m.Attrs is null) return "a message has a kind, a subject, a body and attributes";
        if (m.Kind.Length == 0 || m.To is { Length: 0 } || m.Subject.Length == 0) return "a message has a kind and a subject, and an address is a name";
        if (answer ? m.To is not null || m.About is not null || m.Re is not null : (m.To is null) == (m.About is null))
            return "a message names an address or the consumer it is about, one of the two, and an answer neither";
        if (m.Attrs.All.Any(a => !WellFormed(a.Value))) return "an attribute is a text, a finite number or a list of texts";
        if (Glob.Wild(m.Kind) || m.To is { } to && Glob.Wild(to)) return "a kind or an address is a name, never a glob";
        if (answer && (m.Request || m.Due is not null || m.Key is not null)) return "an answer ends its request, opens none and carries no key";
        if (m.Request && (m.Deadline is not { } d || d <= now)) return "a request carries a deadline still to come";
        if (m.Request && m.Due >= m.Deadline) return "a request comes due before its deadline";
        if (m.To == Kinds.Record && m.Request) return "a note to the record asks nothing";
        if (m.Kind.StartsWith("kernel.", StringComparison.Ordinal) && !(m.To == Kinds.Kernel && Kinds.Verbs.Contains(m.Kind)))
            return "the kernel's kinds are the kernel's: a verb goes to kernel";
        if (m.To == Kinds.Kernel && !Kinds.Verbs.Contains(m.Kind)) return "the kernel has no such verb";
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
        return Gate.Decide(new Request(Chain(s, st.From!.Value, now), m.Kind, m.To, m.Subject, Facts(m), now) { About = m.About },
            new Authority(s.Firm, s.Conditions, s.Fallback, id => s.Live(id) ? Chain(s, id, now) : []));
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

    /// <summary>The attributes the gate reads: the sender's, and for a kernel verb the fields of its body over them, so the gate judges what the kernel will do.</summary>
    static Attrs Facts(Message m)
    {
        if (m.To != Kinds.Kernel || Body(m) is not { } body) return m.Attrs;
        var attrs = m.Attrs;
        foreach (var (name, node) in body)
            if (node is JsonValue v)
                attrs = v.GetValueKind() switch
                {
                    JsonValueKind.String => attrs.With(name, v.GetValue<string>()),
                    JsonValueKind.Number => v.TryGetValue<double>(out var n) && double.IsFinite(n) ? attrs.With(name, n) : attrs,
                    JsonValueKind.True or JsonValueKind.False => attrs.With(name, v.GetValue<bool>() ? "true" : "false"),
                    _ => attrs,
                };
        if (m.Kind == Kinds.ConditionRegister && body["conditions"] is JsonArray set)
            attrs = attrs.With("effects", Value.List(set.Select(c => c is JsonObject o ? o["effect"]?.ToString() ?? "" : "").Distinct()));
        return attrs;
    }

    static JsonObject? Body(Message m)
    {
        try { return JsonNode.Parse(m.Body) as JsonObject; }
        catch (JsonException) { return null; }
    }

    static string Why(Decision d) => d.Errors.Length > 0 ? string.Join("; ", d.Errors) : $"denied by rule {string.Join(", ", d.By)}";

    // ---- the way through: a timer waits, a verb is carried out, anything else is owed to its reader ----

    static Sent Pass(State s, Changes x, Stored st, ImmutableArray<long> by, DateTimeOffset now, string outcome)
    {
        if (st.Message.Due is { } at && at > now)
        {
            s.Timers[st.Seq] = st;
            return Fact(x, st.Seq, now, "scheduled", Verdict.Scheduled, by,
                holders: s.Approved.TryGetValue(st.Seq, out var approved) ? string.Join(",", approved.Order(StringComparer.Ordinal)) : null);
        }
        return Route(s, x, st, by, now, outcome);
    }

    /// <summary>A message about a live consumer is owed to it alone; one to an address, to whoever is bound to it now or after it is bound again (none for a
    /// sink), and to the observers it matches. One about a consumer that ended while it waited (one about a consumer already ended is refused before
    /// the gate), or to no address, is read by no one.</summary>
    static Sent Route(State s, Changes x, Stored st, ImmutableArray<long> by, DateTimeOffset now, string outcome, Asked? ask = null)
    {
        var m = st.Message;
        if (m.To == Kinds.Kernel) return Verb(s, x, st, by, now, outcome);
        Address? at = null;
        if (m.About is { } about ? !s.Live(about) : m.To is not { } name || !s.Addresses.TryGetValue(name, out at)) return Unread(x, st, by, now);
        if (at is not { Sink: true }) Owe(s, x, m.About, new PendingRow(at?.Name, st.Seq));
        if (m.Request)
        {
            var open = new OpenRequest(st.Seq, st.From, at?.Name, m.About, m.Subject, m.Deadline!.Value, ask is null ? null : m.Re, ask?.Rules ?? [], ask?.Lacking ?? [],
                AskedAt: ask is { At.IsDefault: false } ? ask.At : []);
            s.Requests[st.Seq] = open;
            x.Opened.Add(open);
        }
        if (at is not null) Observe(s, x, st, at.Name);
        var sent = Fact(x, st.Seq, now, outcome, Verdict.Delivered, by);
        if (at is not { Sink: true } || !m.Request) return sent;
        // performed where it was caught, the verdict its permit: its holder takes it, and where it sent it, the receipt is in its answer
        var take = Taking(s, x, s.Requests[st.Seq], at.Holder, at.Name, 1, now);
        return st.From == at.Holder ? sent with { Made = take.Receipt } : sent;
    }

    static Sent Unread(Changes x, Stored st, ImmutableArray<long> by, DateTimeOffset now) => Fact(x, st.Seq, now, "unread", Verdict.Unread, by,
        reason: st.Message.About is { } gone ? $"no live consumer {gone}" : $"no address {st.Message.To}");

    /// <summary>A message owed where it is read: at an address, in the record; about a consumer, in memory only.</summary>
    static void Owe(State s, Changes x, long? about, PendingRow row)
    {
        if (row.Reader is { } at)
        {
            s.Lane(at)[row.Seq] = row;
            x.Pending.Add(row);
        }
        else if (about is { } id)
            s.Unread = s.Unread.SetItem(id, s.Unread.GetValueOrDefault(id, ImmutableSortedDictionary<long, PendingRow>.Empty).SetItem(row.Seq, row));
    }

    static void Unowe(State s, Changes x, long? about, string? at, long seq)
    {
        if (at is not null)
        {
            if (!s.Pending.TryGetValue(at, out var lane) || !lane.Remove(seq)) return;
            x.Done.Add((at, seq));
            if (lane.Count == 0) s.Pending.Remove(at);
        }
        else if (about is { } id && s.Unread.TryGetValue(id, out var mine))
            s.Unread = mine.Remove(seq) is { IsEmpty: false } left ? s.Unread.SetItem(id, left) : s.Unread.Remove(id);
    }

    /// <summary>Every observer whose watch the message matches reads it too (the reader it went to reads it once).</summary>
    static void Observe(State s, Changes x, Stored st, string? reader)
    {
        var m = st.Message;
        foreach (var a in s.Addresses.Values)
            if (a.Observes is { } w && a.Name != reader && Glob.Word(w.Kind, m.Kind) && Glob.Word(w.To, m.To ?? "") && Glob.Word(w.Subject, m.Subject))
                Owe(s, x, null, new PendingRow(a.Name, st.Seq));
    }

    /// <summary>A message the kernel writes itself: it has no sender, is never judged, and is recorded and routed as any other. An ask holds the message its
    /// Re names.</summary>
    static Sent Emit(State s, Changes x, Message m, DateTimeOffset now, Asked? ask = null) =>
        Route(s, x, Record(s, x, null, m, now), [], now, "allowed", ask);

    /// <summary>A notice of the kernel's about a message (its Re), about one consumer, written only while that consumer lives.</summary>
    static void Tell(State s, Changes x, string kind, long? about, string subject, long re, DateTimeOffset now, Attrs? attrs = null)
    {
        if (about is { } id && s.Live(id)) Told(s, x, Record(s, x, null, new Message(kind, null, subject) { About = id, Re = re, Attrs = attrs ?? Attrs.None }, now), kind, now);
    }

    /// <summary>The kernel's word on a request, or its answer, about one consumer: a wait's where one waits on it, read by no read; else owed to it.</summary>
    static Sent Told(State s, Changes x, Stored st, string? word, DateTimeOffset now) =>
        Waited(s, x, st, word) ? Fact(x, st.Seq, now, "allowed", Verdict.Delivered) : Route(s, x, st, [], now, "allowed");

    /// <summary>Whether a message about one consumer, the kernel's word on a request or its answer, is a wait's: that consumer's call on the request, which
    /// ends with it save at the release of what still waits, or that consumer's take of the request, told it ended.</summary>
    static bool Waited(State s, Changes x, Stored st, string? word)
    {
        if (st.Message is not { About: { } about, Re: { } re }) return false;
        if (s.Calls.TryGetValue(re, out var caller) && caller == about)
        {
            if (word != Kinds.Released || !Waiting(s, re))
            {
                s.Calls = s.Calls.Remove(re);
                x.Answers.Add(new Answer(re, word is null ? st : null, word, null, null));
            }
            return true;
        }
        return word == Kinds.Ended && s.Takes.Values.Any(t => t.Request && t.Taker == about && t.Seq == re);
    }

    static void Notify(State s, Changes x, string kind, Stored about, DateTimeOffset now, Attrs? attrs = null) =>
        Tell(s, x, kind, about.From, about.Message.Subject, about.Seq, now, attrs);

    static void TellAsker(State s, Changes x, string kind, OpenRequest r, DateTimeOffset now) => Tell(s, x, kind, r.Asker, r.Subject, r.Seq, now);

    static Sent Fact(Changes x, long seq, DateTimeOffset now, string outcome, Verdict verdict, ImmutableArray<long> by = default, string? reason = null,
        string? holders = null, long? made = null)
    {
        x.Decisions.Add(new DecisionRow(seq, now, outcome, by.IsDefault ? [] : by, holders, reason, made));
        return new Sent(seq, verdict, reason, made);
    }

    // ---- asks: a held message, put to each holder; released when all allow, refused by any ----

    static Sent Hold(State s, Changes x, Stored st, Decision d, DateTimeOffset now)
    {
        if (d.Asks.FirstOrDefault(h => !Heard(s, h.Holder)) is { } gone)
            return Fact(x, st.Seq, now, "denied", Verdict.Denied, d.By, reason: $"{gone.Holder} is asked and no one reads it");
        s.Held[st.Seq] = st;
        var sent = Fact(x, st.Seq, now, "held", Verdict.Held, d.By, holders: string.Join(",", d.Asks.Select(h => h.Holder)));
        var m = st.Message;
        var shown = new JsonObject
        {
            ["kind"] = m.Kind, ["to"] = m.To, ["about"] = m.About, ["subject"] = m.Subject, ["from"] = st.From, ["attrs"] = JsonNode.Parse(Facts(m).ToJson()),
            ["body"] = m.Body,
        }.ToJsonString();
        var held = Attrs.None.With("held.kind", m.Kind).With("held.from", st.From!.Value);
        held = m.About is { } about ? held.With("held.about", about) : held.With("held.to", m.To!);
        var wait = now + (d.AskFor ?? AskWait);   // a request held is asked no longer than its own deadline, which ends it and its asks
        foreach (var ask in d.Asks)
            Emit(s, x, new Message(Kinds.Ask, ask.Holder, m.Subject)
            {
                Request = true, Deadline = m.Request && m.Deadline < wait ? m.Deadline : wait, Re = st.Seq, Body = shown, Text = m.Text, Attrs = held,
            }, now, ask);
        return sent;
    }

    /// <summary>Whether an address has a live consumer reading it: bound to one, and no sink.</summary>
    static bool Heard(State s, string address) => s.Addresses.TryGetValue(address, out var a) && !a.Sink && s.Live(a.Holder);

    /// <summary>An ask's answer, its `answer` refuse, once or always, ends the ask; the held message is refused, or released once no ask holds it.</summary>
    static Sent Answer(State s, Changes x, Stored st, OpenRequest open, Take take, DateTimeOffset now)
    {
        var answer = (st.Message.Attrs["answer"] as Value.Text)?.V;
        if (answer is not ("refuse" or "once" or "always")) return Fact(x, st.Seq, now, "denied", Verdict.Denied, reason: "an ask is answered refuse, once or always");
        var held = open.Holds!.Value;
        if (!s.Held.TryGetValue(held, out var waiting)) return Fact(x, st.Seq, now, "late", Verdict.Denied, reason: "nothing waits on this ask");
        var (carried, wrong) = Carried(st, open);
        if (wrong is not null) return Fact(x, st.Seq, now, "denied", Verdict.Denied, reason: wrong);
        Close(s, x, open.Seq, answered: true);
        Untake(s, x, take, acknowledged: true);
        Observe(s, x, st, null);
        var sent = Fact(x, st.Seq, now, "allowed", Verdict.Delivered);
        if (answer != "refuse")
        {
            if (!s.Approved.TryGetValue(held, out var approved)) s.Approved[held] = approved = [];
            approved.UnionWith(open.Asking.Select(r => $"rule:{r}").Concat(open.Lacking.Select(l => $"level:{l}")));
        }
        if (answer == "refuse")
        {
            Drop(s, x, waiting, "refused", now, $"refused by {open.Holder}");
            Notify(s, x, Kinds.Refused, waiting, now);
            return sent;
        }
        if (answer == "always") Always(s, x, st, open, waiting, carried);
        if (!s.Requests.Values.Any(r => r.Holds == held)) Release(s, x, waiting, now);
        return sent;
    }

    /// <summary>The rule an "always" carries in its body (`rule`), if any: it may answer only a rule its holder was asked for.</summary>
    static (Condition? Rule, string? Wrong) Carried(Stored st, OpenRequest open)
    {
        if (Body(st.Message)?["rule"] is not JsonObject node) return (null, null);
        Condition rule;
        try { rule = Rules.FromJson(node.ToJsonString(), 0); }
        catch (FormatException e) { return (null, $"the rule does not read: {e.Message}"); }
        if (Gate.Validate(rule) is { Length: > 0 } errors) return (null, string.Join("; ", errors));
        if (rule.Effect != Effect.Allow) return (null, "an answer adds an allow, never a deny or an ask");
        if (rule.Answers is { } a && !open.Asking.Contains(a)) return (null, "an answer's rule answers only a rule its holder was asked for");
        return (rule, null);
    }

    /// <summary>"Always": the rule the answer carries, or else a grant discharging each rule its holder was asked for at each level it stood at, and the exact
    /// act for each level no rule allowed, all for the same sender. Each is set by the answerer, so an allow among them counts as far as the answerer holds
    /// the act.</summary>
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
        foreach (var asked in open.Asking)
            foreach (var level in open.AskedAt)
                Add(s, x, new Condition(++s.LastCondition, Effect.Allow, Exactly(waiting.Message, level, sender)) { Answers = asked, SetBy = by, Origin = origin });
        foreach (var level in open.Lacking)
            Add(s, x, new Condition(++s.LastCondition, Effect.Allow, Exactly(waiting.Message, level, sender)) { SetBy = by, Origin = origin });
    }

    /// <summary>A rule for exactly the act the holder was shown: its kind, its address or the consumer it is about, its subject and every attribute, at one
    /// level, sent by one consumer.</summary>
    static Match Exactly(Message m, long level, long sender) => new(m.Kind, m.To ?? "*", [
        new Test("consumer.id", Op.Eq, Value.Of(level)), new Test("msg.sender", Op.Eq, Value.Of(sender)), new Test("msg.subject", Op.Eq, Value.Of(m.Subject)),
        .. m.About is { } about ? [new Test("msg.about", Op.Eq, Value.Of(about))] : Array.Empty<Test>(),
        .. Facts(m).All.Select(a => new Test("msg." + a.Key, Op.Eq, a.Value)),
    ]);

    /// <summary>A held message every holder allowed: judged again under the rules now (Sol's re-check). A deny stops it; what its holders already approved is
    /// not asked again, and anything new (a rule or a level added while it waited) is asked; a request past its deadline times out.</summary>
    static void Release(State s, Changes x, Stored st, DateTimeOffset now)
    {
        s.Held.Remove(st.Seq);
        if (Lapsed(s, x, st, now)) return;
        var d = Judge(s, st, now);
        if (d.Judged == Judged.Denied)
        {
            s.Approved.Remove(st.Seq);
            Fact(x, st.Seq, now, "denied", Verdict.Denied, d.By, reason: Why(d));
            Notify(s, x, Kinds.Refused, st, now);
            return;
        }
        if (Unapproved(s, st.Seq, d) is { Asks.Length: > 0 } fresh)
        {
            if (Hold(s, x, st, fresh, now).Verdict == Verdict.Denied)
            {
                s.Approved.Remove(st.Seq);
                Notify(s, x, Kinds.Refused, st, now);
            }
            return;
        }
        var sent = Pass(s, x, st, d.By, now, "released");
        if (sent.Verdict != Verdict.Scheduled) s.Approved.Remove(st.Seq);
        Notify(s, x, sent.Verdict is Verdict.Denied or Verdict.Unread ? Kinds.Refused : Kinds.Released, st, now,
            sent.Made is { } made ? Attrs.None.With("made", made) : null);
    }

    /// <summary>The part of an ask a waiting message's holders have not approved yet.</summary>
    static Decision Unapproved(State s, long seq, Decision d)
    {
        var approved = s.Approved.GetValueOrDefault(seq) ?? [];
        return d with
        {
            Asks = [.. d.Asks.Select(a => a with { Rules = [.. a.Rules.Where(r => !approved.Contains($"rule:{r}"))],
                Lacking = [.. a.Lacking.Where(l => !approved.Contains($"level:{l}"))] }).Where(a => a.Rules.Length + a.Lacking.Length > 0)],
        };
    }

    /// <summary>Expiry comes first: a request waiting (held, or a timer) whose deadline has passed ends timed out, its sender told, whatever reaches it
    /// first (its release, a late tick, its withdrawal).</summary>
    static bool Lapsed(State s, Changes x, Stored st, DateTimeOffset now)
    {
        if (!st.Message.Request || st.Message.Deadline > now) return false;
        Drop(s, x, st, "timed_out", now, "its deadline passed while it waited");
        Notify(s, x, Kinds.TimedOut, st, now);
        return true;
    }

    /// <summary>A held message ended without release: every ask holding it closed, and the decision recorded.</summary>
    static void Drop(State s, Changes x, Stored held, string outcome, DateTimeOffset now, string reason)
    {
        foreach (var r in s.Requests.Values.Where(r => r.Holds == held.Seq).ToList()) Close(s, x, r.Seq);
        s.Held.Remove(held.Seq);
        s.Approved.Remove(held.Seq);
        Fact(x, held.Seq, now, outcome, Verdict.Denied, reason: reason);
    }

    /// <summary>A request ends, owed no more where it waits. A take of it lasts until its taker acknowledges it; where the request ended without that taker's
    /// answer, its token fires.</summary>
    static void Close(State s, Changes x, long seq, bool answered = false)
    {
        if (!s.Requests.Remove(seq, out var r)) return;
        x.Closed.Add(seq);
        Unowe(s, x, r.About, r.Holder, seq);
        if (!answered && s.Takes.Values.FirstOrDefault(t => t.Request && t.Seq == seq) is { } take) x.Fired.Add(take.Receipt);
    }

    /// <summary>A request ends without its answer (withdrawn, or its asker ended): closed, and told to its taker, so an act no one waits for can stop.</summary>
    static void Abandon(State s, Changes x, OpenRequest r, DateTimeOffset now)
    {
        Close(s, x, r.Seq);
        Tell(s, x, Kinds.Ended, r.TakenBy, r.Subject, r.Seq, now);
    }

    // ---- time ----

    static void Tick(State s, Changes x, DateTimeOffset now)
    {
        foreach (var t in s.Timers.Values.Where(t => t.Message.Due <= now).OrderBy(t => t.Seq).ToList())
        {
            if (!s.Timers.Remove(t.Seq)) continue;   // withdrawn, or its sender ended, by one due before it
            if (Lapsed(s, x, t, now)) continue;   // a late tick: past its deadline, it is never routed (a sink would take it)
            var d = Judge(s, t, now);
            var fresh = d.Judged == Judged.Asked ? Unapproved(s, t.Seq, d) : d;
            var fired = d.Judged switch
            {
                Judged.Denied => Fact(x, t.Seq, now, "denied", Verdict.Denied, d.By, reason: Why(d)),
                Judged.Asked when fresh.Asks.Length > 0 => Hold(s, x, t, fresh, now),   // only what was not approved before
                _ => Route(s, x, t, d.By, now, "fired"),
            };
            if (fired.Verdict != Verdict.Held) s.Approved.Remove(t.Seq);
            if (fired.Verdict is Verdict.Denied or Verdict.Unread) Notify(s, x, Kinds.Refused, t, now);
        }
        foreach (var r in s.Requests.Values.Where(r => r.TakenBy is null && r.Deadline <= now).OrderBy(r => r.Seq).ToList())
            if (s.Requests.ContainsKey(r.Seq)) TimeOut(s, x, r, now);
        foreach (var take in s.Takes.Values.Where(t => t.Until <= now).OrderBy(t => t.Receipt).ToList()) Current(s, x, take.Taker, take.Receipt, now);   // lapsed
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
            Close(s, x, r.Seq);
            TellAsker(s, x, Kinds.TimedOut, r, now);
        }
    }

    // ---- reads and takes ----

    /// <summary>What a consumer may read now, in the record's order across what is about it and the addresses bound to it: each row no take holds whose
    /// time has come.</summary>
    public static IEnumerable<(string? Reader, PendingRow Row)> Readable(State s, long consumer, DateTimeOffset now)
    {
        var held = s.Takes.Values.Select(t => (t.Reader, t.Seq)).ToHashSet();
        var about = s.Unread.TryGetValue(consumer, out var mine) ? mine.Values.Select(r => ((string?)null, r)) : [];
        return about.Concat(s.Readers(consumer).SelectMany(a => s.Pending.TryGetValue(a, out var lane) ? lane.Values.Select(r => ((string?)a, r)) : []))
            .Where(p => !held.Contains((p.Item1, p.Item2.Seq)) && !(p.Item2.NextAt > now)).OrderBy(p => p.Item2.Seq);
    }

    /// <summary>A read takes the next message the consumer may read. A request read where it waits is its take, its act's start recorded before the reader
    /// sees it; expiry comes first, so one past its deadline ends timed out and the read goes on, each row after it checked again, since that end may have
    /// closed it too (an ask beside it).</summary>
    static Take? Read(State s, Changes x, long consumer, DateTimeOffset now)
    {
        if (!s.Live(consumer)) return null;
        foreach (var (reader, seen) in Readable(s, consumer, now).ToList())
        {
            if (s.Row(reader is null ? consumer : null, reader, seen.Seq) is not { } row) continue;
            if (!s.Requests.TryGetValue(row.Seq, out var r) || r.Holder != reader)
                return Keep(s, new Take(++s.LastTake, consumer, reader, row.Seq, false, row.Attempts + 1, now + s.Lease));
            if (r.Deadline > now) return Taking(s, x, r, consumer, reader, row.Attempts + 1, now);
            TimeOut(s, x, r, now);
        }
        return null;
    }

    /// <summary>A request taken: its act started, so its deadline no longer ends it and it is never handed to another.</summary>
    static Take Taking(State s, Changes x, OpenRequest r, long by, string? reader, int attempt, DateTimeOffset now)
    {
        Mark(s, x, r with { TakenBy = by }, now, "started");
        return Keep(s, new Take(++s.LastTake, by, reader, r.Seq, true, attempt, now + s.Lease));
    }

    static Take Keep(State s, Take take)
    {
        s.Takes = s.Takes.SetItem(take.Receipt, take);
        return take;
    }

    /// <summary>A request taken or given back: written, and its take's start or end recorded.</summary>
    static void Mark(State s, Changes x, OpenRequest r, DateTimeOffset now, string outcome)
    {
        s.Requests[r.Seq] = r;
        x.Opened.Add(r);
        Fact(x, r.Seq, now, outcome, Verdict.Delivered);
    }

    static readonly Sent Stale = new(0, Verdict.Denied, "not a take this consumer holds");

    /// <summary>The take a receipt names, where it is the consumer's: any other changes nothing. A lapse comes first: one past its lease is released, as the
    /// tick would, before a renewal, an acknowledgement or a give-back that reaches it ahead of the tick could revive it, answer it or put it back.</summary>
    static Take? Current(State s, Changes x, long consumer, long receipt, DateTimeOffset now)
    {
        if (!s.Takes.TryGetValue(receipt, out var t) || t.Taker != consumer) return null;
        if (t.Until > now) return t;
        Release(s, x, t, "its lease lapsed", now);
        return null;
    }

    /// <summary>A taker acknowledges its take, ending it. A request taken is acknowledged with its answer, which ends it answered and is about its maker, `re`
    /// the request (an ask's, refuse, once or always), refused late where the request already ended; anything else with none.</summary>
    static Sent Ack(State s, Changes x, long consumer, long receipt, Message? answer, DateTimeOffset now)
    {
        if (Current(s, x, consumer, receipt, now) is not { } take) return Stale;
        var open = take.Request && s.Requests.TryGetValue(take.Seq, out var r) && r.TakenBy == consumer ? r : null;
        if (answer is null)
        {
            if (open is not null) return new Sent(take.Seq, Verdict.Denied, "a request taken is acknowledged with its answer, or given back");
            Untake(s, x, take, acknowledged: true);
            return new Sent(take.Seq, Verdict.Delivered);
        }
        if (!take.Request) return new Sent(take.Seq, Verdict.Denied, "only a request is answered");
        var wrong = Shape(answer, now, answer: true);
        var st = Record(s, x, consumer, wrong is not null ? new Message(answer.Kind ?? "", null, answer.Subject ?? "") { Re = take.Seq }
            : answer with { About = open?.Asker, Re = take.Seq }, now);
        if (wrong is not null) return Fact(x, st.Seq, now, "denied", Verdict.Denied, reason: wrong);
        if (open is null)
        {
            Untake(s, x, take, acknowledged: true);
            return Fact(x, st.Seq, now, "late", Verdict.Denied, reason: "the request is not open");
        }
        if (open.Holds is not null) return Answer(s, x, st, open, take, now);
        Close(s, x, open.Seq, answered: true);
        Untake(s, x, take, acknowledged: true);
        Fact(x, open.Seq, now, "finished", Verdict.Delivered);
        return Told(s, x, st, null, now);
    }

    /// <summary>A taker gives a message back with the time to read it again; a request taken is untaken, its deadline holding again.</summary>
    static Sent GiveBack(State s, Changes x, long consumer, long receipt, DateTimeOffset at, DateTimeOffset now)
    {
        if (Current(s, x, consumer, receipt, now) is not { } take) return Stale;
        Untake(s, x, take, acknowledged: false, at);
        if (take.Request && s.Requests.TryGetValue(take.Seq, out var r) && r.TakenBy == consumer) Mark(s, x, r with { TakenBy = null }, now, "given_back");
        return new Sent(take.Seq, Verdict.Delivered);
    }

    static Sent Renew(State s, Changes x, long consumer, long receipt, DateTimeOffset now)
    {
        if (Current(s, x, consumer, receipt, now) is not { } take) return Stale;
        Keep(s, take with { Until = now + s.Lease });
        return new Sent(take.Seq, Verdict.Delivered);
    }

    /// <summary>A take ends: its message acknowledged, or owed again where it still waits, read next no sooner than the time given (a give-back's), its
    /// attempts counted.</summary>
    static void Untake(State s, Changes x, Take take, bool acknowledged, DateTimeOffset? at = null)
    {
        s.Takes = s.Takes.Remove(take.Receipt);
        x.Untaken.Add(take.Receipt);
        var about = take.Reader is null ? take.Taker : (long?)null;
        if (acknowledged) Unowe(s, x, about, take.Reader, take.Seq);
        else if (s.Row(about, take.Reader, take.Seq) is { } row) Owe(s, x, about, row with { Attempts = take.Attempt, NextAt = at });
    }

    /// <summary>The takes and calls of a handle that detached while its consumer lives, as they were when it detached: ended as its taker's going ends them.</summary>
    static void Cut(State s, Changes x, Command.Cut cut, DateTimeOffset now)
    {
        foreach (var receipt in cut.Takes)
            if (Current(s, x, cut.Consumer, receipt, now) is { } take) Release(s, x, take, "its taker's handle detached", now);
        s.Calls = s.Calls.RemoveRange(cut.Calls.Where(seq => s.Calls.GetValueOrDefault(seq) == cut.Consumer));
    }

    /// <summary>A take whose taker went (its handle detached, its lease lapsed, its consumer ended): a request it took is interrupted, never handed to another,
    /// since its act may have started; anything else is read again (until every abandoned take is interrupted, design 61's slice 6).</summary>
    static void Release(State s, Changes x, Take take, string reason, DateTimeOffset now)
    {
        if (take.Request && s.Requests.TryGetValue(take.Seq, out var r) && r.TakenBy == take.Taker) Interrupt(s, x, r, now, reason);
        Untake(s, x, take, acknowledged: false);
    }

    /// <summary>An act whose taker went (the kernel stopped, or its taker went): closed, owed no more, recorded as interrupted, its asker told; an ask's held
    /// message is refused, since no one allowed it.</summary>
    static void Interrupt(State s, Changes x, OpenRequest r, DateTimeOffset now, string reason)
    {
        Close(s, x, r.Seq);
        Fact(x, r.Seq, now, "interrupted", Verdict.Denied, reason: reason);
        TellAsker(s, x, Kinds.Interrupted, r, now);
        if (r.Holds is not { } held || !s.Held.TryGetValue(held, out var waiting)) return;
        Drop(s, x, waiting, "refused", now, $"its ask {r.Seq} was interrupted");
        Notify(s, x, Kinds.Refused, waiting, now);
    }
}
