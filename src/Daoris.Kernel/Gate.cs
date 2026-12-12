using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Text.Json.Nodes;

namespace Daoris.Kernel;

/// <summary>What the gate judges (Cedar's request): the sender and then its parents, the message's kind, address (or the consumer it is about), subject and
/// attributes, and the time.</summary>
public sealed record Request(ImmutableArray<Consumer> Chain, string Kind, string? To, string Subject, Attrs Attrs, DateTimeOffset Now)
{
    public long? About { get; init; }
}

public enum Effect { Allow, Ask, Deny }

/// <summary>The closed operators: none runs long, none can time out, none knows what its values mean (a command or a path is the sender's to turn into
/// plain facts).</summary>
public enum Op { Eq, Ne, In, Has, Glob, Lt, Le, Gt, Ge, Exists }

/// <summary>One test: a path (`consumer.id`, `consumer.&lt;attr&gt;`, `msg.kind`, `msg.to`, `msg.about`, `msg.subject`, `msg.sender` (who sent it, at every
/// level), `msg.&lt;attr&gt;`, `now`), an operator and the other side: a literal, or another path read at the same level.</summary>
public sealed record Test(string Path, Op Op, Value? Literal = null, string? Other = null);

/// <summary>What a rule applies to: the kind and the address as globs (`*` for any, a message about a consumer among them), and tests that must all hold.</summary>
public sealed record Match(string Kind, string To, ImmutableArray<Test> When);

/// <summary>A rule: its effect and what it matches. Who set it bounds it: an allow counts as far as its setter itself holds the act (the charter's rules have no
/// setter and end that walk). An ask names its holder (the fallback where none) and how long it may wait; a grant may answer one ask, which it discharges
/// without allowing anything; any rule may expire. Origin names the set it came in: a setter replaces its own set and no one else's.</summary>
public sealed record Condition(long Id, Effect Effect, Match Match)
{
    public string? Holder { get; init; }
    public long? Answers { get; init; }
    public DateTimeOffset? Expires { get; init; }
    public TimeSpan? AskFor { get; init; }
    public string? Origin { get; init; }
    public long? SetBy { get; init; }
}

public enum Judged { Allowed, Asked, Denied }

/// <summary>One holder to ask: the rules it is asked for and the levels of the chain they stood at, and the levels no rule allowed (where the holder is the
/// fallback, asked for want of an allow).</summary>
public sealed record Asked(string Holder, ImmutableArray<long> Rules, ImmutableArray<long> Lacking, ImmutableArray<long> At = default);

/// <summary>What the gate said: allowed, asked of these holders (each must allow), or denied; the rules that decided; the tests it could not evaluate; and how
/// long the strictest ask may wait.</summary>
public sealed record Decision(Judged Judged, ImmutableArray<Asked> Asks, ImmutableArray<long> By, ImmutableArray<string> Errors, TimeSpan? AskFor = null);

/// <summary>What the gate decides with: the charter's rules (firm: what they allow at a level, no stored rule takes away), the stored rules, the address asked
/// where nothing allows (none: a deny), and the chain of a live consumer (empty for one ended: to walk a setter's own power).</summary>
public sealed record Authority(Conditions Firm, Conditions Stored, string? Fallback, Func<long, ImmutableArray<Consumer>> ChainOf);

/// <summary>Rules ready for the gate: by kind, the exact ones in a frozen table and the ones whose kind is a glob beside them.</summary>
public sealed class Conditions
{
    public static readonly Conditions None = new([]);

    readonly FrozenDictionary<string, ImmutableArray<Condition>> exact;
    readonly ImmutableArray<Condition> globbed;

    public Conditions(IEnumerable<Condition> all)
    {
        All = [.. all];
        exact = All.Where(c => !Glob.Wild(c.Match.Kind)).GroupBy(c => c.Match.Kind, StringComparer.Ordinal)
            .ToFrozenDictionary(g => g.Key, g => g.ToImmutableArray(), StringComparer.Ordinal);
        globbed = [.. All.Where(c => Glob.Wild(c.Match.Kind))];
    }

    public ImmutableArray<Condition> All { get; }
    public IEnumerable<Condition> For(string kind) => (exact.TryGetValue(kind, out var e) ? e : []).Concat(globbed.Where(c => Glob.Word(c.Match.Kind, kind)));
    public Conditions With(Condition c) => new(All.Add(c));
    public Conditions Without(Func<Condition, bool> leaving) => new(All.Where(c => !leaving(c)));
}

