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
/// reply refused late, the consumer ends, and a set no live session carries then is retired. Its requests come one at a time, as configuration reads them.</summary>
sealed class Sessions(Handle handle)
{
    readonly Dictionary<(string Session, double Attempt), Session> live = [];

    /// <summary>An attempt prepared: its consumer, its profile, its reply, and whether a reply of it was accepted, which hands the consumer to the runtime to
    /// release.</summary>
    sealed record Session(long Consumer, Profile Profile, Message Reply)
    {
        public bool Handed { get; set; }
    }

    /// <summary>A prepare: the attempt's consumer opened, its profile's set registered first where no live session carries it, or the consumer a resend
    /// finds; then answered with what is given. A reply refused late ends the consumer unless a reply of the attempt was accepted before: that one handed it
    /// to the runtime, which may hold it, and which learns of an accepted reply it did not read only by sending again.</summary>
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
            var profile = Profile.Resolve(settings, place, role);
            if (!Carried(profile)) await Set(profile, Kinds.ConditionRegister).ConfigureAwait(false);
            var attrs = Attrs.None.With("kind", "agent").With("role", role).With("place", Value.List(place.Names)).With("session", key.Session)
                .With("profile", profile.ProfileHash);
            if (profile.Cast.Provider is { } provider) attrs = attrs.With("provider", provider);
            var id = (await handle.SendAdmittedAsync(new Message(Kinds.ConsumerOpen, m.Subject) { Body = $$"""{"attrs":{{attrs.ToJson()}}}""" })
                .ConfigureAwait(false)).Made!.Value;
            live[key] = session = new(id, profile, new Message(ConfigurationService.Prepared, m.Subject)
            {
                Body = new Given(id, profile.Harness, profile.Doors, profile.Env, profile.Cast, profile.ProfileHash, profile.GivenHash, revision).ToBody(),
            });
        }
        if ((await handle.Acknowledge(read.Receipt, session.Reply).ConfigureAwait(false)).Verdict == Verdict.Admitted) session.Handed = true;
        else if (!session.Handed) await End(key, "its prepare's reply reached no one").ConfigureAwait(false);
    }

    /// <summary>A release: the attempt's consumer ended, and its profile's set retired where no live session carries it now.</summary>
    public async Task ReleaseAsync(Read read)
    {
        var m = read.Message.Message;
        if (Key(m) is not { } key || !live.ContainsKey(key))
        {
            await handle.Acknowledge(read.Receipt, ConfigurationService.Refusal(m, "it names no attempt that is prepared")).ConfigureAwait(false);
            return;
        }
        await End(key, "released").ConfigureAwait(false);
        await handle.Acknowledge(read.Receipt, new Message(ConfigurationService.Released, m.Subject)).ConfigureAwait(false);
    }

    async Task End((string Session, double Attempt) key, string reason)
    {
        live.Remove(key, out var session);
        await handle.SendAdmittedAsync(new Message(Kinds.ConsumerEnd, key.Session) { Body = JsonSerializer.Serialize(new { consumer = session!.Consumer, reason }) })
            .ConfigureAwait(false);
        if (!Carried(session.Profile)) await Set(session.Profile, Kinds.ConditionRetire).ConfigureAwait(false);
    }

    bool Carried(Profile profile) => live.Values.Any(s => s.Profile.ProfileHash == profile.ProfileHash);

    /// <summary>The profile's set registered, or retired, under its origin, `profile/` and the profile's hash; a set with no rule is neither.</summary>
    async Task Set(Profile profile, string verb)
    {
        var (rules, origin) = (Compiler.Compile(profile), $"profile/{profile.ProfileHash}");
        if (rules.IsEmpty) return;
        var body = new JsonObject { ["origin"] = origin };
        if (verb == Kinds.ConditionRegister) body["conditions"] = new JsonArray([.. rules.Select(c => JsonNode.Parse(Rules.ToJson(c)))]);
        await handle.SendAdmittedAsync(new Message(verb, origin) { Body = body.ToJsonString() }).ConfigureAwait(false);
    }

    static (string Session, double Attempt)? Key(Message m) => (Text(m, "session"), m.Attrs["attempt"]) is ({ } session, Value.Number attempt) ? (session, attempt.V) : null;

    static string? Text(Message m, string name) => (m.Attrs[name] as Value.Text)?.V;
}
