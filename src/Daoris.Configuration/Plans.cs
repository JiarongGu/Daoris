using System.Collections.Immutable;
using System.Text.Json.Nodes;
using Daoris.Kernel;
using Key = (string Session, double Attempt);

namespace Daoris.Configuration;

/// <summary>A plan's step, which <see cref="Sessions"/> carries out on the bus in the plan's order, on the attempt's consumer (the one its open makes, or the
/// live session's): a set registered with its doors in their rules' order, the consumer opened or its attributes set whole (the one switch), joined to a
/// queue, refused, ended (one already ended counts), the attempt kept as it now is (none once forgotten), a set retired, or what is given told. A step
/// refused stops the plan.</summary>
abstract record Step
{
    public sealed record Register(string Profile, ImmutableArray<Condition> Rules, ImmutableArray<string> Doors) : Step;
    public sealed record Open(Attrs Attrs) : Step;
    public sealed record Switch(Attrs Attrs) : Step;
    public sealed record Join(string Queue) : Step;
    public sealed record Refuse(string Why) : Step;
    public sealed record End(string Reason) : Step;
    public sealed record Keep(Session? Session) : Step;
    public sealed record Retire(string Profile) : Step;
    public sealed record Tell(Given Given) : Step;
}

/// <summary>A plan's steps, and the set a step refused after its open retires once that consumer is ended, so no failure leaves a consumer.</summary>
sealed record Plan(ImmutableArray<Step> Steps, string? Undo = null);

/// <summary>What an ask reached: its session (none where it names no session configuration prepared) and the doors its rules reached, with the scopes
/// "always" may take or the sentence it is refused with at once.</summary>
sealed record Asking(Session? Session, ImmutableArray<string> Doors, IReadOnlyList<Scope> Offered, string? Refused = null);

/// <summary>The sessions' decisions (note 39), pure over their state, which the bus never touches: the attempts live, the sets registered by their profiles'
/// hashes and the queues declared. A set is registered where its profile holds a rule no live session carries, and retired once no live session does.</summary>
static class Plans
{
    /// <summary>A prepare: a resend's attempt kept as it is; otherwise its profile's set registered, its consumer opened with the session's attributes and
    /// joined to each queue its role serves (one the kernel refused refusing it), and the attempt kept, its undo the set it registered.</summary>
    public static Plan Prepare(IReadOnlyDictionary<Key, Session> live, IReadOnlyDictionary<string, (string Kind, string? Refused)> queues, Key key,
        (string Role, Place Place) at, IReadOnlyList<SettingsFile> settings, string revision)
    {
        if (live.TryGetValue(key, out var session)) return new([new Step.Keep(session)]);
        var profile = Profile.Resolve(settings, at.Place, at.Role);
        var rules = Compiler.Compile(profile);
        var attrs = Attrs.None.With("kind", "agent").With("role", at.Role).With("place", Value.List(at.Place.Names)).With("session", key.Session)
            .With("profile", profile.ProfileHash);
        if (profile.Cast.Provider is { } provider) attrs = attrs.With("provider", provider);
        var register = Registers(live, profile, rules);
        return new([.. register, new Step.Open(attrs),
            .. profile.Queues.Keys.Select(q => queues.GetValueOrDefault(q).Refused is { } why ? new Step.Refuse(why) : (Step)new Step.Join(q)),
            new Step.Keep(new(at.Role, at.Place, attrs, !rules.IsEmpty, Given.Of(null, profile, revision)))], register.OfType<Step.Register>().FirstOrDefault()?.Profile);
    }

    /// <summary>A reload's switch, none for a session resolved from this revision: where its profile changed, the new set registered, its attributes set
    /// with the new profile, the attempt kept and the old set retired, and otherwise only kept; where what it is given changed, that told.</summary>
    public static Plan? Switch(IReadOnlyDictionary<Key, Session> live, Key key, IReadOnlyList<SettingsFile> settings, string revision)
    {
        var was = live[key];
        if (was.Given.Revision == revision) return null;
        var profile = Profile.Resolve(settings, was.Place, was.Role);
        var rules = Compiler.Compile(profile);
        var now = was with { Attrs = was.Attrs.With("profile", profile.ProfileHash), Ruled = !rules.IsEmpty, Given = Given.Of(was.Consumer, profile, revision) };
        var switches = now.Profile != was.Profile;
        return new([.. If(switches, [.. Registers(live, profile, rules), new Step.Switch(now.Attrs)]), new Step.Keep(now), .. If(switches, Retires(live, key)),
            .. If(now.Given.GivenHash != was.Given.GivenHash, new Step.Tell(now.Given))]);
    }

