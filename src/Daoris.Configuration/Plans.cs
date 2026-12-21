using System.Collections.Immutable;
using System.Text.Json.Nodes;
using Daoris.Kernel;
using Key = (string Session, double Attempt);

namespace Daoris.Configuration;

/// <summary>A plan's step: a set registered with its doors in their rules' order, the consumer opened about the request's subject or its attributes set
/// whole (the one switch), joined to a queue (refused with the sentence where its declaration was), ended (one already ended counts), the attempt kept as it
/// now is (none once forgotten), or a set retired.</summary>
abstract record Step
{
    public sealed record Register(string Profile, ImmutableArray<Condition> Rules, ImmutableArray<string> Doors) : Step;
    public sealed record Open(Attrs Attrs, string Subject) : Step;
    public sealed record Switch(Attrs Attrs) : Step;
    public sealed record Join(string Queue, string? Refused, bool Leave = false) : Step;
    public sealed record End(string Reason) : Step;
    public sealed record Keep(Session? Session) : Step;
    public sealed record Retire(string Profile) : Step;
}

/// <summary>A plan's steps, and the set its undo retires.</summary>
sealed record Plan(ImmutableArray<Step> Steps, string? Undo = null);

/// <summary>What an ask reached: its session (none where it names no session configuration prepared) and the doors its rules reached, with the scopes
/// "always" may take or the sentence it is refused with at once.</summary>
sealed record Asking(Session? Session, ImmutableArray<string> Doors, IReadOnlyList<Scope> Offered, string? Refused = null)
{
    public Dictionary<string, Declaration> Declarations => Doors.ToDictionary(name => name, name => Session!.Doors[name].Permission);

    public Dictionary<string, Declaration>? Earlier
    {
        get
        {
            var earlier = Doors.Where(name => Session!.Doors[name].Earlier is not null)
                .ToDictionary(name => name, name => Session!.Doors[name].Earlier!);
            return earlier.Count == 0 ? null : earlier;
        }
    }

    public bool Matches(IReadOnlyDictionary<string, Door> current, Cell? cell = null) =>
        Doors.All(name => current.TryGetValue(name, out var door) && (cell is null || door.Cell == cell)
            && Session!.Doors[name].Permission == door.Permission);
}

readonly record struct Resolution(string? Answer, string? Text = null, Scope? Grant = null, bool Now = false, bool Changed = false);

/// <summary>The sessions' decisions (note 39), pure over their state, which the bus never touches: the attempts live, the sets registered by their profiles'
/// hashes and the queues declared. A set is registered where its profile holds a rule no live session carries, and retired once no live session does.</summary>
static class Plans
{
    /// <summary>What an ask is refused with at once: a restricted session's, and one no window reads; and what an always at a scope the settings in force no
    /// longer offer is answered with, the act going ahead once.</summary>
    public const string Never = "a restricted session is never asked: it works only through its doors", NoWindow = "no window reads configuration's asks",
        Overridden = "the grant is not written, since a cell a narrower file sets after it would override it";

    /// <summary>A prepare: a resend's attempt kept as it is; otherwise its profile's set registered, its consumer opened with the session's attributes and
    /// joined to each queue its role serves (one the kernel refused refusing it), and the attempt kept, its undo the set it registered.</summary>
    public static Plan Prepare(IReadOnlyDictionary<Key, Session> live, IReadOnlyDictionary<string, (string Kind, string? Refused)> queues, Key key,
        (string Role, Place Place) at, string subject, IReadOnlyList<SettingsFile> settings, string revision, Cast? requested = null,
        IReadOnlyCollection<string>? except = null, long? reuse = null, bool helper = false, bool automatic = false, AccountLoad[]? load = null)
    {
        if (live.TryGetValue(key, out var session)) return new([new Step.Keep(session)]);
        var profile = Profile.Resolve(settings, at.Place, at.Role, requested, except, automatic, load);
        if (profile.Refusal is { } why) throw new InvalidOperationException(why);
        var rules = Compiler.Compile(profile);
        var given = ForRun(reuse, profile, revision);
        if (reuse is not null && helper)
        {
            var child = given.ConsumerAttrs("helper", key.Session, at.Place).With("role", at.Role);
            return new([new Step.Switch(child), new Step.Keep(new(at.Role, at.Place, child, false, given, profile.Selected))]);
        }
        var attrs = Agent(given, key.Session, at.Role, at.Place);
        var keep = new Step.Keep(new Session(at.Role, at.Place, attrs, !rules.IsEmpty, given, profile.Selected).WithRules(profile));
        var joins = profile.Queues.Keys.Select(q => new Step.Join(q, queues.GetValueOrDefault(q).Refused));
        if (reuse is not null)
        {
            if (!live.TryGetValue((key.Session, key.Attempt - 1), out var previous) || previous.Consumer != reuse
                || (previous.Role, previous.Place) != at || previous.Profile != profile.ProfileHash)
                throw new InvalidOperationException("the previous attempt does not hold this consumer and profile");
            return new([.. joins.Where(j => !previous.Joined.Contains(j.Queue)),
                .. previous.Joined.Except(profile.Queues.Keys).Select(q => new Step.Join(q, null, Leave: true)),
                new Step.Switch(attrs), keep]);
        }
        var register = Registers(live, profile, rules);
        return new([.. register, new Step.Open(attrs, subject), .. joins, keep], register.OfType<Step.Register>().FirstOrDefault()?.Profile);
    }

