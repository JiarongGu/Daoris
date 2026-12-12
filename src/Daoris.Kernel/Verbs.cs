using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Daoris.Kernel;

/// <summary>The kernel's verbs: its acts, messages of its `kernel.` kinds, judged and recorded like any other and carried out by it. They open and end
/// consumers, set their attributes, register and retire rules, make groups, join consumers to them and let them leave, and withdraw what a sender left
/// waiting.</summary>
public static partial class Core
{
    /// <summary>The longest a group's lease holds unrenewed, in milliseconds: a year.</summary>
    const long Year = 365L * 24 * 60 * 60 * 1000;

    static Sent Verb(State s, Changes x, Stored st, ImmutableArray<long> by, DateTimeOffset now, string outcome)
    {
        if (Body(st.Message) is not { } body) return Fact(x, st.Seq, now, "denied", Verdict.Denied, by, reason: "a verb's body is a JSON object");
        var from = st.From!.Value;
        var (made, wrong) = st.Message.Kind switch
        {
            Kinds.ConsumerOpen => Start(s, x, from, body, now),
            Kinds.ConsumerEnd => Stop(s, x, body, now),
            Kinds.ConsumerAttrs => SetAttrs(s, x, body),
            Kinds.ConditionRegister => Register(s, x, from, body, now),
            Kinds.ConditionRetire => Retire(s, x, from, body, now),
            Kinds.GroupCreate => Create(s, x, body),
            Kinds.GroupJoin => Join(s, body, joins: true),
            Kinds.GroupLeave => Join(s, body, joins: false),
            _ => Withdraw(s, x, from, body, now),
        };
        return wrong is null ? Fact(x, st.Seq, now, outcome, Verdict.Delivered, by, made: made) : Fact(x, st.Seq, now, "denied", Verdict.Denied, by, reason: wrong);
    }

    /// <summary>A new consumer is its opener's child, so it never does what its opener could not.</summary>
    static (long?, string?) Start(State s, Changes x, long from, JsonObject b, DateTimeOffset now)
    {
        if (Chain(s, from, now).Length >= Deepest) return (null, $"a chain of consumers is at most {Deepest} deep");
        Attrs attrs;
        try { attrs = b["attrs"] is JsonObject o ? Attrs.FromJson(o.ToJsonString()) : Attrs.None; }
        catch (Exception e) when (e is FormatException or InvalidOperationException) { return (null, "a consumer's attrs are texts, finite numbers or lists of texts"); }
        var consumer = new Consumer(++s.LastConsumer, from, attrs, now);
        Put(s, x, consumer);
        return (consumer.Id, null);
    }

    static (long?, string?) Stop(State s, Changes x, JsonObject b, DateTimeOffset now)
    {
        if (Number(b, "consumer") is not { } id || !s.Live(id)) return (null, "only a live consumer ends");
        if (s.Consumers[id].Parent is null) return (null, "the charter's consumers live as long as the run");
        End(s, x, id, Text(b, "reason") ?? "ended", now);
        return (id, null);
    }

    /// <summary>A consumer ends, and with it its helpers, the rules it set, its calls (interrupted), what is about it, the groups it joined, the requests it took
    /// (their askers told interrupted) and its other takes (read again), the requests about it (their askers told it ended), the requests it made (their takers
    /// told), and what it left waiting; then the kernel broadcasts the end (<see cref="Kinds.ConsumerEnded"/>, with the reason), save at the open (no reason),
    /// which <see cref="Kinds.Opened"/> marks.</summary>
    static void End(State s, Changes x, long id, string? reason, DateTimeOffset now)
    {
        foreach (var child in s.Consumers.Values.Where(a => a.Parent == id && a.Ended is null).Select(a => a.Id).ToList()) End(s, x, child, reason, now);
        Put(s, x, s.Consumers[id] with { Ended = now });
        foreach (var rule in s.Conditions.All.Where(c => c.SetBy == id)) Remove(s, x, rule.Id, now);
        foreach (var call in s.Calls.Where(p => p.Value == id).Select(p => p.Key).ToList())
        {
            s.Calls = s.Calls.Remove(call);
            x.Answers.Add(new Answer(call, null, Kinds.Interrupted, "its consumer ended", null));
        }
        foreach (var r in s.Requests.Values.Where(r => r.TakenBy == id || r.About == id || r.Asker == id).OrderBy(r => r.Seq).ToList())
        {
            if (!s.Requests.ContainsKey(r.Seq)) continue;
            if (r.TakenBy == id) Interrupt(s, x, r, now, $"consumer {id}, its taker, ended");   // its act may have started: never handed to another
            else if (r.Asker == id) Close(s, x, r.Seq, now);
            else
            {
                Close(s, x, r.Seq, now);
                TellAsker(s, x, Kinds.Ended, r, now);
            }
        }
        foreach (var take in s.Takes.Values.Where(t => t.Taker == id).OrderBy(t => t.Receipt).ToList()) Release(s, x, take, $"consumer {id}, its taker, ended", now);
        s.Lanes = s.Lanes.Remove(new Reading(null, id));
        s.Joined = s.Joined.Remove(id);
        foreach (var held in s.Held.Values.Where(h => h.From == id).ToList()) Drop(s, x, held, "cancelled", now, "its sender ended");
        foreach (var timer in s.Timers.Values.Where(t => t.From == id).ToList())
        {
            s.Timers.Remove(timer.Seq);
            s.Approved.Remove(timer.Seq);
            Fact(x, timer.Seq, now, "cancelled", Verdict.Denied, reason: "its sender ended");
        }
        if (reason is not null)
            Emit(s, x, new Message(Kinds.ConsumerEnded, Itself) { Attrs = Attrs.None.With("consumer", id).With("reason", reason) }, now);
    }

