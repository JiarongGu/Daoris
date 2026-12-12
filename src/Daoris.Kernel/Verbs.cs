using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Daoris.Kernel;

/// <summary>The kernel's verbs: messages to `kernel`, judged and recorded like any other. They open and end consumers, set their attributes, register and
/// retire rules, bind addresses, and withdraw what a sender left waiting.</summary>
public static partial class Core
{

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
            Kinds.AddressBind => Bind(s, x, body),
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

    /// <summary>A consumer ends, and with it its helpers, the rules it set, its calls (interrupted), what is about it, the requests it took (their askers told
    /// interrupted) and its other takes (read again), the requests about it (their askers told it ended), the requests it made (their takers told), and what
    /// it left waiting; then the kernel notes the end (<see cref="Kinds.ConsumerEnded"/>, with the reason), save at the open (no reason), which
    /// <see cref="Kinds.Opened"/> marks.</summary>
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
            else if (r.Asker == id) Abandon(s, x, r, now);
            else
            {
                Close(s, x, r.Seq);
                TellAsker(s, x, Kinds.Ended, r, now);
            }
        }
        foreach (var take in s.Takes.Values.Where(t => t.Taker == id).ToList()) Release(s, x, take, $"consumer {id}, its taker, ended", now);
        s.Unread = s.Unread.Remove(id);
        foreach (var held in s.Held.Values.Where(h => h.From == id).ToList()) Drop(s, x, held, "cancelled", now, "its sender ended");
        foreach (var timer in s.Timers.Values.Where(t => t.From == id).ToList())
        {
            s.Timers.Remove(timer.Seq);
            s.Approved.Remove(timer.Seq);
            Fact(x, timer.Seq, now, "cancelled", Verdict.Denied, reason: "its sender ended");
        }
        if (reason is not null)
            Note(s, x, Record(s, x, null, new Message(Kinds.ConsumerEnded, Kinds.Record, Kinds.Kernel)
                { Attrs = Attrs.None.With("consumer", id).With("reason", reason) }, now), now);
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

    static (long?, string?) Bind(State s, Changes x, JsonObject b)
    {
        if (Text(b, "name") is not { Length: > 0 } name || name is Kinds.Kernel or Kinds.Record || name.Contains('/') || Glob.Wild(name))
            return (null, "an address is a plain name, not kernel or record");
        if (Number(b, "holder") is not { } holder || !s.Live(holder)) return (null, "an address is bound to a live consumer");
        var sink = Flag(b, "sink");
        var watch = b["observes"] is JsonObject w ? new Watch(Text(w, "kind") ?? "*", Text(w, "to") ?? "*", Text(w, "subject") ?? "*") : null;
        if (sink && watch is not null) return (null, "a sink reads nothing, so it observes nothing");
        var address = new Address(name, holder, sink, watch);
        s.Addresses[name] = address;
        x.Bound.Add(address);
        return (null, null);
    }

    /// <summary>A sender withdraws what it left waiting (a request it asked, taken or not, a message held by asks, a timer) and is told it ended, which ends a
    /// call on it. Expiry comes first: a request past its deadline that no one took is told timed out, as the tick would have.</summary>
    static (long?, string?) Withdraw(State s, Changes x, long from, JsonObject b, DateTimeOffset now)
    {
        if (Number(b, "seq") is not { } seq) return (null, "a withdrawal names a seq");
        if (s.Requests.TryGetValue(seq, out var r) && r.Asker == from && r.Holds is null)
        {
            if (r.TakenBy is null && r.Deadline <= now) TimeOut(s, x, r, now);
            else
            {
                Abandon(s, x, r, now);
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
}