    /// <summary>Switch revision even for a command-only change. Replace the rule set only where the profile changed.</summary>
    public static Plan? Switch(IReadOnlyDictionary<Key, Session> live, Key key, IReadOnlyList<SettingsFile> settings, string revision)
    {
        var was = live[key];
        if (was.Given.Revision == revision) return null;
        var profile = Profile.Reload(settings, was);
        if (profile.Refusal is { } reason) throw new InvalidOperationException(reason);
        var rules = Compiler.Compile(profile);
        var given = ForRun(was.Consumer, profile, revision);
        var now = was.WithRules(profile) with { Attrs = given.Delegating(was.Attrs.With("profile", profile.ProfileHash).With("revision", revision)),
            Ruled = !rules.IsEmpty, Given = given };
        var switches = now.Profile != was.Profile;
        return new([.. Registers(live, profile, rules), new Step.Switch(now.Attrs), new Step.Keep(now),
            .. If(switches, Retires(live, key))]);
    }

    /// <summary>The profile hash covers every rule. Only the doors offered to the run omit the provider's own classes.</summary>
    static Given ForRun(long? consumer, Profile profile, string revision)
    {
        var given = Given.Of(consumer, profile, revision);
        var own = given.Doors.Where(d => d.Value.Is == DoorIs.Own).Select(d => d.Key);
        return given with { Doors = given.Doors.RemoveRange(own) };
    }

    /// <summary>An end: the consumer ended, the attempt forgotten and its set retired; none for an attempt not live.</summary>
    public static Plan? End(IReadOnlyDictionary<Key, Session> live, Key key, string reason) =>
        live.ContainsKey(key) ? new([new Step.End(reason), new Step.Keep(null), .. Retires(live, key)]) : null;

    /// <summary>A prepare's reply refused late ends only a consumer the runtime has never held.</summary>
    public static Plan? Late(IReadOnlyDictionary<Key, Session> live, Key key) => live[key].Accepted ? null : End(live, key, "its prepare's reply was refused late");

    static Attrs Agent(Given given, string id, string role, Place place) =>
        given.ConsumerAttrs("agent", id, place).With("role", role).With("profile", given.ProfileHash).With("revision", given.Revision);

    static bool NeverAsk(Given? given) => given?.Harness == Harness.Restricted;

    // Model the prepared child and its charter parent. Every offered door publishes a concrete kind,
    // so an overlapping own rule can veto an ask even when its name differs.
    public static Func<string, PermissionDecision> Judge(Given given, Profile profile, string role, Place place, Services services)
    {
        const string id = "preview";
        var parent = new Consumer(1, null, services.Charter.Members.Single(a => a[Services.Attr] == Value.Of(Services.Config)), default);
        var agent = new Consumer(2, parent.Id, Agent(given, id, role, place), default);
        var rules = Compiler.Compile(profile).Select((r, i) => r with { Id = i + 1, SetBy = parent.Id });
        var authority = new Authority(services.Firm, new(rules), _ => [parent]);
        var names = profile.Doors.Keys.ToArray();
        DecidingRule Explain(long rule)
        {
            if (rule < 0) return new(services.Firm.All[(int)(-rule - 1)].Match.Kind, null, null, rule);
            if (rule > names.Length) return new("*", null, profile.Origins.GetValueOrDefault("harness"));
            var name = names[rule - 1];
            return new(profile.Doors[name].Kind, name, profile.Origins.GetValueOrDefault($"doors.{name}")
                ?? profile.Origins.GetValueOrDefault($"declared.doors.{name}"));
        }
        return kind =>
        {
            var result = Gate.Decide(new([agent, parent], kind, id, Attrs.None, default), authority);
            var restricted = result.Judged == Judged.Asked && NeverAsk(given);
            var verdict = result.Judged switch
            {
                Judged.Allowed => Cell.Allow,
                Judged.Asked when !restricted => Cell.Ask,
                _ => Cell.Refused,
            };
            return new(kind, verdict, [.. result.By.Select(Explain)], restricted, result.Ask?.Lacking.Length > 0);
        };
    }

