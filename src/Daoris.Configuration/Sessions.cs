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
    /// <summary>The kernel's reason when the consumer an end names is no longer live.</summary>
    const string Gone = "only a live consumer ends";

    readonly Dictionary<(string Session, double Attempt), Session> live = [];

    /// <summary>Each profile's set in force, by the profile's hash: the origin it was registered under, none where it holds no rule.</summary>
    readonly Dictionary<string, string?> sets = [];

    /// <summary>An attempt prepared: its consumer, its profile's hash, its reply, and whether a reply of it was accepted, which hands the consumer to the
    /// runtime to release.</summary>
    sealed record Session(long Consumer, string Profile, Message Reply)
    {
        public bool Handed { get; set; }
    }

    /// <summary>A prepare: the attempt's consumer opened, its profile's set registered first where none is in force, or the consumer a resend finds; then
    /// answered with what is given. A step that fails (a resolution, or a verb the kernel refuses) is answered refused with its sentence, the set the
    /// attempt registered retired; the open is its last step, so no failure leaves a consumer. A reply refused late ends the consumer unless a reply of the
    /// attempt was accepted before: that one handed it to the runtime, which may hold it, and which learns of an accepted reply it did not read only by
    /// sending again.</summary>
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
            string? hash = null;
            try
            {
                var profile = Profile.Resolve(settings, place, role);
                hash = profile.ProfileHash;
                if (!sets.ContainsKey(hash)) sets[hash] = await Register(profile).ConfigureAwait(false);
                var attrs = Attrs.None.With("kind", "agent").With("role", role).With("place", Value.List(place.Names)).With("session", key.Session)
                    .With("profile", hash);
                if (profile.Cast.Provider is { } provider) attrs = attrs.With("provider", provider);
                var id = (await handle.SendAdmittedAsync(new Message(Kinds.ConsumerOpen, m.Subject) { Body = $$"""{"attrs":{{attrs.ToJson()}}}""" })
                    .ConfigureAwait(false)).Made!.Value;
                live[key] = session = new(id, hash, new Message(ConfigurationService.Prepared, m.Subject)
                {
                    Body = new Given(id, profile.Harness, profile.Doors, profile.Env, profile.Cast, hash, profile.GivenHash, revision).ToBody(),
                });
            }
            catch (Exception e)
            {
                if (hash is not null) await Retire(hash).ConfigureAwait(false);
                await handle.Acknowledge(read.Receipt, ConfigurationService.Refusal(m, e.Message)).ConfigureAwait(false);
                return;
            }
        }
        if ((await handle.Acknowledge(read.Receipt, session.Reply).ConfigureAwait(false)).Verdict == Verdict.Admitted) session.Handed = true;
        else if (!session.Handed) await End(key, "its prepare's reply reached no one").ConfigureAwait(false);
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
        if (sent.Verdict != Verdict.Admitted && sent.Reason != Gone) throw new InvalidOperationException($"consumer {session.Consumer} did not end: {sent.Reason}");
        live.Remove(key);
        await Retire(session.Profile).ConfigureAwait(false);
    }

    /// <summary>The profile's set registered under its origin, `profile/` and the profile's hash, which is returned; none where the set holds no rule.</summary>
    async Task<string?> Register(Profile profile)
    {
        var (rules, origin) = (Compiler.Compile(profile), $"profile/{profile.ProfileHash}");
        if (rules.IsEmpty) return null;
        await handle.SendAdmittedAsync(new Message(Kinds.ConditionRegister, origin)
        {
            Body = new JsonObject { ["origin"] = origin, ["conditions"] = new JsonArray([.. rules.Select(c => JsonNode.Parse(Rules.ToJson(c)))]) }.ToJsonString(),
        }).ConfigureAwait(false);
        return origin;
    }

    /// <summary>The profile's set retired by the origin it was registered under, where no live session carries it.</summary>
    async Task Retire(string profile)
    {
        if (live.Values.Any(s => s.Profile == profile) || !sets.TryGetValue(profile, out var origin)) return;
        if (origin is not null)
            await handle.SendAdmittedAsync(new Message(Kinds.ConditionRetire, origin) { Body = JsonSerializer.Serialize(new { origin }) }).ConfigureAwait(false);
        sets.Remove(profile);
    }

    static (string Session, double Attempt)? Key(Message m) => (Text(m, "session"), m.Attrs["attempt"]) is ({ } session, Value.Number attempt) ? (session, attempt.V) : null;

    static string? Text(Message m, string name) => (m.Attrs[name] as Value.Text)?.V;
}
