using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Daoris.Kernel;

namespace Daoris.Configuration;

/// <summary>What prepare gives a session, as its reply carries it: the consumer opened for the attempt, its harness mode, doors, environment and cast, the
/// profile's two hashes, and the revision of the settings it was resolved from.</summary>
public sealed record Given(long Consumer, Harness Harness, ImmutableSortedDictionary<string, Door> Doors, ImmutableSortedDictionary<string, string> Env,
    Cast Cast, string ProfileHash, string GivenHash, string Revision)
{
    static readonly JsonSerializerOptions Wire = new(JsonSerializerOptions.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public string ToBody() => JsonSerializer.Serialize(this, Wire);

    internal static Given Of(long consumer, Profile profile, string revision) =>
        new(consumer, profile.Harness, profile.Doors, profile.Env, profile.Cast, profile.ProfileHash, profile.GivenHash, revision);
}

/// <summary>The sessions configuration prepares (note 39), each by its session's id and attempt: one consumer per attempt, configuration's child, with the
/// session's attributes, judged by its profile's rule set, which is registered while a live session carries the profile. Released, or its attempt's first
/// reply refused late, the consumer ends, and a set no live session carries then is retired. A restricted session's ask is refused at once. A reload
/// resolves each session again, and switches the one whose profile changed. Its requests, the asks and the reloads come one at a time, as configuration
/// reads them.</summary>
sealed class Sessions(Handle handle)
{
    readonly Dictionary<(string Session, double Attempt), Session> live = [];

    /// <summary>The live sessions by their consumers' ids, which an ask names its levels by.</summary>
    readonly Dictionary<long, Session> consumers = [];

    /// <summary>An attempt prepared: its role and place, which a reload resolves it from again; its consumer's attributes, which name its profile; whether
    /// that profile's set holds a rule, so is registered while a live session carries it; what it is given, as its reply carries it; and whether a reply of
    /// it was accepted, after which the consumer is the runtime's to release.</summary>
    sealed record Session(string Role, Place Place, Attrs Attrs, bool Ruled, Given Given)
    {
        public bool Accepted { get; set; }
        public long Consumer => Given.Consumer;
        public string Profile => Given.ProfileHash;
    }

    /// <summary>A prepare: the attempt's consumer opened, its profile's set registered first where it holds a rule and no live session carries it, or the
    /// consumer a resend finds; then answered with what is given. A step that fails (a resolution, or a verb the kernel refuses) is answered refused with its
    /// sentence, the set the attempt registered retired; the open is its last step, so no failure leaves a consumer. A reply refused late ends the consumer
    /// unless a reply of the attempt was accepted before: the runtime may have read that one and hold the consumer, and learns of an accepted reply it did
    /// not read only by sending again. A resend after a change is answered with what is in force now.</summary>
    public async Task PrepareAsync(Read read, IReadOnlyList<SettingsFile> settings, string revision)
    {
        var m = read.Message.Message;
        var (at, role) = (Key(m), Text(m, "role"));
        var place = new Place(Text(m, "workspace"), Text(m, "repository"), Text(m, "room"));
        if (at is not { } key || role is null || place is { Repository: not null, Room: not null })
        {
            await handle.Acknowledge(read.Receipt, ConfigurationService.Refusal(m, at is null || role is null ? "it lacks its session, its attempt or its role"
                : "its place names both a repository and a room, where one or neither is expected")).ConfigureAwait(false);
            return;
        }
        if (!live.TryGetValue(key, out var session))
        {
            try
            {
                var profile = Profile.Resolve(settings, place, role);
                var rules = Compiler.Compile(profile);
                var attrs = Attrs.None.With("kind", "agent").With("role", role).With("place", Value.List(place.Names)).With("session", key.Session)
                    .With("profile", profile.ProfileHash);
                if (profile.Cast.Provider is { } provider) attrs = attrs.With("provider", provider);
                var open = new Message(Kinds.ConsumerOpen, m.Subject) { Body = $$"""{"attrs":{{attrs.ToJson()}}}""" };
                var opened = await Carry(profile.ProfileHash, rules, open).ConfigureAwait(false);
                var id = opened.Verdict == Verdict.Admitted ? opened.Made!.Value : throw Refused(open, opened);
                live[key] = consumers[id] = session = new(role, place, attrs, !rules.IsEmpty, Given.Of(id, profile, revision));
            }
            catch (Exception e)
            {
                await handle.Acknowledge(read.Receipt, ConfigurationService.Refusal(m, e.Message)).ConfigureAwait(false);
                return;
            }
        }
        var reply = new Message(ConfigurationService.Prepared, m.Subject) { Body = session.Given.ToBody() };
        if ((await handle.Acknowledge(read.Receipt, reply).ConfigureAwait(false)).Verdict == Verdict.Admitted) session.Accepted = true;
        else if (!session.Accepted) await End(key, "its prepare's reply was refused late").ConfigureAwait(false);
    }

    /// <summary>A reload: each live session not resolved from this revision resolved again from the settings now in force, at its role and place. Where its
    /// profile's hash changed, the new set is registered where it holds a rule and no live session carries it, then the session's `profile` set, its
    /// attributes whole (the one switch: its next message is judged by the new set, never by both and never by neither), then the old set retired where no
    /// live session carries it any more. Where its given hash changed, its consumer is told `config.given.changed@1`, what it is given now; that registers no
    /// rule. A step that fails is told `config.rejected@1` (its subject the session, its text the sentence, naming the profile it is judged by): one before
    /// the switch leaves the session as it was, on its old set, the set it registered retired, for the next reload to switch again. A switch refused
    /// because the session's consumer ended (it may end itself) forgets the session, as its release would, and tells nothing.</summary>
    public async Task ReloadAsync(IReadOnlyList<SettingsFile> settings, string revision)
    {
        foreach (var (key, was) in live.Where(s => s.Value.Given.Revision != revision).ToList())
            try
            {
                var profile = Profile.Resolve(settings, was.Place, was.Role);
                var rules = Compiler.Compile(profile);
                var now = was with
                {
                    Attrs = was.Attrs.With("profile", profile.ProfileHash), Ruled = !rules.IsEmpty, Given = Given.Of(was.Consumer, profile, revision),
                };
                var attrs = new Message(Kinds.ConsumerAttrs, key.Session) { Body = $$"""{"consumer":{{was.Consumer}},"attrs":{{now.Attrs.ToJson()}}}""" };
                if (now.Profile != was.Profile && await Carry(now.Profile, rules, attrs).ConfigureAwait(false) is { Verdict: not Verdict.Admitted } refused)
                {
                    if (refused.Reason != Core.OnlyLiveAttrs) throw Refused(attrs, refused);
                    await Forget(key).ConfigureAwait(false);
                    continue;
                }
                live[key] = consumers[was.Consumer] = now;
                if (now.Profile != was.Profile && was.Ruled && !Carried(was.Profile)) await Retire(was.Profile).ConfigureAwait(false);
                if (now.Given.GivenHash != was.Given.GivenHash)
                    await handle.SendAdmittedAsync(new Message(ConfigurationService.GivenChanged, key.Session) { About = was.Consumer, Body = now.Given.ToBody() })
                        .ConfigureAwait(false);
            }
            catch (Exception e)
            {
                await handle.SendAdmittedAsync(new Message(ConfigurationService.Rejected, key.Session)
                {
                    Text = $"session {key.Session}'s settings are not all in force: {e.Message}; "
                        + (live.TryGetValue(key, out var s) ? $"it is judged by profile {s.Profile}" : "it is forgotten"),
                }).ConfigureAwait(false);
            }
    }

    /// <summary>A profile's set registered where it holds a rule and no live session carries it, then the act that makes a session carry it, sent; an act
    /// refused, or one that throws, retires the set it registered.</summary>
    async Task<Sent> Carry(string profile, ImmutableArray<Condition> rules, Message act)
    {
        var registers = !rules.IsEmpty && !Carried(profile);
        if (registers) await Register(Origin(profile), rules).ConfigureAwait(false);
        Sent? sent = null;
        try { return sent = await handle.SendAsync(act).ConfigureAwait(false); }
        finally
        {
            if (registers && sent?.Verdict != Verdict.Admitted) await Retire(profile).ConfigureAwait(false);
        }
    }

    static InvalidOperationException Refused(Message act, Sent sent) => new($"{act.Kind} was refused: {sent.Reason}");

    /// <summary>A release: the attempt's consumer ended, and its profile's set retired where no live session carries it now; a verb the kernel refuses is
    /// answered refused with its sentence.</summary>
    public async Task ReleaseAsync(Read read)
    {
        var m = read.Message.Message;
        if (Key(m) is not { } key || !live.ContainsKey(key))
        {
            await handle.Acknowledge(read.Receipt, ConfigurationService.Refusal(m, "it names no attempt that is prepared")).ConfigureAwait(false);
            return;
        }
        Message answer;
        try
        {
            await End(key, "released").ConfigureAwait(false);
            answer = new Message(ConfigurationService.Released, m.Subject);
        }
        catch (Exception e)
        {
            answer = ConfigurationService.Refusal(m, e.Message);
        }
        await handle.Acknowledge(read.Receipt, answer).ConfigureAwait(false);
    }

    /// <summary>The attempt's consumer ended, and only then the attempt forgotten and its profile's set retired where no live session carries it; an end
    /// refused because the consumer already ended (it may end itself) counts as ended, and any other refusal throws, the attempt kept.</summary>
    async Task End((string Session, double Attempt) key, string reason)
    {
        var session = live[key];
        var sent = await handle.SendAsync(new Message(Kinds.ConsumerEnd, key.Session) { Body = JsonSerializer.Serialize(new { consumer = session.Consumer, reason }) })
            .ConfigureAwait(false);
        if (sent.Verdict != Verdict.Admitted && sent.Reason != Core.OnlyLiveEnds)
            throw new InvalidOperationException($"consumer {session.Consumer} did not end: {sent.Reason}");
        await Forget(key).ConfigureAwait(false);
    }

    /// <summary>The attempt forgotten, and its profile's set retired where no live session carries it now.</summary>
    async Task Forget((string Session, double Attempt) key)
    {
        var session = live[key];
        live.Remove(key);
        consumers.Remove(session.Consumer);
        if (session.Ruled && !Carried(session.Profile)) await Retire(session.Profile).ConfigureAwait(false);
    }

    /// <summary>An ask, answered `refuse`: at once with <see cref="ConfigurationService.Never"/> where a level it names (a rule asked there, or none allowing
    /// there) is a restricted session's, so a helper's is found by its session's level; any other with <see cref="ConfigurationService.Later"/>.</summary>
    public Task AskAsync(Read read)
    {
        var (m, body) = (read.Message.Message, JsonNode.Parse(read.Message.Message.Body)!);
        var levels = body["asked"]!.AsArray().Select(a => a!["level"]!.GetValue<long>()).Concat(body["lacking"]!.AsArray().Select(l => l!.GetValue<long>()));
        var restricted = levels.Any(l => consumers.TryGetValue(l, out var s) && s.Given.Harness == Harness.Restricted);
        return handle.Acknowledge(read.Receipt, new Message(ConfigurationService.Answer, m.Subject)
        {
            Attrs = Attrs.None.With("answer", "refuse"), Text = restricted ? ConfigurationService.Never : ConfigurationService.Later,
        });
    }

    /// <summary>A helper is its session (note 32): one standing allow of everything at any level whose consumer carries `kind=helper`, the mark a session
    /// opens its helpers with, so a helper's own level passes and its session's level judges what it does. Registered at configuration's start, it ends
    /// with configuration's consumer, as every stored rule does.</summary>
    public Task RegisterHelpersAsync() =>
        Register("helpers", [new Condition(0, Effect.Allow, new Match("*", [new Test("consumer.kind", Op.Eq, Value.Of("helper"))]))]);

    bool Carried(string profile) => live.Values.Any(s => s.Profile == profile);

    /// <summary>A set registered under its origin, a profile's `profile/` and the profile's hash.</summary>
    Task Register(string origin, ImmutableArray<Condition> rules) => handle.SendAdmittedAsync(new Message(Kinds.ConditionRegister, origin)
    {
        Body = new JsonObject { ["origin"] = origin, ["conditions"] = new JsonArray([.. rules.Select(c => JsonNode.Parse(Rules.ToJson(c)))]) }.ToJsonString(),
    });

    /// <summary>A profile's set retired by the origin it was registered under.</summary>
    Task Retire(string profile) =>
        handle.SendAdmittedAsync(new Message(Kinds.ConditionRetire, Origin(profile)) { Body = JsonSerializer.Serialize(new { origin = Origin(profile) }) });

    static string Origin(string profile) => $"profile/{profile}";

    static (string Session, double Attempt)? Key(Message m) => (Text(m, "session"), m.Attrs["attempt"]) is ({ } session, Value.Number attempt) ? (session, attempt.V) : null;

    static string? Text(Message m, string name) => (m.Attrs[name] as Value.Text)?.V;
}
