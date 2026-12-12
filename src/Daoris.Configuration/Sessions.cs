using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Daoris.Kernel;

namespace Daoris.Configuration;

/// <summary>What prepare gives a session, as its reply carries it: the consumer opened for the attempt, its harness mode, doors, environment, cast and
/// queues, the profile's two hashes, and the revision of the settings it was resolved from. Explain answers with the same, with no consumer, since it opens
/// none, and with each key's origin and the files in force by the SHA-256 of their bytes, as `config.loaded@1` tells them, so a writer knows the hash it
/// replaces.</summary>
public sealed record Given(long? Consumer, Harness Harness, ImmutableSortedDictionary<string, Door> Doors, ImmutableSortedDictionary<string, string> Env,
    Cast Cast, ImmutableSortedDictionary<string, string> Queues, string ProfileHash, string GivenHash, string Revision)
{
    internal static readonly JsonSerializerOptions Wire = new(JsonSerializerOptions.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public ImmutableSortedDictionary<string, Origin>? Origins { get; init; }
    public ImmutableSortedDictionary<string, string>? Files { get; init; }

    public string ToBody() => JsonSerializer.Serialize(this, Wire);

    internal static Given Of(long? consumer, Profile profile, string revision) =>
        new(consumer, profile.Harness, profile.Doors, profile.Env, profile.Cast, profile.Queues, profile.ProfileHash, profile.GivenHash, revision);
}

/// <summary>The sessions configuration prepares (note 39), each by its session's id and attempt: one consumer per attempt, configuration's child, with the
/// session's attributes, judged by its profile's rule set, which is registered while a live session carries the profile. Released, or its attempt's first
/// reply refused late, the consumer ends; a set is retired at the release or switch that leaves no live session carrying it, and one a failed step left
/// stays, judging no one. The queues the settings declare are declared as they are read, and each consumer is joined to the queues its role serves at its
/// prepare, and leaves them only as it ends. An ask's session is found, and the doors it reached. A reload resolves each session again, and switches the one
/// whose profile changed. Its requests, the asks and the reloads come one at a time, as configuration reads them. <paramref name="lease"/> is how long a
/// take of a queue holds unrenewed.</summary>
sealed class Sessions(Handle handle, TimeSpan lease)
{
    readonly Dictionary<(string Session, double Attempt), Session> live = [];

    /// <summary>The live sessions by their consumers' ids, which an ask names its levels by.</summary>
    readonly Dictionary<long, Session> consumers = [];

    /// <summary>Each registered profile's set: the id the kernel gave its first rule, and its doors in their rules' order, so a rule an ask names maps back to
    /// its door.</summary>
    readonly Dictionary<string, (long First, ImmutableArray<string> Doors)> sets = [];

    /// <summary>An attempt prepared: its role and place, which a reload resolves it from again; its consumer's attributes, which name its profile; whether
    /// that profile's set holds a rule, so is registered while a live session carries it; what it is given, as its reply carries it; and whether a reply of
    /// it was accepted, after which the consumer is the runtime's to release.</summary>
    internal sealed record Session(string Role, Place Place, Attrs Attrs, bool Ruled, Given Given)
    {
        public bool Accepted { get; set; }
        public long Consumer => Given.Consumer!.Value;
        public string Profile => Given.ProfileHash;
    }

    /// <summary>Each queue last declared, by its name: its kind, and the kernel's sentence where it refused it.</summary>
    readonly Dictionary<string, (string Kind, string? Refused)> queues = [];

    /// <summary>Each queue the settings declare, declared as a taking group on its kind where it is new since the last read (by its name or its kind): at
    /// configuration's start, so what is put there before any session serves it waits, and at each reload. Made again with its kind, a group keeps its cursor
    /// and takes configuration's limit and lease, as many takes at once as the kernel lets a group hold and <paramref name="lease"/>'s. One the kernel
    /// refuses, since the record holds it with another kind, is told `config.rejected@1`, its subject the group, with the kernel's sentence, and a prepare
    /// whose role serves it is refused with it.</summary>
    public async Task DeclareAsync(IEnumerable<SettingsFile> settings)
    {
        foreach (var (queue, kind) in settings.SelectMany(f => f.Queues).Distinct().Where(q => queues.GetValueOrDefault(q.Key).Kind != q.Value))
        {
            var sent = await handle.SendAsync(new Message(Kinds.GroupCreate, Group(queue))
            {
                Body = JsonSerializer.Serialize(new { name = Group(queue), kinds = new[] { kind }, limit = int.MaxValue, lease = (long)lease.TotalMilliseconds }),
            }).ConfigureAwait(false);
            queues[queue] = (kind, sent.Verdict == Verdict.Admitted ? null : $"queue {queue} is not declared: {sent.Reason}");
            if (queues[queue].Refused is { } why) await handle.SendAdmittedAsync(new Message(ConfigurationService.Rejected, Group(queue)) { Text = why }).ConfigureAwait(false);
        }
    }

    /// <summary>A prepare: the attempt's consumer opened, its profile's set registered first where it holds a rule and no live session carries it, then the
    /// consumer joined to each queue its role serves; or the consumer a resend finds; then answered with what is given. A step that fails (a resolution, a
    /// queue whose declaration the kernel refused, or a verb the kernel refuses) is answered refused with its sentence; one after the open ends the consumer
    /// and retires the set the prepare registered where no live session carries it, so no failure leaves a consumer. A reply refused late ends the consumer
    /// unless a reply of the attempt was accepted before: the runtime may have read that one and hold the consumer, and learns of an accepted reply it did
    /// not read only by sending again. A resend after a change is answered with what is in force now.</summary>
    public async Task PrepareAsync(Read read, IReadOnlyList<SettingsFile> settings, string revision)
    {
        var m = read.Message.Message;
        ((string Session, double Attempt) Key, (string Role, Place Place) Where) at;
        try { at = (Key(m) ?? throw new ArgumentException("it lacks its session or its attempt"), Where(m)); }
        catch (ArgumentException e)
        {
            await handle.Acknowledge(read.Receipt, ConfigurationService.Refusal(m, e.Message)).ConfigureAwait(false);
            return;
        }
        var (key, (role, place)) = at;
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
                var id = (await Carry(profile, rules, open).ConfigureAwait(false)).Made!.Value;
                try
                {
                    foreach (var queue in profile.Queues.Keys)
                    {
                        if (queues.GetValueOrDefault(queue).Refused is { } why) throw new InvalidOperationException(why);
                        await handle.SendAdmittedAsync(new Message(Kinds.GroupJoin, Group(queue)) { Body = JsonSerializer.Serialize(new { group = Group(queue), consumer = id }) })
                            .ConfigureAwait(false);
                    }
                }
                catch (Exception)
                {
                    await Ending(id, key.Session, "a queue its role serves was refused").ConfigureAwait(false);
                    if (!rules.IsEmpty && !Carried(profile.ProfileHash)) await Retire(profile.ProfileHash).ConfigureAwait(false);
                    throw;
                }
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
    /// the switch leaves the session as it was, on its old set, for the next reload to switch again.</summary>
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
                if (now.Profile != was.Profile) await Carry(profile, rules, attrs).ConfigureAwait(false);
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
                    Text = $"session {key.Session}'s settings are not all in force: {e.Message}; it is judged by profile {live[key].Profile}",
                }).ConfigureAwait(false);
            }
    }

    /// <summary>A profile's set registered where it holds a rule and no live session carries it, then the act that makes a session carry it, which throws
    /// unless admitted. A set left by an act that failed tests a profile no live consumer carries, so it judges no one, and the next register of its
    /// profile replaces it.</summary>
    async Task<Sent> Carry(Profile profile, ImmutableArray<Condition> rules, Message act)
    {
        if (!rules.IsEmpty && !Carried(profile.ProfileHash))
            sets[profile.ProfileHash] = (await Register(Origin(profile.ProfileHash), rules).ConfigureAwait(false), [.. profile.Doors.Keys]);
        return await handle.SendAdmittedAsync(act).ConfigureAwait(false);
    }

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

    /// <summary>The attempt's consumer ended, which leaves its queues, and only then the attempt forgotten and its profile's set retired where no live session
    /// carries it; an end refused because the consumer already ended (it may end itself) counts as ended, and any other refusal throws, the attempt kept.</summary>
    async Task End((string Session, double Attempt) key, string reason)
    {
        var session = live[key];
        var sent = await Ending(session.Consumer, key.Session, reason).ConfigureAwait(false);
        if (sent.Verdict != Verdict.Admitted && sent.Reason != Core.OnlyLiveEnds)
            throw new InvalidOperationException($"consumer {session.Consumer} did not end: {sent.Reason}");
        live.Remove(key);
        consumers.Remove(session.Consumer);
        if (session.Ruled && !Carried(session.Profile)) await Retire(session.Profile).ConfigureAwait(false);
    }

    Task<Sent> Ending(long consumer, string session, string reason) =>
        handle.SendAsync(new Message(Kinds.ConsumerEnd, session) { Body = JsonSerializer.Serialize(new { consumer, reason }) });

    /// <summary>The session a `gate.ask`'s body names by a level (a rule asked there, or none allowing there), so a helper's is found by its session's level,
    /// and the doors its asked rules reach, each by its rule's place in the session's set; none where it names no session.</summary>
    public (Session Session, ImmutableArray<string> Doors)? Asking(JsonNode ask)
    {
        var asked = ask["asked"]!.AsArray().Select(a => (Rule: a!["rule"]!.GetValue<long>(), Level: a["level"]!.GetValue<long>())).ToList();
        var levels = asked.Select(a => a.Level).Concat(ask["lacking"]!.AsArray().Select(l => l!.GetValue<long>()));
        if (levels.Select(l => consumers.GetValueOrDefault(l)).OfType<Session>().FirstOrDefault() is not { } session) return null;
        var doors = sets.TryGetValue(session.Profile, out var set)
            ? asked.Select(a => a.Rule - set.First).Where(i => i >= 0 && i < set.Doors.Length).Select(i => set.Doors[(int)i]) : [];
        return (session, [.. doors.Distinct()]);
    }

    /// <summary>A helper is its session (note 32): one standing allow of everything at any level whose consumer carries `kind=helper`, the mark a session
    /// opens its helpers with, so a helper's own level passes and its session's level judges what it does. Registered at configuration's start, it ends
    /// with configuration's consumer, as every stored rule does.</summary>
    public Task RegisterHelpersAsync() =>
        Register("helpers", [new Condition(0, Effect.Allow, new Match("*", [new Test("consumer.kind", Op.Eq, Value.Of("helper"))]))]);

    bool Carried(string profile) => live.Values.Any(s => s.Profile == profile);

    /// <summary>A set registered under its origin, a profile's `profile/` and the profile's hash; the id the kernel gave its first rule, the rest following
    /// in their order.</summary>
    async Task<long> Register(string origin, ImmutableArray<Condition> rules) => (await handle.SendAdmittedAsync(new Message(Kinds.ConditionRegister, origin)
    {
        Body = new JsonObject { ["origin"] = origin, ["conditions"] = new JsonArray([.. rules.Select(c => JsonNode.Parse(Rules.ToJson(c)))]) }.ToJsonString(),
    }).ConfigureAwait(false)).Made ?? 0;

    /// <summary>A profile's set retired by the origin it was registered under.</summary>
    Task Retire(string profile)
    {
        sets.Remove(profile);
        return handle.SendAdmittedAsync(new Message(Kinds.ConditionRetire, Origin(profile)) { Body = JsonSerializer.Serialize(new { origin = Origin(profile) }) });
    }

    static string Origin(string profile) => $"profile/{profile}";

    /// <summary>A queue's group, in a namespace of its own, so no queue takes a service's work (`hal.ends`, `config.asks`).</summary>
    static string Group(string queue) => $"queue/{queue}";

    static (string Session, double Attempt)? Key(Message m) => (Text(m, "session"), m.Attrs["attempt"]) is ({ } session, Value.Number attempt) ? (session, attempt.V) : null;

    /// <summary>The role and the place a request names (`role`, `workspace`, and `repository` or `room`), as a prepare and an explain take them; one naming
    /// no role, or both a repository and a room, is refused with its sentence.</summary>
    internal static (string Role, Place Place) Where(Message m)
    {
        var (role, place) = (Text(m, "role"), new Place(Text(m, "workspace"), Text(m, "repository"), Text(m, "room")));
        if (place is { Repository: not null, Room: not null }) throw new ArgumentException("its place names both a repository and a room, where one or neither is expected");
        return (role ?? throw new ArgumentException("it lacks its role"), place);
    }

    internal static string? Text(Message m, string name) => (m.Attrs[name] as Value.Text)?.V;
}