    /// <summary>An end: the consumer ended, the attempt forgotten and its set retired; none for an attempt not live.</summary>
    public static Plan? End(IReadOnlyDictionary<Key, Session> live, Key key, string reason) =>
        live.ContainsKey(key) ? new([new Step.End(reason), new Step.Keep(null), .. Retires(live, key)]) : null;

    /// <summary>A prepare's reply refused late: the attempt ended, unless a reply of it was accepted before, since the runtime may hold that consumer.</summary>
    public static Plan? Late(IReadOnlyDictionary<Key, Session> live, Key key) => live[key].Accepted ? null : End(live, key, "its prepare's reply was refused late");

    /// <summary>An ask: the session of a level its `gate.ask` names (a rule asked there, or none allowing there), so a helper's is its session's, and the doors
    /// by its asked rules' places in that session's set; a restricted session's refused at once, any other offered each scope a grant would allow at.</summary>
    public static Asking Ask(IReadOnlyDictionary<Key, Session> live, IReadOnlyDictionary<string, (long First, ImmutableArray<string> Doors)> sets,
        IReadOnlyList<SettingsFile> settings, JsonNode ask)
    {
        var asked = ask["asked"]!.AsArray().Select(a => (Rule: a!["rule"]!.GetValue<long>(), Level: a["level"]!.GetValue<long>())).ToList();
        var levels = asked.Select(a => a.Level).Concat(ask["lacking"]!.AsArray().Select(l => l!.GetValue<long>()));
        var session = levels.Select(l => live.Values.FirstOrDefault(s => s.Consumer == l)).OfType<Session>().FirstOrDefault();
        ImmutableArray<string> doors = session is not null && sets.TryGetValue(session.Profile, out var set)
            ? [.. asked.Select(a => a.Rule - set.First).Where(i => i >= 0 && i < set.Doors.Length).Select(i => set.Doors[(int)i]).Distinct()] : [];
        return session?.Given.Harness == Harness.Restricted ? new(session, doors, [], ConfigurationService.Never) : new(session, doors, Offered(session, doors, settings));
    }

    /// <summary>The window's answer: the grant to write and how the kernel's ask is answered. Once lets the act go ahead; always too, granting the doors at the
    /// scope chosen where the settings in force now still offer it, or else saying why not; anything else refuses it with the person's sentence. Always stores
    /// the grant in the settings, never a rule of the kernel's.</summary>
    public static (Scope? Grant, string Answer, string? Text) Answered(Asking asked, IReadOnlyList<SettingsFile> settings, string? answer, string? scope,
        string? said) => answer switch
    {
        "once" => (null, "once", null),
        "always" when Offered(asked.Session, asked.Doors, settings).FirstOrDefault(s => s.Name == scope) is { } grant => (grant, "once", null),
        "always" => (null, "once", $"{ConfigurationService.Overridden} at {scope}; the act goes ahead this once"),
        _ => (null, "refuse", said),
    };

    static IReadOnlyList<Scope> Offered(Session? session, ImmutableArray<string> doors, IReadOnlyList<SettingsFile> settings) =>
        session is null ? [] : Profile.Offered(settings, session.Place, session.Role, doors);

    static Step[] Registers(IReadOnlyDictionary<Key, Session> live, Profile profile, ImmutableArray<Condition> rules) =>
        If(!rules.IsEmpty && !live.Values.Any(s => s.Profile == profile.ProfileHash), new Step.Register(profile.ProfileHash, rules, [.. profile.Doors.Keys]));

    static Step[] Retires(IReadOnlyDictionary<Key, Session> live, Key key) =>
        If(live[key].Ruled && !live.Any(s => s.Key != key && s.Value.Profile == live[key].Profile), new Step.Retire(live[key].Profile));

    static Step[] If(bool when, params Step[] steps) => when ? steps : [];
}
