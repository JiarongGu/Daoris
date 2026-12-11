using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Daoris.Kernel;

/// <summary>The kernel's verbs: messages to `kernel`, judged and recorded like any other. They create and end principals, set their attributes, register and
/// retire rules, bind addresses, and take back what a sender left waiting.</summary>
public static partial class Core
{

    static Sent Verb(State s, Changes x, Stored st, ImmutableArray<long> by, DateTimeOffset now, string outcome)
    {
        if (Body(st.Message) is not { } body) return Fact(x, st.Seq, now, "denied", Verdict.Denied, by, reason: "a verb's body is a JSON object");
        var from = st.From!.Value;
        var (made, wrong) = st.Message.Kind switch
        {
            Kinds.PrincipalCreate => Start(s, x, from, body, now),
            Kinds.PrincipalEnd => Stop(s, x, body, now),
            Kinds.PrincipalAttrs => SetAttrs(s, x, body),
            Kinds.ConditionRegister => Register(s, x, from, body, now),
            Kinds.ConditionRetire => Retire(s, x, from, body, now),
            Kinds.AddressBind => Bind(s, x, body),
            _ => Cancel(s, x, from, body, now),
        };
        return wrong is null ? Fact(x, st.Seq, now, outcome, Verdict.Delivered, by, made: made) : Fact(x, st.Seq, now, "denied", Verdict.Denied, by, reason: wrong);
    }

    /// <summary>A new principal is its starter's child, so it never does what its starter could not. A name already live answers with that principal; one ended comes
    /// back as the starter's child.</summary>
    static (long?, string?) Start(State s, Changes x, long from, JsonObject b, DateTimeOffset now)
    {
        if (Chain(s, from, now).Length >= Deepest) return (null, $"a chain of principals is at most {Deepest} deep");
        var name = Text(b, "name");
        Attrs attrs;
        try { attrs = b["attrs"] is JsonObject o ? Attrs.FromJson(o.ToJsonString()) : Attrs.None; }
        catch (Exception e) when (e is FormatException or InvalidOperationException) { return (null, "a principal's attrs are texts, finite numbers or lists of texts"); }
        if (name is not null && s.Principals.Values.FirstOrDefault(a => a.Name == name) is { } same)
        {
            if (same.Ended is null) return (same.Id, null);
            if (same.StartedBy != from) return (null, "a name is brought back only by whoever made it");
            Put(s, x, same with { Parent = from, StartedBy = from, Attrs = attrs, Started = now, Ended = null });
            return (same.Id, null);
        }
        var principal = new Principal(++s.LastPrincipal, from, from, name, attrs, now);
        Put(s, x, principal);
        return (principal.Id, null);
    }

    /// <summary>The principal whose seat a send hands its sender: a create that asks for it (`seat`), written by this send (a resend of its key is the
    /// first send, and hands none), answered with a live principal its sender made, never one another made (a charter member's name answers with that
    /// member).</summary>
    internal static long? Seated(State s, Command.Send send, Sent? sent, long last) =>
        send.Message.Kind == Kinds.PrincipalCreate && sent?.Made is { } made && sent.Seq > last && s.Live(made) && s.Principals[made].StartedBy == send.From
        && Body(send.Message) is { } b && Flag(b, "seat") ? made : null;

    static (long?, string?) Stop(State s, Changes x, JsonObject b, DateTimeOffset now)
    {
        if (Number(b, "principal") is not { } id || !s.Live(id)) return (null, "only a live principal ends");
        if (s.Chartered.Contains(id)) return (null, "the charter's principals live as long as the run");
        End(s, x, id, Text(b, "reason") ?? "ended", now);
        return (id, null);
    }

    /// <summary>A principal ends, and with it its helpers, the requests it holds (their askers told), the requests it asked (their takers told), what it left waiting; its
    /// parent is told.</summary>
    static void End(State s, Changes x, long id, string reason, DateTimeOffset now)
    {
        foreach (var child in s.Principals.Values.Where(a => a.Parent == id && a.Ended is null).Select(a => a.Id).ToList()) End(s, x, child, reason, now);
        var principal = s.Principals[id];
        Put(s, x, principal with { Ended = now });
        var box = Boxes.Of(id);
        foreach (var r in s.Requests.Values.Where(r => r.Holder == box || r.Asker == id).OrderBy(r => r.Seq).ToList())
        {
            if (!s.Requests.ContainsKey(r.Seq)) continue;
            if (r.Holds is { } held && s.Held.TryGetValue(held, out var waiting))
            {
                Drop(s, x, waiting, "unanswered", now, $"{r.Holder} ended");
                Notify(s, x, Kinds.Ended, waiting, now);
            }
            else if (r.Holder != box) Abandon(s, x, r, Kinds.Ended, now);
            else
            {
                Close(s, x, r.Seq);
                TellAsker(s, x, Kinds.Ended, r, now);   // never itself: it is ended already
            }
        }
        foreach (var held in s.Held.Values.Where(h => h.From == id).ToList()) Drop(s, x, held, "cancelled", now, "its sender ended");
        foreach (var timer in s.Timers.Values.Where(t => t.From == id).ToList())
        {
            s.Timers.Remove(timer.Seq);
            s.Approved.Remove(timer.Seq);
            Fact(x, timer.Seq, now, "cancelled", Verdict.Denied, reason: "its sender ended");
        }
        if (principal.Parent is { } parent && s.Live(parent))
            Emit(s, x, new Message(Kinds.Ended, Boxes.Of(parent), box) { Attrs = Attrs.None.With("reason", reason).With("principal", id) }, now);
    }

