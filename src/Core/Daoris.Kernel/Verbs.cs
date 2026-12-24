using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Daoris.Kernel;

/// <summary>The kernel's verbs: its acts, messages of its `kernel.` kinds, judged and recorded like any other and carried out by it. They open and end
/// consumers, say one is away, set their attributes, register and retire rules, make groups and end them, join consumers to them and let them leave, and
/// withdraw what a sender left waiting.</summary>
public static partial class Core
{
    /// <summary>The longest a group's lease holds unrenewed, in milliseconds: a year.</summary>
    const long Year = 365L * 24 * 60 * 60 * 1000;

    /// <summary>Why an end is refused where the consumer it names is not live: never opened, or ended already.</summary>
    public const string OnlyLiveEnds = "only a live consumer ends";

    static Sent Verb(State s, Changes x, Stored st, ImmutableArray<long> by, DateTimeOffset now, string outcome)
    {
        if (Body(st.Message) is not { } body) return Fact(x, st.Seq, now, "denied", Verdict.Denied, by, reason: "a verb's body is a JSON object");
        var from = st.From!.Value;
        var (made, wrong) = st.Message.Kind switch
        {
            Kinds.ConsumerOpen => Start(s, x, from, body, now),
            Kinds.ConsumerEnd => Stop(s, x, body, now),
            Kinds.ConsumerAttrs => SetAttrs(s, x, body),
            Kinds.ConsumerAway => SetAway(s, x, body, now),
            Kinds.ConditionRegister => Register(s, x, from, body, now),
            Kinds.ConditionRetire => Retire(s, x, from, body, now),
            Kinds.GroupCreate => Create(s, x, from, body),
            Kinds.GroupJoin => Join(s, x, body, joins: true, now),
            Kinds.GroupLeave => Join(s, x, body, joins: false, now),
            Kinds.GroupEnd => EndGroup(s, x, body, now),
            Kinds.TakeResume => Resume(s, x, from, st.Seq, body, now),
            _ => Withdraw(s, x, from, body, now),
        };
        return wrong is null ? Fact(x, st.Seq, now, outcome, Verdict.Admitted, by, made: made) : Fact(x, st.Seq, now, "denied", Verdict.Denied, by, reason: wrong);
    }

    /// <summary>A new consumer is its opener's child, so it never does what its opener could not.</summary>
    static (long?, string?) Start(State s, Changes x, long from, JsonObject b, DateTimeOffset now)
    {
        if (Chain(s, from).Length >= Deepest) return (null, $"a chain of consumers is at most {Deepest} deep");
        Attrs attrs;
        try { attrs = b["attrs"] is JsonObject o ? Attrs.FromJson(o.ToJsonString()) : Attrs.None; }
        catch (Exception e) when (e is FormatException or InvalidOperationException) { return (null, "a consumer's attrs are texts, finite numbers or lists of texts"); }
        if (s.RequestScope is { } scope && s.Consumers[from].Attrs[scope] is { } inherited)
        {
            if (attrs[scope] is { } requested && requested != inherited) return (null, "A child keeps its parent's request scope.");
            attrs = attrs.With(scope, inherited);
        }
        var consumer = new Consumer(++s.LastConsumer, from, attrs, now);
        Put(s, x, consumer);
        return (consumer.Id, null);
    }

    static (long?, string?) Stop(State s, Changes x, JsonObject b, DateTimeOffset now)
    {
        if (Number(b, "consumer") is not { } id || !s.Live(id)) return (null, OnlyLiveEnds);
        if (s.Consumers[id].Parent is null) return (null, "the charter's consumers live as long as the run");
        End(s, x, id, Text(b, "reason") ?? "ended", now);
        return (id, null);
    }