    public static Given Preview(Given given, Profile profile, string role, Place place, Services services)
    {
        var judge = Judge(given, profile, role, place, services);
        var decisions = given.OfferedDoors().ToDictionary(door => door.Key, door => judge(door.Value.Kind).Verdict);
        return given with { Effective = decisions, Asking = [.. decisions.Where(p => p.Value == Cell.Ask).Select(p => p.Key)] };
    }

    /// <summary>An ask: the session of a level its `gate.ask` names (a rule asked there, or none allowing there), so a helper's is its session's, and the doors
    /// by its asked rules' places in that session's set; a restricted session's refused at once, any other offered each scope a grant would allow at.</summary>
    public static Asking Ask(Services services, IReadOnlyDictionary<Key, Session> live, IReadOnlyDictionary<string, (long First, ImmutableArray<string> Doors)> sets,
        IReadOnlyList<SettingsFile> settings, JsonNode ask)
    {
        var asked = ask["asked"]!.AsArray().Select(a => (Rule: a!["rule"]!.GetValue<long>(), Level: a["level"]!.GetValue<long>())).ToList();
        var levels = asked.Select(a => a.Level).Concat(ask["lacking"]!.AsArray().Select(l => l!.GetValue<long>()));
        var session = levels.Select(l => live.Values.FirstOrDefault(s => s.Consumer == l)).OfType<Session>().FirstOrDefault();
        ImmutableArray<string> doors = session is not null && sets.TryGetValue(session.Profile, out var set)
            ? [.. asked.Select(a => a.Rule - set.First).Where(i => i >= 0 && i < set.Doors.Length).Select(i => set.Doors[(int)i]).Distinct()] : [];
        return NeverAsk(session?.Given) ? new(session, doors, [], Never) : new(session, doors, Offered(services, session, doors, settings));
    }

    /// <summary>The window's answer, or the kernel's word on the request where none came: the grant to write, and the kernel's ask answered `once` or
    /// `refuse` with its sentence, or given back (at once where the window's take went, else at its deadline). Once lets the act go ahead; always too,
    /// granting the doors at the scope chosen where the settings in force now still offer it, or else saying why not; anything else refuses it with the
    /// person's sentence, and a request no window reads with <see cref="NoWindow"/>. Always stores the grant in the settings, never a rule of the
    /// kernel's.</summary>
    public static Resolution Answered(Services services, Asking asked, IReadOnlyList<SettingsFile> settings, Answer answer)
    {
        if (answer.Reply?.Message is not { } said)
            return answer.Word == Kinds.Refused ? new("refuse", $"{NoWindow}: {answer.Reason}") : new(null, Now: answer.Word == Kinds.Interrupted);
        var scope = (said.Attrs["scope"] as Value.Text)?.V;
        return (said.Attrs["answer"] as Value.Text)?.V switch
        {
            "once" => new("once"),
            "always" when asked.Session is { } session && !asked.Matches(Profile.Reload(settings, session).Doors) => new("once", Changed: true),
            "always" when Offered(services, asked.Session, asked.Doors, settings).FirstOrDefault(s => s.Name == scope) is { } grant => new("once", Grant: grant),
            "always" => new("once", $"{Overridden} at {scope}"),
            _ => new("refuse", said.Text),
        };
    }

    static IReadOnlyList<Scope> Offered(Services services, Session? session, ImmutableArray<string> doors, IReadOnlyList<SettingsFile> settings) =>
        session is null ? [] : Profile.Offered(services, settings, session.Place, session.Role, doors);

    static Step[] Registers(IReadOnlyDictionary<Key, Session> live, Profile profile, ImmutableArray<Condition> rules) =>
        If(!rules.IsEmpty && !live.Values.Any(s => s.Profile == profile.ProfileHash), new Step.Register(profile.ProfileHash, rules, [.. profile.Doors.Keys]));

    static Step[] Retires(IReadOnlyDictionary<Key, Session> live, Key key) =>
        If(live[key].Ruled && !live.Any(s => s.Key != key && s.Value.Profile == live[key].Profile), new Step.Retire(live[key].Profile));

    static Step[] If(bool when, params Step[] steps) => when ? steps : [];
}