/// <summary>The gate (designs 52 and 53): a pure function of a request and the authority. Every level of the chain (the sender, then its parents) is judged by
/// its own rules, the same for every consumer. A deny anywhere wins. A level is allowed by a charter allow, or by a stored allow whose setter itself holds the act;
/// an act passes when every level is allowed (the meet: a helper never does what its starter could not). Every ask left standing (a grant answering it
/// discharges it) goes to its holder, each holder once; a level no rule allows sends the fallback holder the question, or is denied where there is none. A
/// test that cannot be evaluated (a value of the wrong kind) makes a deny or an ask match and an allow not: an error never allows. A missing attribute
/// matches nothing.</summary>
public static class Gate
{
    const int Deepest = 8;

    public static Decision Decide(Request r, Authority a) => Decide(r, a, [], []);

    /// <summary>One decision. `known` keeps, for this act, whether each setter already walked holds it, so every setter is walked once.</summary>
    static Decision Decide(Request r, Authority a, ImmutableHashSet<long> walking, Dictionary<long, bool> known)
    {
        var errors = ImmutableArray.CreateBuilder<string>();
        var denies = new List<long>();
        var asks = new List<(Condition Rule, long Level)>();
        var allows = new List<long>();
        var lacking = new List<long>();
        var discharged = new HashSet<(long Rule, long Level)>();   // an answer counts at the level it was given for, no other
        var firm = InForce(a.Firm, r);
        var stored = InForce(a.Stored, r);
        foreach (var p in r.Chain)
        {
            var mine = Matching(firm, r, p, errors);
            var set = Matching(stored, r, p, errors);
            foreach (var g in set.Where(c => c is { Effect: Effect.Allow, Answers: not null })) discharged.Add((g.Answers!.Value, p.Id));
            denies.AddRange(mine.Where(c => c.Effect == Effect.Deny).Select(c => c.Id));
            asks.AddRange(mine.Where(c => c.Effect == Effect.Ask).Select(c => (c, p.Id)));
            if (mine.Where(c => c.Effect == Effect.Allow).Select(c => c.Id).ToList() is { Count: > 0 } firmly)
            {
                allows.AddRange(firmly);
                continue;   // what the charter allows at this level, no stored rule takes away
            }
            denies.AddRange(set.Where(c => c.Effect == Effect.Deny).Select(c => c.Id));
            asks.AddRange(set.Where(c => c.Effect == Effect.Ask).Select(c => (c, p.Id)));
            var counted = set.Where(c => c is { Effect: Effect.Allow, Answers: null } && Holds(c.SetBy, r, a, walking, known)).Select(c => c.Id).ToList();
            if (counted.Count > 0) allows.AddRange(counted);
            else lacking.Add(p.Id);
        }
        if (denies.Count > 0) return new(Judged.Denied, [], [.. denies.Distinct()], errors.ToImmutable());
        var standing = asks.Where(x => !discharged.Contains((x.Rule.Id, x.Level))).Select(x => x.Rule).DistinctBy(c => c.Id).ToList();
        var holders = new List<Asked>();
        foreach (var g in standing.GroupBy(c => c.Holder ?? a.Fallback))
        {
            if (g.Key is null)
            {
                errors.Add("an ask names no holder and there is no fallback");
                return new(Judged.Denied, [], [.. g.Select(c => c.Id)], errors.ToImmutable());
            }
            var mine = g.Select(c => c.Id).ToHashSet();
            var at = asks.Where(x => mine.Contains(x.Rule.Id) && !discharged.Contains((x.Rule.Id, x.Level))).Select(x => x.Level).Distinct();
            holders.Add(new Asked(g.Key, [.. mine], [], [.. at]));
        }
        if (lacking.Count > 0)
        {
            if (a.Fallback is not { } fallback)
            {
                errors.Add("nothing allows it and there is no fallback to ask");
                return new(Judged.Denied, [], [], errors.ToImmutable());
            }
            var i = holders.FindIndex(h => h.Holder == fallback);
            if (i >= 0) holders[i] = holders[i] with { Lacking = [.. lacking] };
            else holders.Add(new Asked(fallback, [], [.. lacking], []));
        }
        return holders.Count == 0
            ? new(Judged.Allowed, [], [.. allows.Distinct()], errors.ToImmutable())
            : new(Judged.Asked, [.. holders], [.. standing.Select(c => c.Id)], errors.ToImmutable(), standing.Select(c => c.AskFor).Min());
    }

    static List<Condition> InForce(Conditions all, Request r) => [.. all.For(r.Kind).Where(c => c.Expires is not { } end || end > r.Now)];

    /// <summary>The rules that hold at one level: an allow only where every test holds, a deny or an ask also where a test could not be evaluated.</summary>
    static List<Condition> Matching(List<Condition> rules, Request r, Consumer p, ImmutableArray<string>.Builder errors) =>
        [.. rules.Where(c => Fits(c, r, p, errors) ?? c.Effect != Effect.Allow)];

