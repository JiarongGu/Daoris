using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Daoris.Kernel;

/// <summary>What the loop hands the core: a send through a handle (a call's among them, and whether a live object goes beside it), a read waiting, a taker
/// starting, acknowledging, giving back or renewing a take by its receipt, the takes and calls of a handle that detached (the loop's own), and time passing.</summary>
public abstract record Command
{
    public sealed record Send(long From, Message Message, bool Call = false, bool Attached = false, long? ForReceipt = null, bool Forward = false) : Command;
    internal sealed record Rejoin(long From, string Key) : Command;
    internal sealed record Withdraw(long From, string Key, long Owner, string? ForSubject) : Command;
    public sealed record Read(long Consumer, (string Watch, long Through)? Replay = null, bool? Watches = null, string? Group = null) : Command;
    public sealed record Start(long Consumer, long Receipt) : Command;
    public sealed record Ack(long Consumer, long Receipt, Message? Answer = null) : Command;
    public sealed record Change(long Consumer, long Receipt, Message Message) : Command;
    public sealed record Refuse(long Consumer, long Receipt, string Reason) : Command;
    public sealed record GiveBack(long Consumer, long Receipt, DateTimeOffset At) : Command;
    public sealed record Renew(long Consumer, long Receipt) : Command;
    public sealed record Cut(long Consumer, ImmutableArray<long> Takes, ImmutableArray<long> Calls, bool Ends = false) : Command;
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
    /// <summary>An interceptor's, of a message still held. No held message outlives the run, so this take is in memory only.</summary>
    internal bool Offered { get; init; }
    internal bool Recorded => !Offered && (Group is not null || Request);
    internal Reading Reading => Group is null ? new(null, Taker) : new(Group);
    // Only a live take can still reply after close. The next kernel drops closed takes.
    internal bool WatchLate { get; init; }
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
    internal string? RequestScope { get; set; }
    internal string? RequestRevision { get; set; }
    /// <summary>How long a take of what is about one consumer holds unrenewed: the opener's. A group's takes hold the group's own.</summary>
    public TimeSpan Lease { get; set; }
    public ImmutableDictionary<string, Group> Groups { get; internal set; } = ImmutableDictionary<string, Group>.Empty;
    internal ImmutableDictionary<string, (long After, long Through)> Replaying { get; set; } = ImmutableDictionary<string, (long, long)>.Empty;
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
    /// <summary>The held messages waiting for an interceptor, each with the group that has it now. The groups each has passed, and when each group with
    /// something waiting last took or settled one, are in memory only.</summary>
    internal ImmutableDictionary<long, string> Offers { get; set; } = ImmutableDictionary<long, string>.Empty;
    internal ImmutableDictionary<long, ImmutableHashSet<string>> Passed { get; set; } = ImmutableDictionary<long, ImmutableHashSet<string>>.Empty;
    internal ImmutableDictionary<string, DateTimeOffset> Heard { get; set; } = ImmutableDictionary<string, DateTimeOffset>.Empty;
    /// <summary>The consumers that are away, each with why, until they send or read again. In memory only: the next open has readers of its own.</summary>
    internal ImmutableDictionary<long, string> Away { get; set; } = ImmutableDictionary<long, string>.Empty;
    internal ImmutableDictionary<string, (Stored First, Sent Result)> Keys { get; set; } = ImmutableDictionary<string, (Stored, Sent)>.Empty;
    internal ImmutableDictionary<long, Answer> Endings { get; set; } = ImmutableDictionary<long, Answer>.Empty;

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
            Offers = l.Offers.ToImmutableDictionary(o => o.Seq, o => o.Group),
        };
        s.Restore([.. l.Groups.Where(g => g.Takes)], l.Admitted, l.Rows);
        s.Takes = l.Takes.ToImmutableDictionary(t => t.Receipt);
        var held = l.Requests.Select(r => r.Holds).OfType<long>().Concat(s.Offers.Keys).ToHashSet();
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
            var matching = admitted.Where(a => a.Pos > group.Cursor && group.Reads(a.Kind));
            var fresh = matching.Select(a => (a.Pos, Row: new Row(a.Seq)));
            var back = givenBack.Where(r => r.Group == group.Name).Select(r => (r.Pos, r.Row));
            var at = new Reading(group.Name);
            var rows = Rows(at).AddRange(fresh.Concat(back).Select(r => KeyValuePair.Create(r.Pos, r.Row)));
            if (!rows.IsEmpty) Readings = Readings.SetItem(at, rows);
        }
    }

    internal ImmutableSortedDictionary<long, Row> Rows(Reading at) => Readings.GetValueOrDefault(at) ?? ImmutableSortedDictionary<long, Row>.Empty;

    internal void Put(Changes changes, Group group)
    {
        if (!group.FromStart || !Groups.ContainsKey(group.Name)) changes.Groups.Add((group.Name, group));
        Groups = Groups.SetItem(group.Name, group);
    }

    internal bool Live(long id) => Consumers.TryGetValue(id, out var a) && a.Ended is null;

    internal bool HasMember(string group) => Joined.Values.Any(names => names.Contains(group));

    internal bool CanReplay(long consumer, string watch) =>
        Joined.GetValueOrDefault(consumer)?.Contains(watch) == true && Groups[watch].FromStart;

    internal void Replay(string name)
    {
        Readings = Readings.Remove(new(name));
        Replaying = Replaying.SetItem(name, (Groups[name].Cursor, LastPos));
    }

    /// <summary>The taking groups that read a kind.</summary>
    internal IEnumerable<Group> Taking(string kind) => Groups.Values.Where(g => g.Takes && g.Reads(kind));

    /// <summary>When what waits for an intercepting group goes on without it: a lease after it last took or settled one, or after what it gave back may be
    /// read again. Never while it holds one, whose own lease speaks for it.</summary>
    internal DateTimeOffset? QuietUntil(string group) => Rows(new(group)) is { IsEmpty: false } rows && !Takes.Values.Any(t => t.Group == group)
        ? rows.Values.Select(r => r.NextAt).Append(Heard[group]).Max() + Groups[group].Lease : null;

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
        .Concat(Offers.Values.Distinct().Select(QuietUntil))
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
        // Reuse the original envelope and the resend gate. A lookup cannot publish or claim a missing key.
        if (c is Command.Rejoin join)
        {
            if (!s.Keys.TryGetValue(join.Key, out var prior)) return new(x, new Sent(0, Verdict.Unread, "no send under this key"));
            c = new Command.Send(join.From, prior.First.Message, Call: true);
        }
        switch (c)
        {
            case Command.Send send:
                Back(s, send.From);
                var sent = Send(s, x, send, now);
                return new(x, sent, Answered: send.Call ? Wait(s, send, sent) : null);
            case Command.Withdraw w: return new(x, Withdraw(s, x, w, now));
            case Command.Read read:
                if (!s.Live(read.Consumer)) return new(x, null);
                Back(s, read.Consumer);
                var took = Read(s, x, read, now);
                return new(x, null, took, CaughtUp: took is null && read.Replay is { } range
                    && s.CanReplay(read.Consumer, range.Watch) && !s.Replaying.ContainsKey(range.Watch));
            case Command.Start start: return new(x, StartTake(s, x, start.Consumer, start.Receipt, now));
            case Command.Ack ack: return new(x, Ack(s, x, ack.Consumer, ack.Receipt, ack.Answer, now));
            case Command.Change change: return new(x, Change(s, x, change.Consumer, change.Receipt, change.Message, now));
            case Command.Refuse refuse: return new(x, Refuse(s, x, refuse.Consumer, refuse.Receipt, refuse.Reason, now));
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
        HoldStarts(s, x, now);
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
        s.RequestScope = charter.RequestScope;
        s.RequestRevision = charter.RequestRevision;
        var rules = charter.NumberedRules().ToList();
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
            if (!keyed.First.Message.Request || w.ForSubject is not { } subject || !s.Live(w.Owner))
                return new(0, Verdict.Denied, "the send still waits under another maker");
            var act = new Message(Kinds.WithdrawFor, subject) { Attrs = Previous(s, send.From).With("seq", keyed.First.Seq) };
            if (Judge(s, new Stored(0, w.Owner, now, act), now).Judged != Judged.Allowed)
                return new(0, Verdict.Denied, "the unit cannot withdraw for this maker");
        }
        // The maker may have ended at open. Only this kernel-built withdrawal can still act as that maker.
        return Admit(s, x, Record(s, x, send.From, send.Message, now), false, now, immediate: true);
    }

    // A child acts under its ancestors' rules. It cannot replace their revision with its own.
    static string? Revision(State s, long? maker)
    {
        if (s.RequestRevision is not { } name) return null;
        string? revision = null;
        while (maker is { } id)
        {
            var consumer = s.Consumers[id];
            if (consumer.Attrs[name] is Value.Text value) revision = value.V;
            maker = consumer.Parent;
        }
        return revision;
    }

    static Sent Send(State s, Changes x, Command.Send send, DateTimeOffset now)
    {
        var (from, m) = (send.From, send.Message);
        if (!s.Live(from)) return new Sent(0, Verdict.Denied, "the sender is not a live consumer");
        if (send.ForReceipt is { } receipt)
        {
            if (Current(s, from, receipt) is not { Request: true } take || !s.Requests.TryGetValue(take.Seq, out var request))
                return new(0, Verdict.Denied, "the request is no longer open");
            if (request.Revision != Revision(s, request.Maker))
                return new(0, Verdict.Denied, "the admitted revision changed, send a new request");
            // Forwarding commits the work with the calls. A new reader may have to collect their replies
            // after the original deadline for taking the work. A refused unit rolls this back with the calls.
            if (send.Forward && request.Deadline != DateTimeOffset.MaxValue)
                Keep(s, x, request with { Deadline = DateTimeOffset.MaxValue });
        }
        if (m.Key is { } key && s.Keys.TryGetValue(key, out var earlier))
        {
            if (Shape(m, now, resend: true) is { } error) return new Sent(0, Verdict.Denied, error);
            return Resend(s, x, from, earlier.First, earlier.Result, now);
        }
        var wrong = Shape(m, now);
        // what cannot be sent is written as its bare envelope only, so nothing malformed reaches the record
        var st = Record(s, x, from, wrong is not null ? new Message(m.Kind ?? "", m.Subject ?? "") { About = m.About, Key = m.Key } : m, now);
        var sent = wrong is null ? Admit(s, x, st, send.Attached, now, immediate: false, send.Call) : Fact(x, st.Seq, now, "denied", Verdict.Denied, reason: wrong);
        return Remember(s, st, sent);
    }

    static Sent Resend(State s, Changes x, long from, Stored first, Sent result, DateTimeOffset now)
    {
        var decision = Judge(s, first with { From = from }, now);
        if (decision.Judged == Judged.Denied) return new(0, Verdict.Denied, Why(decision));
        // A resend skips the service's checks, including when joining a live wait.
        // Bind it to the original consumer even after the request changes hands.
        if (first.Message.Request && s.RequestScope is { } scope)
        {
            var original = s.Consumers[first.From!.Value];
            var caller = s.Consumers[from];
            if (original.Charter != caller.Charter || original.Attrs[scope] != caller.Attrs[scope])
                return new(0, Verdict.Denied, "The request key belongs to another scope.");
        }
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
        var previous = s.Consumers[id];
        var attrs = Attrs.None;
        foreach (var (key, value) in previous.Attrs.All) attrs = attrs.With($"previous.{key}", value);
        return attrs.With("previous.charter", previous.Charter);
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
        var m = message.Message;
        if (followsMember && m.Re > s.LastSeq) m = m with { Re = null };
        var kept = Record(s, x, message.From, m, message.At);
        x.Decisions.Add(decision with { Seq = kept.Seq });
        if (decision.Outcome == "late" && command is Command.Ack ack) Late(s, x, s.Takes[ack.Receipt], kept);
        return Remember(s, kept, sent with { Seq = kept.Seq, Reason = decision.Error });
    }

    static Stored Record(State s, Changes x, long? from, Message m, DateTimeOffset now)
    {
        var st = new Stored(++s.LastSeq, from, now, m);
        x.Messages.Add(st);
        return st;
    }

    /// <summary>Return the original ending or wait on the original request.</summary>
    static Answer? Wait(State s, Command.Send send, Sent sent)
    {
        if (sent.Verdict is Verdict.Denied or Verdict.Unread) return new(sent.Seq, null, Kinds.Refused, sent.Reason, null);
        if (s.Endings.TryGetValue(sent.Seq, out var ending)) return ending;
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
    static Sent Admit(State s, Changes x, Stored st, bool attached, DateTimeOffset now, bool immediate, bool called = false)
    {
        var m = st.Message;
        if (m.About is { } about && !s.Live(about)) return Unread(x, st, [], now, Nobody(s, m.Kind, about, m.Request)!);
        if (attached && Ambiguous(s, m)) return Fact(x, st.Seq, now, "denied", Verdict.Denied, reason: OneReader);
        var d = Judge(s, st, now);
        var sent = d.Judged switch
        {
            Judged.Denied => Fact(x, st.Seq, now, "denied", Verdict.Denied, d.By, reason: Why(d)),
            Judged.Asked when immediate => Fact(x, st.Seq, now, "denied", Verdict.Denied, d.By, reason: "a unit withdrawal cannot wait for approval"),
            Judged.Asked => Hold(s, x, st, d, now),
            _ => Pass(s, x, st, d.By, now, "allowed", called),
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
        if (m.Kind == Kinds.GroupJoin && Text(body, "group") is { } joined && s.Groups.TryGetValue(joined, out var group))
        {
            attrs = attrs.With("kinds", Value.List(group.Kinds));
            if (group.Intercepts) attrs = attrs.With("intercepts", "true");
        }
        return attrs;
    }

    static JsonObject? Body(Message m)
    {
        try { return JsonNode.Parse(m.Body) as JsonObject; }
        catch (JsonException) { return null; }
    }

    static string Why(Decision d) => d.Errors.Length > 0 ? string.Join("; ", d.Errors) : $"denied by rule {string.Join(", ", d.By)}";

    // ---- the way through: a timer waits, a verb is carried out, an interceptor has what somebody waits on, anything else gets its read position ----

    static Sent Pass(State s, Changes x, Stored st, ImmutableArray<long> by, DateTimeOffset now, string outcome, bool called = false)
    {
        if (st.Message.Due is { } at && at > now)
        {
            s.Timers = s.Timers.SetItem(st.Seq, st);
            return Fact(x, st.Seq, now, "scheduled", Verdict.Scheduled, by, approved: Approvals(s, st.Seq));
        }
        var awaited = called || st.Message.Request || s.Calls.ContainsKey(st.Seq);
        return awaited && Interceptor(s, st) is { } group ? Offer(s, x, st, group, by, now) : Route(s, x, st, by, now, outcome);
    }

    /// <summary>The gate's admission gives a message its read position, and it waits no more: one about a live consumer is a row of what is about it alone; a
    /// broadcast is a row of each group that reads its kind. One about a consumer that ended while it waited, or a request nobody can take, is unread;
    /// one held or scheduled with a live object beside it whose kind another taking group now reads is refused `ambiguous`; any other broadcast no group reads
    /// stays in the record.</summary>
    static Sent Route(State s, Changes x, Stored st, ImmutableArray<long> by, DateTimeOffset now, string outcome, Asked? ask = null)
    {
        var m = st.Message;
        var beside = s.Beside.Contains(st.Seq);
        Forget(s, st.Seq);
        if (beside && Ambiguous(s, m)) return Fact(x, st.Seq, now, "ambiguous", Verdict.Denied, by, reason: OneReader);
        if (Kinds.Verbs.Contains(m.Kind)) return Verb(s, x, st, by, now, outcome);
        if (Nobody(s, m.Kind, m.About, m.Request) is { } nobody) return Unread(x, st, by, now, nobody);
        Reading[] readers = m.About is { } about ? [new(null, about)]
            : [.. s.Groups.Values.Where(g => !g.Intercepts && g.Reads(m.Kind) && (!g.Watches || s.HasMember(g.Name))).Select(g => new Reading(g.Name))];
        var pos = ++s.LastPos;
        foreach (var at in readers) Put(s, x, at, pos, new Row(st.Seq));
        if (m.Request)
        {
            Keep(s, x, new OpenRequest(st.Seq, st.From, m.About, pos, m.Subject, m.Deadline!.Value, ask is null ? null : m.Re,
                ask?.Rules ?? [], ask?.Lacking ?? [], Keyed: m.Key is not null, WatchEnd: m.Attrs["watchEnd"] is Value.Text("true"),
                Revision: Revision(s, st.From)) { Kind = m.Kind });
        }
        return Fact(x, st.Seq, now, outcome, Verdict.Admitted, by, pos: pos);
    }

    static Sent Unread(Changes x, Stored st, ImmutableArray<long> by, DateTimeOffset now, string reason) =>
        Fact(x, st.Seq, now, "unread", Verdict.Unread, by, reason: reason);

    /// <summary>A row of a reading; a group's, once given back, written to its table of what it gave back.</summary>
    static void Put(State s, Changes x, Reading at, long pos, Row row)
    {
        s.Readings = s.Readings.SetItem(at, s.Rows(at).SetItem(pos, row));
        if (at.Group is { } g && row.Attempts > 0 && s.Groups[g].Takes) x.Rows.Add((g, pos, row));
    }

    static void Clear(State s, Changes x, Reading at, long pos)
    {
        if (!s.Rows(at).TryGetValue(pos, out var row)) return;
        var left = s.Rows(at).Remove(pos);
        s.Readings = left.IsEmpty ? s.Readings.Remove(at) : s.Readings.SetItem(at, left);
        if (at.Group is { } g && row.Attempts > 0 && s.Groups[g].Takes) x.Rows.Add((g, pos, null));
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
                s.Endings = s.Endings.Add(answer.Seq, answer);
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
        if (Nobody(s, Kinds.Ask, null, request: true) is { } nobody) return Drop(s, x, st, "denied", now, $"it is asked and {nobody}", d.By);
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
        // Detach this ask before the held message is judged again. Publish the ending
        // only once the decision on that message is known.
        Finish(s, x, open, now, Kinds.Ended, take.Receipt, st, null);
        Untake(s, x, take, now);
        var sent = Fact(x, st.Seq, now, "allowed", Verdict.Admitted);
        if (answer == "refuse")
        {
            EndWait(s, x, waiting, Kinds.Refused, now, $"its ask {open.Seq} was refused", text: st.Message.Text);
            PublishEnd(s, x, open, now, "", st.Message);
            return sent;
        }
        var approved = s.Approved.GetValueOrDefault(held) ?? [];
        s.Approved = s.Approved.SetItem(held, approved.Union([.. open.Asking.Select(p => Approval(p.Rule, p.Level)), .. open.Lacking.Select(l => Approval(null, l))]));
        if (answer == "always") Always(s, x, st, open, waiting, carried);
        var released = Again(s, x, waiting, now, "released");
        // An interceptor may have it next. The gate has let it through all the same, and asks nobody again.
        var verdict = s.Offers.ContainsKey(held) ? Verdict.Admitted : released.Verdict;
        PublishEnd(s, x, open, now, "", st.Message with { Attrs = st.Message.Attrs.With("verdict", verdict.ToString()) });
        if (released.Verdict is Verdict.Admitted or Verdict.Scheduled)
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
    /// where it is refused, and why.</summary>
    static Sent Again(State s, Changes x, Stored st, DateTimeOffset now, string outcome)
    {
        s.Held = s.Held.Remove(st.Seq);
        s.Timers = s.Timers.Remove(st.Seq);
        var d = Unapproved(s, st.Seq, Judge(s, st, now));
        var sent = d.Judged == Judged.Denied ? Drop(s, x, st, "denied", now, Why(d), d.By)
            : d.Ask is not null ? Hold(s, x, st, d, now) : Pass(s, x, st, d.By, now, outcome);
        if (sent.Verdict is Verdict.Denied or Verdict.Unread) Notify(s, x, Kinds.Refused, st, now, text: sent.Reason);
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

    static void EndWait(State s, Changes x, Stored waiting, string word, DateTimeOffset now, string reason, string? text = null)
    {
        var outcome = word switch
        {
            Kinds.Ended => "cancelled",
            Kinds.Refused => "refused",
            Kinds.TimedOut => "timed_out",
            _ => throw new ArgumentException(nameof(word)),
        };
        // The service it was for never saw it. Without this its sender would look for the fault there.
        if (text is null && s.Offers.TryGetValue(waiting.Seq, out var group)) text = $"{group} had not let it on: {reason}";
        Drop(s, x, waiting, outcome, now, reason);
        Notify(s, x, word, waiting, now, text: text);
    }

    /// <summary>A message held, or a timer, ended without its admission: its ask closed, what it waited with forgotten, and the decision recorded.</summary>
    static Sent Drop(State s, Changes x, Stored waiting, string outcome, DateTimeOffset now, string reason, ImmutableArray<long> by = default)
    {
        foreach (var r in s.Requests.Values.Where(r => r.Holds == waiting.Seq).ToList()) Close(s, x, r.Seq, now);
        Recall(s, x, waiting.Seq, now);
        Forget(s, waiting.Seq);
        return Fact(x, waiting.Seq, now, outcome, Verdict.Denied, by, reason: reason);
    }

    /// <summary>A message admitted or ended waits no more: it is held or a timer no more, and what it waited with (what its asks approved, the interceptors
    /// it passed, the live object beside it) is forgotten. The one place a waiting message's state goes.</summary>
    static void Forget(State s, long seq)
    {
        s.Held = s.Held.Remove(seq);
        s.Timers = s.Timers.Remove(seq);
        s.Approved = s.Approved.Remove(seq);
        s.Passed = s.Passed.Remove(seq);
        s.Beside = s.Beside.Remove(seq);
    }

    static void Close(State s, Changes x, long seq, DateTimeOffset now, string word = Kinds.Ended, long answered = 0, Stored? reply = null,
        IReadOnlyList<Take>? going = null, string? reason = null)
    {
        if (!s.Requests.TryGetValue(seq, out var r)) return;
        Finish(s, x, r, now, word, answered, reply, going, reason);
        if (r.Watched) PublishEnd(s, x, r, now, word, reply?.Message);
    }

    static void PublishEnd(State s, Changes x, OpenRequest request, DateTimeOffset now, string word, Message? reply) =>
        Emit(s, x, new Message(Kinds.RequestClosed, request.Subject)
        {
            Re = request.Seq, Body = reply is null ? word : "", Attrs = reply?.Attrs ?? Attrs.None, Text = reply?.Text,
        }, now);

    /// <summary>A request ends, owed no more where it waits. Only watches keep its admission. Each take of it but the one whose answer ended it ends without its
    /// taker's answer: its token fires, and its taker is told, so an act no one waits for can stop, save the takes going with it (<see cref="Abandon"/>); the
    /// notice is its take's, read by no read and never ending a call, so a taker that also calls on the request has its call end by the answer or its own word
    /// as maker. A take lasts, and holds its place in its group's limit, until its taker acknowledges it or gives it back.</summary>
    static void Finish(State s, Changes x, OpenRequest r, DateTimeOffset now, string word, long answered, Stored? reply, IReadOnlyList<Take>? going,
        string? reason = null)
    {
        var seq = r.Seq;
        s.Requests = s.Requests.Remove(seq);
        if (r.About is { } about) Clear(s, x, new(null, about), r.Pos);
        else foreach (var group in s.Groups.Values) if (group.Takes) Clear(s, x, new(group.Name), r.Pos);
        foreach (var take in s.Takes.Values.Where(t => t.Seq == seq && t.Receipt != answered).OrderBy(t => t.Receipt).ToList())
        {
            x.Fired.Add(take.Receipt);
            if (going?.Any(t => t.Receipt == take.Receipt) == true) continue;
            if (s.Live(take.Taker))
            {
                if (r.Watched) s.Takes = s.Takes.SetItem(take.Receipt, take with { WatchLate = true });
                Fact(x, Record(s, x, null, new Message(Kinds.Ended, r.Subject) { About = take.Taker, Re = seq }, now).Seq, now, "allowed", Verdict.Admitted);
            }
            else Untake(s, x, take, now);
        }
        Tell(s, x, new Answer(seq, reply, reply is null ? word : null, reason, null), r.Maker, r.Subject, now, recordEnding: true);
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
                EndWait(s, x, w, Kinds.TimedOut, now, "its deadline passed while it waited");
            var lapsed = s.Takes.Values.Where(t => t.Until <= due).OrderBy(t => t.Receipt).ToList();
            Abandon(s, x, lapsed, "its lease lapsed", now);
            if (lapsed.Any(t => t.Request && !t.Started)) ExpireUntaken();
            GoPast(s, x, group => s.QuietUntil(group) <= due, now);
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
            EndWait(s, x, waiting, Kinds.TimedOut, now, "no answer by the deadline");
    }

}