    /// <summary>A consumer ends, and with it its helpers, each before its parent: all of them first, then their calls (interrupted) and their takes, together
    /// (returned before start, interrupted after it); then for each the rules it set, the requests about it (their makers told it ended) and
    /// the requests it made (their takers told), what is about it, the groups it joined and what it left waiting; then the kernel broadcasts the end
    /// (<see cref="Kinds.ConsumerEnded"/>, with the reason), save at the open (no reason), which <see cref="Kinds.Opened"/> marks.</summary>
    static void End(State s, Changes x, long id, string? reason, DateTimeOffset now)
    {
        var going = Family(s, id).ToList();
        foreach (var gone in going) Put(s, x, s.Consumers[gone] with { Ended = now });
        foreach (var (seq, callers) in s.Calls)
            foreach (var caller in callers.Where(going.Contains))
            {
                s.RemoveCaller(seq, caller);
                x.Answers.Add((caller, new Answer(seq, null, Kinds.Interrupted, "its consumer ended", null)));
            }
        if (reason is not null)
            Abandon(s, x, [.. s.Takes.Values.Where(t => going.Contains(t.Taker)).OrderBy(t => t.Receipt)], $"its taker ended with consumer {id}", now);
        foreach (var gone in going)
        {
            var opener = s.Consumers[gone].Parent;
            foreach (var rule in s.Conditions.All.Where(c => c.SetBy == gone || c.SetBy == opener && c.Origin == Opened(gone))) Remove(s, x, rule.Id, now);
            foreach (var r in s.Requests.Values.Where(r => r.About == gone && (reason is not null || !r.Taken)
                || r.Maker == gone && (reason is not null || !r.Keyed)).OrderBy(r => r.Seq).ToList())
                Close(s, x, r.Seq, now);
            s.Readings = s.Readings.Remove(new Reading(null, gone));
            foreach (var group in s.Joined.GetValueOrDefault(gone) ?? []) Leave(s, gone, group);
            foreach (var waiting in s.Held.Values.Concat(s.Timers.Values).Where(w => w.From == gone).OrderBy(w => w.Seq))
                EndWait(s, x, waiting, Kinds.Ended, now, "its sender ended");
            if (reason is not null)
                Emit(s, x, new Message(Kinds.ConsumerEnded, Itself) { Attrs = Attrs.None.With("consumer", gone).With("reason", reason) }, now);
        }
        // At the open every sender ends too, so nothing waits to go on.
        if (reason is not null) GoPast(s, x, group => !s.HasMember(group), now);
    }

    /// <summary>The origin of the rules an opener gives the consumer it opens a handle on. They end with that consumer.</summary>
    internal static string Opened(long consumer) => $"consumer/{consumer}";

    /// <summary>A live consumer and its live helpers, each helper before its parent.</summary>
    static IEnumerable<long> Family(State s, long id) =>
        s.Consumers.Values.Where(a => a.Parent == id && a.Ended is null).Select(a => a.Id).ToList().SelectMany(child => Family(s, child)).Append(id);

    /// <summary>A consumer's attributes, replaced whole. What they mean is their setter's; the kernel only lets rules compare them.</summary>
    static (long?, string?) SetAttrs(State s, Changes x, JsonObject b)
    {
        if (Number(b, "consumer") is not { } id || !s.Live(id)) return (null, "only a live consumer's attributes are set");
        if (b["attrs"] is not JsonObject o) return (null, "attributes are a JSON object");
        Attrs attrs;
        try { attrs = Attrs.FromJson(o.ToJsonString()); }
        catch (Exception e) when (e is FormatException or InvalidOperationException) { return (null, "an attribute is a text, a finite number or a list of texts"); }
        if (s.RequestScope is { } scope && s.Consumers[id].Attrs[scope] != attrs[scope])
            return (null, "A consumer keeps its request scope.");
        Put(s, x, s.Consumers[id] with { Attrs = attrs });
        return (id, null);
    }

    /// <summary>A sender's set of rules under one origin, replacing the set it registered before under that origin (no one else's). Each rule is the sender's:
    /// an allow in it counts as far as the sender holds the act.</summary>
    static (long?, string?) Register(State s, Changes x, long from, JsonObject b, DateTimeOffset now)
    {
        if (Text(b, "origin") is not { Length: > 0 } origin) return (null, "a set of rules has an origin");
        if (b["conditions"] is not JsonArray set) return (null, "a set of rules has conditions");
        var made = new List<Condition>();
        var errors = new List<string>();
        var next = s.LastCondition;
        foreach (var node in set)
        {
            Condition c;
            try { c = Rules.FromJson(node?.ToJsonString() ?? "null", ++next) with { Origin = origin, SetBy = from }; }
            catch (FormatException e) { errors.Add($"a rule does not read: {e.Message}"); continue; }
            errors.AddRange(Gate.Validate(c));
            if (c.Answers is not null) errors.Add("only an answer's grant answers an ask");
            made.Add(c);
        }
        if (errors.Count > 0) return (null, string.Join("; ", errors));
        foreach (var c in s.Conditions.All.Where(c => c.SetBy == from && c.Origin == origin).ToList()) Remove(s, x, c.Id, now);
        s.LastCondition = next;
        foreach (var c in made) Add(s, x, c);
        return (made.Count > 0 ? made[0].Id : null, null);
    }