    /// <summary>A consumer's attributes, replaced whole. What they mean is their setter's; the kernel only lets rules compare them.</summary>
    static (long?, string?) SetAttrs(State s, Changes x, JsonObject b)
    {
        if (Number(b, "consumer") is not { } id || !s.Live(id)) return (null, "only a live consumer's attributes are set");
        if (b["attrs"] is not JsonObject o) return (null, "attributes are a JSON object");
        Attrs attrs;
        try { attrs = Attrs.FromJson(o.ToJsonString()); }
        catch (Exception e) when (e is FormatException or InvalidOperationException) { return (null, "an attribute is a text, a finite number or a list of texts"); }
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
        if (leaving.Any(c => c.SetBy is not { } setter || !s.AtOrAbove(from, setter))) return (null, "a rule is retired by its setter or one its setter descends from");
        foreach (var c in leaving) Remove(s, x, c.Id, now);
        return (leaving.Count, null);
    }

    static void Add(State s, Changes x, Condition c)
    {
        s.Conditions = s.Conditions.With(c);
        x.Conditions.Add(c);
    }

    static void Remove(State s, Changes x, long id, DateTimeOffset now)
    {
        s.Conditions = s.Conditions.Without(c => c.Id == id);
        x.Retired.Add((id, now));
    }

    /// <summary>A group, its cursor at the record's end: one that watches, or one that takes under its limit and its lease (milliseconds). Made again with the
    /// same kinds and the same way of reading, it changes only its limit and its lease, so a service declares its groups at every start; other kinds or the
    /// other way under its name are refused, since a new subscription is a new group.</summary>
    static (long?, string?) Create(State s, Changes x, JsonObject b)
    {
        if (Text(b, "name") is not { Length: > 0 } name) return (null, "a group has a name");
        if (b["kinds"] is not JsonArray list || Texts(list) is not { Length: > 0 } kinds || kinds.Any(k => k.Length == 0))
            return (null, "a group reads one kind or more, each a kind or a glob");
        var watches = Flag(b, "watches");
        var (limit, lease) = (Number(b, "limit"), Number(b, "lease"));
        if (!watches && (limit is not (>= 1 and <= int.MaxValue) || lease is not (> 0 and <= Year)))
            return (null, "a taking group has a limit of one or more and a lease of more than nothing and at most a year");
        ImmutableArray<string> reads = [.. kinds.Distinct().Order(StringComparer.Ordinal)];
        if (s.Groups.TryGetValue(name, out var was) && (was.Watches != watches || !was.Kinds.SequenceEqual(reads)))
            return (null, $"{name} reads other kinds or reads them the other way: a new subscription is a new group");
        var group = new Group(name, reads, watches, watches ? 0 : (int)limit!.Value, TimeSpan.FromMilliseconds(watches ? 0 : lease!.Value), was?.Cursor ?? s.LastPos);
        x.Groups.Add(s.Groups[name] = group);
        return (null, null);
    }

    /// <summary>A live consumer joins a group, the one acting and the one joined either the same or not; or it leaves, which stops its new takes from the group,
    /// while what it took stays its to acknowledge.</summary>
    static (long?, string?) Join(State s, JsonObject b, bool joins)
    {
        if (Text(b, "group") is not { } name || !s.Groups.ContainsKey(name)) return (null, "a join or a leave names a group there is");
        if (Number(b, "consumer") is not { } id || !s.Live(id)) return (null, "only a live consumer joins or leaves a group");
        var mine = s.Joined.GetValueOrDefault(id) ?? [];
        s.Joined = s.Joined.SetItem(id, joins ? mine.Add(name) : mine.Remove(name));
        return (null, null);
    }

    /// <summary>A sender withdraws what it left waiting (a request it asked, taken or not, a message held by its ask, a timer) and is told it ended, which ends
    /// a call on it. Expiry comes first: a request past its deadline that no one took is told timed out, as the tick would have.</summary>
    static (long?, string?) Withdraw(State s, Changes x, long from, JsonObject b, DateTimeOffset now)
    {
        if (Number(b, "seq") is not { } seq) return (null, "a withdrawal names a seq");
        if (s.Requests.TryGetValue(seq, out var r) && r.Asker == from && r.Holds is null)
        {
            if (r.TakenBy is null && r.Deadline <= now) TimeOut(s, x, r, now);
            else
            {
                Close(s, x, r.Seq, now);
                TellAsker(s, x, Kinds.Ended, r, now);
            }
        }
        else if ((s.Held.TryGetValue(seq, out var waiting) || s.Timers.TryGetValue(seq, out waiting)) && waiting.From == from)
        {
            s.Timers.Remove(seq);
            if (!Lapsed(s, x, waiting, now))
            {
                Drop(s, x, waiting, "cancelled", now, "its sender withdrew it");
                Notify(s, x, Kinds.Ended, waiting, now);
            }
        }
        else return (null, $"nothing of the sender's waits at {seq}");
        return (seq, null);
    }

    static void Put(State s, Changes x, Consumer a)
    {
        s.Consumers[a.Id] = a;
        x.Consumers.Add(a);
    }

    static string? Text(JsonObject b, string name) => b[name] is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : null;
    static long? Number(JsonObject b, string name) => b[name] is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue<long>(out var n) ? n : null;
    static bool Flag(JsonObject b, string name) => Text(b, name) == "true" || b[name] is JsonValue v && v.GetValueKind() == JsonValueKind.True;
    static string[]? Texts(JsonArray list) =>
        list.All(e => e is JsonValue v && v.GetValueKind() == JsonValueKind.String) ? [.. list.Select(e => e!.GetValue<string>())] : null;
}
