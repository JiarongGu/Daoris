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
}

/// <summary>The sessions configuration prepares (note 39), each by its session's id and attempt: one consumer per attempt, configuration's child, with the
/// session's attributes, judged by its profile's rule set, which is registered while a live session carries the profile. Released, or its attempt's first
/// reply refused late, the consumer ends, and a set no live session carries then is retired. A restricted session's ask is refused at once. Its requests
/// and the asks come one at a time, as configuration reads them.</summary>
sealed class Sessions(Handle handle)
{
    readonly Dictionary<(string Session, double Attempt), Session> live = [];

    /// <summary>The live sessions by their consumers' ids, which an ask names its levels by.</summary>
    readonly Dictionary<long, Session> consumers = [];

    /// <summary>An attempt prepared: its consumer; its profile's hash, and whether that profile's set holds a rule, so is registered while a live session
    /// carries it; its harness mode; its reply; and whether a reply of it was accepted, after which the consumer is the runtime's to release.</summary>
    sealed record Session(long Consumer, string Profile, bool Ruled, Harness Harness, Message Reply)
    {
        public bool Accepted { get; set; }
    }

    /// <summary>A prepare: the attempt's consumer opened, its profile's set registered first where it holds a rule and no live session carries it, or the
    /// consumer a resend finds; then answered with what is given. A step that fails (a resolution, or a verb the kernel refuses) is answered refused with its
    /// sentence, the set the attempt registered retired; the open is its last step, so no failure leaves a consumer. A reply refused late ends the consumer
    /// unless a reply of the attempt was accepted before: the runtime may have read that one and hold the consumer, and learns of an accepted reply it did
    /// not read only by sending again.</summary>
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
            string? registered = null;
            try
            {
                var profile = Profile.Resolve(settings, place, role);
                var (hash, rules) = (profile.ProfileHash, Compiler.Compile(profile));
                if (!rules.IsEmpty && !Carried(hash))
                {
                    await Register(Origin(hash), rules).ConfigureAwait(false);
                    registered = hash;
                }
                var attrs = Attrs.None.With("kind", "agent").With("role", role).With("place", Value.List(place.Names)).With("session", key.Session)
                    .With("profile", hash);
                if (profile.Cast.Provider is { } provider) attrs = attrs.With("provider", provider);
                var id = (await handle.SendAdmittedAsync(new Message(Kinds.ConsumerOpen, m.Subject) { Body = $$"""{"attrs":{{attrs.ToJson()}}}""" })
                    .ConfigureAwait(false)).Made!.Value;
                live[key] = consumers[id] = session = new(id, hash, !rules.IsEmpty, profile.Harness, new Message(ConfigurationService.Prepared, m.Subject)
                {
                    Body = new Given(id, profile.Harness, profile.Doors, profile.Env, profile.Cast, hash, profile.GivenHash, revision).ToBody(),
                });
            }
            catch (Exception e)
            {
                if (registered is not null) await Retire(registered).ConfigureAwait(false);
                await handle.Acknowledge(read.Receipt, ConfigurationService.Refusal(m, e.Message)).ConfigureAwait(false);
                return;
            }
        }
        if ((await handle.Acknowledge(read.Receipt, session.Reply).ConfigureAwait(false)).Verdict == Verdict.Admitted) session.Accepted = true;
        else if (!session.Accepted) await End(key, "its prepare's reply was refused late").ConfigureAwait(false);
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

    /// <summary>The attempt's consumer ended, and only then the attempt forgotten and its profile's set retired where no live session carries it; an end
    /// refused because the consumer already ended (it may end itself) counts as ended, and any other refusal throws, the attempt kept.</summary>
    async Task End((string Session, double Attempt) key, string reason)
    {
        var session = live[key];
        var sent = await handle.SendAsync(new Message(Kinds.ConsumerEnd, key.Session) { Body = JsonSerializer.Serialize(new { consumer = session.Consumer, reason }) })
            .ConfigureAwait(false);
        if (sent.Verdict != Verdict.Admitted && sent.Reason != Core.OnlyLiveEnds)
            throw new InvalidOperationException($"consumer {session.Consumer} did not end: {sent.Reason}");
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
        var restricted = levels.Any(l => consumers.TryGetValue(l, out var s) && s.Harness == Harness.Restricted);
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