    /// <summary>Rules leave by the sender's own origin, or by id; a rule is retired by its setter or by a consumer its setter descends from.</summary>
    static (long?, string?) Retire(State s, Changes x, long from, JsonObject b, DateTimeOffset now)
    {
        var origin = Text(b, "origin");
        var id = Number(b, "id");
        var leaving = s.Conditions.All.Where(c => origin is not null && c.Origin == origin && c.SetBy == from || id is { } i && c.Id == i).ToList();
        if (leaving.Count == 0) return (null, "no rule of that origin or id");
        if (leaving.Any(c => c.SetBy is not { } setter || !Chain(s, setter).Any(p => p.Id == from)))
            return (null, "a rule is retired by its setter or one its setter descends from");
        foreach (var c in leaving) Remove(s, x, c.Id, now);
        return (leaving.Count, null);
    }

    static void Add(State s, Changes x, Condition c)
    {
        s.Conditions = s.Conditions.With(c);
        x.Conditions.Add(c);
        x.LastCondition = c.Id;
    }

    static void Remove(State s, Changes x, long id, DateTimeOffset now)
    {
        s.Conditions = s.Conditions.Without(c => c.Id == id);
        x.Retired.Add((id, now));
    }

    /// <summary>A new group starts at the record's end. A watch from the start instead reads the whole record of its kinds at each declaration. An
    /// intercepting group reads nothing on the bus, so it starts nowhere.</summary>
    static (long?, string?) Create(State s, Changes x, long from, JsonObject b)
    {
        if (Text(b, "name") is not { Length: > 0 } name) return (null, "a group has a name");
        if (b["kinds"] is not JsonArray list || Texts(list) is not { Length: > 0 } kinds || kinds.Any(k => k.Length == 0))
            return (null, "a group reads one kind or more, each a kind or a glob");
        var watches = Flag(b, "watches");
        var fromStart = Flag(b, "fromStart");
        if (fromStart && !watches) return (null, "only a watching group reads from the start");
        var startAtCommit = Flag(b, "startAtCommit");
        if (watches && startAtCommit) return (null, "only a taking group can start at commit");
        var intercepts = Flag(b, "intercepts");
        if (intercepts && (watches || startAtCommit)) return (null, "an intercepting group neither watches nor starts at commit");
        var (limit, lease) = (Number(b, "limit"), Number(b, "lease"));
        if (!watches && (limit is not (>= 1 and <= int.MaxValue) || lease is not (> 0 and <= Year)))
            return (null, "a taking or intercepting group has a limit of one or more and a lease of more than nothing and at most a year");
        ImmutableArray<string> reads = [.. kinds.Distinct().Order(StringComparer.Ordinal)];
        // An imported group reads nothing yet (note 227). Its service says here what it reads, once.
        if (s.Groups.TryGetValue(name, out var was) && !was.Kinds.IsEmpty &&
            (was.Watches != watches || was.FromStart != fromStart || was.StartAtCommit != startAtCommit || was.Intercepts != intercepts || !was.Kinds.SequenceEqual(reads)))
            return (null, $"{name} reads other kinds or reads them another way: a new subscription is a new group");
        var group = new Group(name, reads, watches, fromStart, watches ? 0 : (int)limit!.Value, TimeSpan.FromMilliseconds(watches ? 0 : lease!.Value),
            startAtCommit, fromStart || intercepts ? 0 : was?.Cursor ?? s.LastPos) { Intercepts = intercepts, Declarer = from };
        s.Put(x, group);
        if (fromStart && s.HasMember(name)) s.Replay(name);
        return (fromStart ? s.LastPos : null, null);
    }