    /// <summary>Whether the setter of a stored allow itself holds the act: decided for its own chain (none where it has ended), every level allowed and none
    /// denying. An ask is an approval of one act, never a lack of power, so it does not count against the setter. The charter's rules have no setter and end
    /// the walk; a setter already on the walk, or a walk too deep, holds nothing.</summary>
    static bool Holds(long? setter, Request r, Authority a, ImmutableHashSet<long> walking, Dictionary<long, bool> known)
    {
        if (setter is not { } id) return true;
        if (known.TryGetValue(id, out var held)) return held;
        if (walking.Contains(id) || walking.Count >= Deepest) return false;
        var chain = a.ChainOf(id);
        held = chain.Length > 0 && Decide(r with { Chain = chain }, a, walking.Add(id), known) is var d
            && (d.Judged == Judged.Allowed || d.Judged == Judged.Asked && d.Asks.All(x => x.Lacking.IsDefaultOrEmpty));
        known[id] = held;
        return held;
    }

    /// <summary>Whether a rule holds at one level: false where a test is false, null where none is false but one could not be evaluated, true where every test
    /// holds.</summary>
    static bool? Fits(Condition c, Request r, Consumer p, ImmutableArray<string>.Builder errors)
    {
        if (!Glob.Word(c.Match.Kind, r.Kind) || !Glob.Word(c.Match.To, r.To ?? "")) return false;
        var unknown = false;
        foreach (var t in c.Match.When)
            switch (Test(t, r, p))
            {
                case false: return false;
                case null: unknown = true; errors.Add($"rule {c.Id}: {t.Path} {t.Op} could not be evaluated"); break;
            }
        return unknown ? null : true;
    }

    internal static bool? Test(Test t, Request r, Consumer p)
    {
        var value = Read(t.Path, r, p);
        if (t.Op == Op.Exists) return value is not null;
        var other = t.Other is { } path ? Read(path, r, p) : t.Literal;
        if (value is null || other is null) return false;   // a missing attribute matches nothing (XACML's default); only a value of the wrong kind is an error
        return (t.Op, value, other) switch
        {
            (Op.Eq, _, _) => Same(value, other),
            (Op.Ne, _, _) => Same(value, other) is { } same ? !same : null,
            (Op.In, Value.Text v, Value.Texts o) => o.V.Contains(v.V),
            (Op.Has, Value.Texts v, Value.Text o) => v.V.Contains(o.V),
            (Op.Glob, Value.Text v, Value.Text o) => Glob.Word(o.V, v.V),
            (Op.Lt, Value.Number v, Value.Number o) => v.V < o.V,
            (Op.Le, Value.Number v, Value.Number o) => v.V <= o.V,
            (Op.Gt, Value.Number v, Value.Number o) => v.V > o.V,
            (Op.Ge, Value.Number v, Value.Number o) => v.V >= o.V,
            _ => null,
        };
    }

    static bool? Same(Value a, Value b) => a.GetType() == b.GetType() ? a.Equals(b) : null;

    static Value? Read(string path, Request r, Consumer p) => path switch
    {
        "consumer.id" => Value.Of(p.Id),
        "msg.kind" => Value.Of(r.Kind),
        "msg.to" => r.To is { } to ? Value.Of(to) : null,
        "msg.about" => r.About is { } about ? Value.Of(about) : null,
        "msg.subject" => Value.Of(r.Subject),
        "msg.sender" => Value.Of(r.Chain[0].Id),
        "now" => Value.Of(r.Now.ToUnixTimeMilliseconds()),
        _ when path.StartsWith("consumer.", StringComparison.Ordinal) => p.Attrs[path[9..]],
        _ when path.StartsWith("msg.", StringComparison.Ordinal) => r.Attrs[path[4..]],
        _ => null,
    };

