using System.Collections.Immutable;
using System.Text.Json.Nodes;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;
using Key = (string Session, double Attempt);

namespace Daoris.Configuration;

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

/// <summary>Preview and judge asks against the rules installed for live attempts (note 39).</summary>
static class Plans
{
    /// <summary>What an ask is refused with at once: a restricted session's, and one no window reads; and what an always at a scope the settings in force no
    /// longer offer is answered with, the act going ahead once.</summary>
    public const string Never = "a restricted session is never asked: it works only through its doors", NoWindow = "no window reads configuration's asks",
        Overridden = "the grant is not written, since a cell a narrower file sets after it would override it";

    /// <summary>The profile hash covers every rule. The run is offered the doors and told apart from them what it may do with the provider's own tools.</summary>
    public static Given ForRun(long? consumer, Profile profile, string revision, string role, Place place, Services services)
    {
        if (profile.Refusal is { } why) throw new InvalidOperationException(why);
        var given = Given.Of(consumer, profile, revision);
        var own = given.Doors.Where(d => d.Value.Is == DoorIs.Own).Select(d => d.Key);
        return given with { Doors = given.Doors.RemoveRange(own), Own = OwnRules.Judged(Judge(given, profile, role, place, services)) };
    }

    public static Attrs Agent(Given given, string id, string role, Place place) =>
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
        return given with
        {
            Effective = decisions, Asking = [.. decisions.Where(p => p.Value == Cell.Ask).Select(p => p.Key)], Own = OwnRules.Judged(judge),
        };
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
    public static Resolution Answered(Services services, Asking asked, IReadOnlyList<SettingsFile> settings, StringComparer variables, Answer answer)
    {
        if (answer.Reply?.Message is not { } said)
            return answer.Word == Kinds.Refused ? new("refuse", $"{NoWindow}: {answer.Reason}") : new(null, Now: answer.Word == Kinds.Interrupted);
        var scope = (said.Attrs["scope"] as Value.Text)?.V;
        return (said.Attrs["answer"] as Value.Text)?.V switch
        {
            "once" => new("once"),
            "always" when asked.Session is { } session && !asked.Matches(Profile.Reload(settings, session, variables).Doors) => new("once", Changed: true),
            "always" when Offered(services, asked.Session, asked.Doors, settings).FirstOrDefault(s => s.Name == scope) is { } grant => new("once", Grant: grant),
            "always" => new("once", $"{Overridden} at {scope}"),
            _ => new("refuse", said.Text),
        };
    }

    static IReadOnlyList<Scope> Offered(Services services, Session? session, ImmutableArray<string> doors, IReadOnlyList<SettingsFile> settings) =>
        session is null ? [] : Profile.Offered(services, settings, session.Place, session.Role, doors);
}