    /// <summary>A live consumer joins a group, the one acting and the one joined either the same or not; or it leaves, which stops its new takes from the group,
    /// while what it took stays its to acknowledge.</summary>
    static (long?, string?) Join(State s, Changes x, JsonObject b, bool joins, DateTimeOffset now)
    {
        if (Text(b, "group") is not { } name || !s.Groups.ContainsKey(name)) return (null, "a join or a leave names a group there is");
        if (Number(b, "consumer") is not { } id || !s.Live(id)) return (null, "only a live consumer joins or leaves a group");
        if (joins)
        {
            if (s.Groups[name].Watches && !s.HasMember(name)) s.Replay(name);
            s.Joined = s.Joined.SetItem(id, (s.Joined.GetValueOrDefault(id) ?? []).Add(name));
        }
        else
        {
            Leave(s, id, name);
            GoPast(s, x, group => !s.HasMember(group), now);
        }
        return (null, null);
    }

    static void Leave(State s, long id, string name)
    {
        if (!s.Joined.TryGetValue(id, out var mine)) return;
        var left = mine.Remove(name);
        s.Joined = left.IsEmpty ? s.Joined.Remove(id) : s.Joined.SetItem(id, left);
        if (!s.Groups[name].Watches || s.HasMember(name)) return;
        s.Readings = s.Readings.Remove(new(name));
        s.Replaying = s.Replaying.Remove(name);
    }

    /// <summary>A group ends and its name is free. A reader that will not come back must not keep a request waiting: one that nothing else reads is refused, as
    /// the next of its kind will be. What a member had started is lost as at a detach.</summary>
    static (long?, string?) EndGroup(State s, Changes x, JsonObject b, DateTimeOffset now)
    {
        if (Text(b, "group") is not { } name || !s.Groups.ContainsKey(name)) return (null, "an end names a group there is");
        Abandon(s, x, [.. s.Takes.Values.Where(t => t.Group == name).OrderBy(t => t.Receipt)], "its group ended", now);
        foreach (var member in s.Joined.Where(j => j.Value.Contains(name)).Select(j => j.Key).ToList()) Leave(s, member, name);
        GoPast(s, x, group => !s.HasMember(group), now);
        var at = new Reading(name);
        var rows = s.Rows(at);
        foreach (var pos in rows.Keys) Clear(s, x, at, pos);
        s.Groups = s.Groups.Remove(name);
        s.Heard = s.Heard.Remove(name);
        x.Groups.Add((name, null));
        foreach (var row in rows.Values)
            if (s.Requests.GetValueOrDefault(row.Seq) is { Taken: false } left && !StillRead(s, left))
                Interrupt(s, x, left, now, $"no taking group reads {left.Kind}", [], begun: false);
        return (null, null);
    }

    /// <summary>A sender withdraws what it left waiting (a request it asked, taken or not, a message held by its ask, a timer) and is told it ended, which ends
    /// a call on it.</summary>
    static (long?, string?) Withdraw(State s, Changes x, long from, JsonObject b, DateTimeOffset now)
    {
        if (Number(b, "seq") is not { } seq) return (null, "a withdrawal names a seq");
        if (s.Requests.TryGetValue(seq, out var r) && r.Maker == from && r.Holds is null)
            Close(s, x, r.Seq, now);
        else if ((s.Held.TryGetValue(seq, out var waiting) || s.Timers.TryGetValue(seq, out waiting)) && waiting.From == from)
            EndWait(s, x, waiting, Kinds.Ended, now, "its sender withdrew it");
        else return (null, $"nothing of the sender's waits at {seq}");
        return (seq, null);
    }

    static void Put(State s, Changes x, Consumer a)
    {
        s.Consumers = s.Consumers.SetItem(a.Id, a);
        x.Consumers.Add(a);
    }

    static string? Text(JsonObject b, string name) => b[name] is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : null;
    static long? Number(JsonObject b, string name) => b[name] is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue<long>(out var n) ? n : null;
    static bool Flag(JsonObject b, string name) => Text(b, name) == "true" || b[name] is JsonValue v && v.GetValueKind() == JsonValueKind.True;
    static string[]? Texts(JsonArray list) =>
        list.All(e => e is JsonValue v && v.GetValueKind() == JsonValueKind.String) ? [.. list.Select(e => e!.GetValue<string>())] : null;
}