    /// <summary>What is wrong with a rule, checked when it is registered (Cedar's validation): a holder and a wait only on an ask, an answer only on an allow,
    /// known paths, and an operand of the kind its operator reads. Empty where it may be registered.</summary>
    public static ImmutableArray<string> Validate(Condition c)
    {
        var errors = new List<string>();
        if (c.Effect != Effect.Ask && (c.Holder is not null || c.AskFor is not null)) errors.Add("only an ask has a holder and a time to wait");
        if (c.AskFor is { } wait && (wait <= TimeSpan.Zero || wait > TimeSpan.FromDays(365))) errors.Add("an ask waits more than nothing and at most a year");
        if (c.Holder is { } h && (h.Length == 0 || h.Contains('/') || Glob.Wild(h) || h is Kinds.Kernel or Kinds.Record)) errors.Add($"{h}: a holder is an address");
        if (c.Answers is not null && c.Effect != Effect.Allow) errors.Add("only an allow answers an ask");
        if (c.Match.Kind.Length == 0 || c.Match.To.Length == 0) errors.Add("a kind and an address are needed (* for any)");
        foreach (var t in c.Match.When)
        {
            if (!Known(t.Path) || t.Other is { } o && !Known(o)) errors.Add($"{t.Path}: not a path the gate reads");
            if (t.Op == Op.Exists)
            {
                if (t.Literal is not null || t.Other is not null) errors.Add($"{t.Path} exists: nothing to compare");
                continue;
            }
            if ((t.Literal is null) == (t.Other is null)) { errors.Add($"{t.Path} {t.Op}: one literal or one path"); continue; }
            var fits = (t.Op, t.Literal) switch
            {
                (Op.In, not null and not Value.Texts) => false,
                (Op.Has or Op.Glob, not null and not Value.Text) => false,
                (Op.Lt or Op.Le or Op.Gt or Op.Ge, not null and not Value.Number) => false,
                _ => true,
            };
            if (!fits) errors.Add($"{t.Path} {t.Op}: not the kind of value it compares");
        }
        return [.. errors];
    }

    static bool Known(string path) => path == "now" || path.StartsWith("consumer.", StringComparison.Ordinal) && path.Length > 9
        || path.StartsWith("msg.", StringComparison.Ordinal) && path.Length > 4;
}

/// <summary>A rule as a body carries it (kernel.condition.register, an "always" answer) and as the record keeps its match. The setter is never read from a
/// body: the kernel stamps it.</summary>
public static class Rules
{
    public static string ToJson(Condition c) => new JsonObject
    {
        ["effect"] = c.Effect.ToString(), ["holder"] = c.Holder, ["answers"] = c.Answers,
        ["expires"] = c.Expires?.ToUnixTimeMilliseconds(), ["askFor"] = c.AskFor is { } t ? (long)t.TotalMilliseconds : null, ["origin"] = c.Origin,
        ["match"] = JsonNode.Parse(MatchToJson(c.Match)),
    }.ToJsonString();

    /// <summary>Reads a rule a sender wrote; throws <see cref="FormatException"/> for anything it cannot read.</summary>
    public static Condition FromJson(string json, long id)
    {
        try
        {
            var o = JsonNode.Parse(json)?.AsObject() ?? throw new FormatException("a rule is a JSON object");
            return new Condition(id, Named<Effect>(o["effect"]?.GetValue<string>()), MatchFromJson(o["match"]?.ToJsonString() ?? "null"))
            {
                Holder = o["holder"]?.GetValue<string>(), Answers = o["answers"]?.GetValue<long>(),
                Expires = o["expires"]?.GetValue<long>() is { } e ? DateTimeOffset.FromUnixTimeMilliseconds(e) : null,
                AskFor = o["askFor"]?.GetValue<long>() is { } f ? TimeSpan.FromMilliseconds(f) : null, Origin = o["origin"]?.GetValue<string>(),
            };
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidOperationException or ArgumentException or OverflowException)
        {
            throw new FormatException(e.Message, e);
        }
    }

    internal static string MatchToJson(Match m) => new JsonObject
    {
        ["kind"] = m.Kind, ["to"] = m.To,
        ["when"] = new JsonArray([.. m.When.Select(t => (JsonNode?)new JsonObject
        {
            ["path"] = t.Path, ["op"] = t.Op.ToString(), ["literal"] = t.Literal?.ToJson(), ["other"] = t.Other,
        })]),
    }.ToJsonString();

    internal static Match MatchFromJson(string json)
    {
        var o = JsonNode.Parse(json)?.AsObject() ?? throw new FormatException("a match is a JSON object");
        return new Match(o["kind"]?.GetValue<string>() ?? throw new FormatException("a match has a kind"),
            o["to"]?.GetValue<string>() ?? throw new FormatException("a match has an address"),
            [.. (o["when"]?.AsArray() ?? []).Select(n => new Test(n?["path"]?.GetValue<string>() ?? throw new FormatException("a test has a path"),
                Named<Op>(n["op"]?.GetValue<string>()), n["literal"] is { } l ? Value.FromJson(l) : null, n["other"]?.GetValue<string>()))]);
    }

    /// <summary>An enum by its name only: a number or an unknown name does not read.</summary>
    static T Named<T>(string? name) where T : struct, Enum =>
        name is not null && !char.IsAsciiDigit(name.FirstOrDefault()) && Enum.TryParse<T>(name, out var v) && Enum.IsDefined(v)
            ? v : throw new FormatException($"{name ?? "nothing"} is not a {typeof(T).Name}");
}