    /// <summary>A principal's attributes, replaced whole. What they mean is their setter's; the kernel only lets rules compare them.</summary>
    static (long?, string?) SetAttrs(State s, Changes x, JsonObject b)
    {
        if (Number(b, "principal") is not { } id || !s.Live(id)) return (null, "only a live principal's attributes are set");
        if (b["attrs"] is not JsonObject o) return (null, "attributes are a JSON object");
        Attrs attrs;
        try { attrs = Attrs.FromJson(o.ToJsonString()); }
        catch (Exception e) when (e is FormatException or InvalidOperationException) { return (null, "an attribute is a text, a finite number or a list of texts"); }
        Put(s, x, s.Principals[id] with { Attrs = attrs });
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
        foreach (var c in s.Conditions.All.Where(c => c.SetBy == from && c.Origin == origin).ToList()) Withdraw(s, x, c.Id, now);
        s.LastCondition = next;
        foreach (var c in made) Add(s, x, c);
        return (made.Count > 0 ? made[0].Id : null, null);
    }

    /// <summary>Rules leave by the sender's own origin, or by id; a rule is retired by its setter or by a principal its setter descends from.</summary>
    static (long?, string?) Retire(State s, Changes x, long from, JsonObject b, DateTimeOffset now)
    {
        var origin = Text(b, "origin");
        var id = Number(b, "id");
        var leaving = s.Conditions.All.Where(c => origin is not null && c.Origin == origin && c.SetBy == from || id is { } i && c.Id == i).ToList();
        if (leaving.Count == 0) return (null, "no rule of that origin or id");
        if (leaving.Any(c => c.SetBy is not { } setter || !s.AtOrAbove(from, setter))) return (null, "a rule is retired by its setter or one its setter descends from");
        foreach (var c in leaving) Withdraw(s, x, c.Id, now);
        return (leaving.Count, null);
    }

    static void Add(State s, Changes x, Condition c)
    {
        s.Conditions = s.Conditions.With(c);
        x.Conditions.Add(c);
    }

    static void Withdraw(State s, Changes x, long id, DateTimeOffset now)
    {
        s.Conditions = s.Conditions.Without(c => c.Id == id);
        x.Retired.Add((id, now));
    }

    static (long?, string?) Bind(State s, Changes x, JsonObject b)
    {
        if (Text(b, "name") is not { Length: > 0 } name || name is Kinds.Kernel or Kinds.Record || name.Contains('/') || Glob.Wild(name))
            return (null, "an address is a plain name, not kernel, record or a principal's box");
        if (Text(b, "holder") is not { } holder || Boxes.IdOf(holder) is not { } id || !s.Live(id))
            return (null, "an address is bound to a live principal's box");
        var sink = Flag(b, "sink");
        var watch = b["observes"] is JsonObject w ? new Watch(Text(w, "kind") ?? "*", Text(w, "to") ?? "*", Text(w, "subject") ?? "*") : null;
        if (sink && watch is not null) return (null, "a sink reads nothing, so it observes nothing");
        var address = new Address(name, holder, sink, watch);
        s.Addresses[name] = address;
        x.Bound.Add(address);
        return (null, null);
    }

    /// <summary>A sender takes back what it left waiting (a request it asked, a message held by asks, a timer) and is told it ended, which ends a call on it.</summary>
    static (long?, string?) Cancel(State s, Changes x, long from, JsonObject b, DateTimeOffset now)
    {
        if (Number(b, "seq") is not { } seq) return (null, "cancel names a seq");
        if (s.Requests.TryGetValue(seq, out var r) && r.Asker == from && r.Holds is null)
        {
            Abandon(s, x, r, Kinds.Ended, now);
            TellAsker(s, x, Kinds.Ended, r, now);
        }
        else if (s.Held.TryGetValue(seq, out var held) && held.From == from)
        {
            Drop(s, x, held, "cancelled", now, "its sender took it back");
            Notify(s, x, Kinds.Ended, held, now);
        }
        else if (s.Timers.TryGetValue(seq, out var timer) && timer.From == from)
        {
            s.Timers.Remove(seq);
            s.Approved.Remove(seq);
            Fact(x, seq, now, "cancelled", Verdict.Denied, reason: "its sender took it back");
            Notify(s, x, Kinds.Ended, timer, now);
        }
        else return (null, $"nothing of the sender's waits at {seq}");
        return (seq, null);
    }

    static void Put(State s, Changes x, Principal a)
    {
        s.Principals[a.Id] = a;
        x.Principals.Add(a);
    }

    static string? Text(JsonObject b, string name) => b[name] is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : null;
    static long? Number(JsonObject b, string name) => b[name] is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue<long>(out var n) ? n : null;
    static bool Flag(JsonObject b, string name) => Text(b, name) == "true" || b[name] is JsonValue v && v.GetValueKind() == JsonValueKind.True;
}
