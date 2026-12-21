using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;
using Key = (string Session, double Attempt);

namespace Daoris.Configuration;

public sealed record LaunchCheck(bool HarnessSupported, bool ModelAvailable, string[] MissingVariables);

/// <summary>What prepare gives a session, as its reply carries it: the consumer opened for the attempt, its harness mode, doors, environment, cast, limit policy, compaction and
/// queues, the profile's two hashes, and the revision of the settings it was resolved from. Explain opens no consumer and includes the provider's own
/// classes, each key's origin and the files in force by the SHA-256 of their bytes, as `config.loaded@1` tells them, so a writer knows the hash it replaces.</summary>
public sealed record Given(long? Consumer, Harness Harness, ImmutableSortedDictionary<string, Door> Doors, ImmutableSortedDictionary<string, string> Env,
    Cast Cast, ImmutableSortedDictionary<string, string> Queues, string ProfileHash, string Revision, CompactionSettings? Compaction = null)
{
    internal static readonly JsonSerializerOptions Wire = new(JsonSerializerOptions.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public string[]? Asking { get; init; }
    public IReadOnlyDictionary<string, Cell>? Effective { get; init; }
    public LaunchCheck? Launch { get; init; }
    public bool Pinned { get; init; }
    public string? AccountId { get; init; }
    public int AskSeconds { get; init; } = Profile.DefaultAskSeconds;
    public string? Refusal { get; init; }
    public ImmutableArray<LimitStep> OnLimit { get; init; } = Profile.DefaultOnLimit;
    public ImmutableArray<Cast> Next { get; init; } = [];
    public string? Instructions { get; init; }
    /// <summary>Whether the session may take a reader's fix of its result back once (D43). Off unless the role sets it.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool ReviseOnce { get; init; }
    [System.Text.Json.Serialization.JsonIgnore] public ImmutableArray<Delegate> Delegates { get; init; } = [];
    public string GivenHash => Hashes.Given(this);
    public ImmutableSortedDictionary<string, Origin>? Origins { get; init; }
    public ImmutableSortedDictionary<string, string>? Files { get; init; }

    public string ToBody() => JsonSerializer.Serialize(this, Wire);

    /// <summary>What a driver can offer. A declaration can cover several acts.
    /// Each offered tool has just one concrete publication.</summary>
    public IEnumerable<KeyValuePair<string, Door>> OfferedDoors()
    {
        foreach (var (name, door) in Doors)
            if (door.Is != DoorIs.Own && door.Cell != Cell.Refused)
                yield return new(name, door with { Kind = RuntimeProtocol.Act(name) });
    }

    /// <summary>What is given, read back from a reply's body as <see cref="ToBody"/> wrote it: how the runtime reads prepare's reply.</summary>
    public static Given FromBody(string body) => JsonSerializer.Deserialize<Given>(body, Wire)!;

    public static Given BuiltIn { get; } = Of(null, Profile.Resolve([], new(), null), "");

    public IReadOnlyDictionary<string, SettingValue> Settings()
    {
        var values = Values();
        return Origins!.ToDictionary(p => p.Key, p => SettingValue.Of(p.Value, values.GetValueOrDefault(p.Key)));
    }

    // Explain and the editor use the same launch values, including account substitutions.
    internal Dictionary<string, JsonElement> Values()
    {
        static JsonElement Json<T>(T value) => JsonSerializer.SerializeToElement(value, Wire);
        var values = new Dictionary<string, JsonElement>
        {
            ["harness"] = Json(Harness),
            ["instructions"] = Json(Instructions ?? ""),
            ["onLimit"] = Json(OnLimit),
            ["cast.next"] = Json(Next),
            ["compaction.threshold"] = Json(Compaction?.Threshold),
            ["compaction.retain"] = Json(Compaction?.Retain),
            ["compaction.cast"] = Json(Compaction?.Cast),
            ["cast.provider"] = Json(Cast.Provider),
            ["cast.model"] = Json(Cast.Model),
            ["cast.effort"] = Json(Cast.Effort),
            ["cast.account"] = Json(Cast.Account),
            ["askSeconds"] = Json(AskSeconds),
            ["reviseOnce"] = Json(ReviseOnce),
        };
        foreach (var (name, value) in Env) values[$"env.{name}"] = Json(value);
        foreach (var (name, door) in Doors)
        {
            values[$"declared.doors.{name}"] = Json($"{door.Kind} · {JsonNamingPolicy.CamelCase.ConvertName(door.Is.ToString())}");
            values[$"doors.{name}"] = door.Cell == Cell.Refused ? Json(false) : Json(door.Cell);
        }
        foreach (var (name, kind) in Queues)
        {
            values[$"declared.queues.{name}"] = Json(kind);
            values[$"queues.{name}"] = Json(true);
        }
        return values;
    }

    public Attrs ConsumerAttrs(string kind, string session, Place place)
    {
        var attrs = Attrs.None.With("kind", kind).With("session", session).With("place", Value.List(place.Names));
        if (Cast.Provider is { } provider) attrs = attrs.With("provider", provider);
        if (Cast.Account is { } account) attrs = attrs.With("account", account);
        return Delegating(attrs);
    }

    /// <summary>The attributes with `delegates` as this given holds them, whatever they held before: each target's <see cref="Delegate.Target"/>,
    /// and none where the role names no one, so a reload that revokes or narrows them reaches the consumer Work judges a split by.</summary>
    public Attrs Delegating(Attrs attrs)
    {
        var kept = attrs.All.Where(a => a.Key != "delegates").Aggregate(Attrs.None, (all, a) => all.With(a.Key, a.Value));
        return Delegates.IsDefaultOrEmpty ? kept
            : kept.With("delegates", Value.List([.. Delegates.Select(d => Delegate.Target(d.Workspace, d.Role, d.Repository)).OfType<string>()]));
    }

    /// <summary>A helper or summary can ask for its own model and effort. Only a different provider needs another
    /// resolution at this role and place, from ordinary settings before either account's environment is applied.</summary>
    public async Task<Given> ForRunAsync(Cast? requested, Func<Cast, Task<Answer>> explain)
    {
        if (requested is null) return this;
        if (requested.Provider == Cast.Provider)
        {
            if (requested.OnAccount(Cast.Account) is not { } cast)
                return this with { Cast = requested, Refusal = "the same provider cannot use another account in this attempt" };
            return this with { Cast = cast, Pinned = Pinned || requested.Account is not null };
        }
        if (requested.Provider is null) return this with { Cast = requested, Refusal = "no provider is cast for it" };

        var answer = await explain(requested).ConfigureAwait(false);
        if (answer.Reply?.Message is not { Kind: ConfigurationService.Explained } reply)
            return this with { Cast = requested, Refusal = answer.Reply?.Message.Text ?? answer.Reason ?? "configuration could not resolve the cast" };
        return WithCastFrom(FromBody(reply.Body));
    }

    /// <summary>Keep the attempt's permissions and queues when binding a separately resolved cast.</summary>
    public Given WithCastFrom(Given choice) => this with
    {
        Cast = choice.Cast, Env = choice.Env, AccountId = choice.AccountId, Pinned = choice.Pinned, Refusal = choice.Refusal,
    };

    public Task<Given> ForSummaryAsync(Cast? fallback, Func<Cast, Task<Answer>> explain) =>
        ForRunAsync(Compaction?.Cast ?? fallback, explain);

    internal static Given Of(long? consumer, Profile profile, string revision) =>
        new(consumer, profile.Harness, profile.Doors, profile.Env, profile.Cast, profile.Queues, profile.ProfileHash, revision, profile.Compaction)
            { Pinned = profile.Pinned, AccountId = profile.AccountId, Refusal = profile.Refusal, OnLimit = profile.OnLimit, Next = profile.Next,
                AskSeconds = profile.AskSeconds, Instructions = profile.Instructions, Delegates = profile.Delegates, ReviseOnce = profile.ReviseOnce };
}

/// <summary>An attempt prepared: its role and place, which a reload resolves it from again; its consumer's attributes, which name its profile; whether that
/// profile's set holds a rule, so is registered while a live session carries it; what it is given, as its reply carries it; and whether a reply of it was
/// accepted for this consumer, including on an earlier attempt, after which it is the runtime's to release.</summary>
sealed record Session(string Role, Place Place, Attrs Attrs, bool Ruled, Given Given, Account? Selected)
{
    public bool Accepted { get; set; }
    public ImmutableArray<string> Joined { get; } = [.. Given.Queues.Keys];
    public long Consumer => Given.Consumer!.Value;
    public string Profile => Given.ProfileHash;
    public ImmutableSortedDictionary<string, Door> Doors { get; init; } = Given.Doors;
    public ImmutableArray<StandingGrant> Grants { get; init; } = [];
    public string? SwitchError { get; set; }

    // Keep the winning origins with the installed rules. A later read can no longer
    // tell which scope granted an allow, or distinguish it from an ordinary allow.
    public Session WithRules(Profile profile)
    {
        var grants = new List<StandingGrant>();
        foreach (var (name, door) in profile.Doors)
            if (door.Cell == Cell.Allow && profile.Origins.TryGetValue($"doors.{name}", out var source)
                && Scope.Of(source.File) is ({ } scope, true))
                grants.Add(new(scope.Name, Role, name, door.Permission));
        return this with { Doors = profile.Doors, Grants = [.. grants], SwitchError = null };
    }
}

/// <summary>The sessions configuration prepares (note 39), each by its session's id and attempt: a consumer can stay across a move, with the
/// session's attributes, judged by its profile's rule set while a live session carries the profile. A prepare, a release, a reply refused late and a reload's
/// switch are each a plan (<see cref="Plans"/>), carried out here step by step on the bus and recorded as each step comes to; what an ask reached is found
/// the same way. The queues the settings declare are declared as they are read. Its requests, the asks and the reloads come one at a time, as configuration
/// reads them. <paramref name="lease"/> is how long a take of a queue holds unrenewed.</summary>
sealed class Sessions(Handle handle, TimeSpan lease)
{
    readonly Dictionary<Key, Session> live = [];

    // Only sessions left on older profiles can still hold a grant absent from the listing.
    public SwitchFailure[] Failures => [.. live.Where(p => p.Value.SwitchError is not null)
        .Select(p => new SwitchFailure(p.Key.Session, p.Value.SwitchError!, p.Value.Grants))];

    /// <summary>Each registered profile's set: the id the kernel gave its first rule, and its doors in their rules' order, so a rule an ask names maps back to
    /// its door.</summary>
    readonly Dictionary<string, (long First, ImmutableArray<string> Doors)> sets = [];

    /// <summary>Each queue last declared, by its name: its kind, and the kernel's sentence where it refused it.</summary>
    readonly Dictionary<string, (string Kind, string? Refused)> queues = [];

    /// <summary>Each queue the settings declare, declared as a taking group on its kind where it is new since the last read (by its name or its kind): at
    /// configuration's start, so what is put there before any session serves it waits, and at each reload. Made again with its kind, a group keeps its cursor
    /// and takes configuration's limit and lease: as many takes at once as the kernel lets a group hold, each holding <paramref name="lease"/>. One the
    /// kernel refuses, since the record holds it with another kind, is told `config.rejected@1`, its subject the group, with the kernel's sentence, and a
    /// prepare whose role serves it is refused with it.</summary>
    public async Task DeclareAsync(IEnumerable<SettingsFile> settings, CancellationToken until = default)
    {
        foreach (var (queue, kind) in settings.SelectMany(f => f.Queues).Distinct().Where(q => queues.GetValueOrDefault(q.Key).Kind != q.Value))
        {
            until.ThrowIfCancellationRequested();
            var sent = await handle.SendAsync(new Message(Kinds.GroupCreate, Group(queue))
            {
                Body = JsonSerializer.Serialize(new { name = Group(queue), kinds = new[] { kind }, limit = int.MaxValue, lease = (long)lease.TotalMilliseconds, startAtCommit = true }),
            }).ConfigureAwait(false);
            queues[queue] = (kind, sent.Verdict == Verdict.Admitted ? null : $"queue {queue} is not declared: {sent.Reason}");
            if (queues[queue].Refused is { } why)
            {
                until.ThrowIfCancellationRequested();
                await handle.SendAdmittedAsync(new Message(ConfigurationService.Rejected, Group(queue)) { Text = why }).ConfigureAwait(false);
            }
        }
    }

    /// <summary>A prepare, its plan carried out, then answered with what the attempt is given; a step that fails (a resolution, a queue whose declaration the
    /// kernel refused, or a verb the kernel refuses) is answered refused with its sentence. A reply the kernel refuses late is carried out as its own plan.
    /// </summary>
    public async Task PrepareAsync(Read read, IReadOnlyList<SettingsFile> settings, string revision)
    {
        var m = read.Message.Message;
        Key key;
        Session session;
        var reuse = m.Attrs["reuse"] is Value.Number id ? (long?)id.V : null;
        var helper = reuse is not null && Text(m, "kind") == "helper";
        try
        {
            key = Attempt(m) ?? throw new ArgumentException("it lacks its session or its attempt");
            var plan = Plans.Prepare(live, queues, key, Where(m), m.Subject, settings, revision, ConfigurationService.RequestedCast(m), Except(m),
                reuse, helper, Text(m, "selection") == "automatic", AccountLoad.Read(m.Body));
            session = (await CarryAsync(key, plan, reuse, helper).ConfigureAwait(false))!;
        }
        catch (Exception e)
        {
            await handle.Acknowledge(read.Receipt, ConfigurationService.Refusal(m, e.Message)).ConfigureAwait(false);
            return;
        }
        var reply = new Message(ConfigurationService.Prepared, m.Subject) { Body = session.Given.ToBody() };
        if ((await handle.Acknowledge(read.Receipt, reply).ConfigureAwait(false)).Verdict == Verdict.Admitted || reuse is not null) session.Accepted = true;
        else if (Plans.Late(live, key) is { } late) await CarryAsync(key, late).ConfigureAwait(false);
    }

    /// <summary>A release, its plan carried out: answered released, or refused with its sentence, one naming no attempt prepared among them.</summary>
    public async Task ReleaseAsync(Read read)
    {
        var m = read.Message.Message;
        if (Attempt(m) is not { } key || Plans.End(live, key, "released") is not { } plan)
        {
            await handle.Acknowledge(read.Receipt, ConfigurationService.Refusal(m, "it names no attempt that is prepared")).ConfigureAwait(false);
            return;
        }
        Message answer;
        try
        {
            await CarryAsync(key, plan).ConfigureAwait(false);
            answer = new Message(ConfigurationService.Released, m.Subject);
        }
        catch (Exception e)
        {
            answer = ConfigurationService.Refusal(m, e.Message);
        }
        await handle.Acknowledge(read.Receipt, answer).ConfigureAwait(false);
    }

    /// <summary>A reload: each live session's switch carried out, where it has one. A step that fails is told `config.rejected@1` (its subject the session, its
    /// text the sentence, naming the profile it is judged by): one before the switch leaves the session as it was, on its old set, for the next reload to
    /// switch again.</summary>
    public async Task ReloadAsync(IReadOnlyList<SettingsFile> settings, string revision)
    {
        foreach (var key in live.Keys.ToList())
            try
            {
                if (Plans.Switch(live, key, settings, revision) is { } plan) await CarryAsync(key, plan).ConfigureAwait(false);
                else live[key].SwitchError = null;
            }
            catch (Exception e)
            {
                var installed = live[key];
                var why = $"session {key.Session}'s settings are not all in force: {e.Message}; it is judged by profile {installed.Profile}";
                // Retirement can fail after the switch. Only the installed profile judges the next act.
                var failed = installed.Given.Revision != revision;
                if (failed) installed.SwitchError = why;
                await handle.SendAdmittedAsync(new Message(ConfigurationService.Rejected, key.Session)
                {
                    Text = why, Attrs = failed ? Attrs.None.With("switch", "failed") : Attrs.None,
                }).ConfigureAwait(false);
            }
    }

    public Asking Ask(JsonNode ask, Folder settings) => Plans.Ask(settings.Services, live, sets, settings.Files, ask);

    public bool InForce(Asking asked) => live.Values.Any(s => s.Consumer == asked.Session!.Consumer && asked.Matches(s.Doors, Cell.Allow));

    /// <summary>A plan's steps carried out in its order on the attempt's consumer, the one its open makes or the live session's, each recorded as it comes to: a
    /// set by the id the kernel gave its first rule, the consumer by its id, the attempt as kept. A step refused throws its sentence; one after an open first
    /// ends that consumer and retires the plan's undo. The attempt as kept.</summary>
    async Task<Session?> CarryAsync(Key key, Plan plan, long? reuse = null, bool helper = false)
    {
        var kept = live.GetValueOrDefault(key);
        var (consumer, opened) = (kept?.Consumer ?? reuse, (long?)null);
        try
        {
            foreach (var step in plan.Steps)
                switch (step)
                {
                    case Step.Register r:
                        sets[r.Profile] = (await Register(Origin(r.Profile), r.Rules).ConfigureAwait(false), r.Doors);
                        break;
                    case Step.Open o:
                        var open = ConfigurationService.OpenConsumer(o.Subject, o.Attrs);
                        consumer = opened = (await handle.SendAdmittedAsync(open).ConfigureAwait(false)).Made;
                        break;
                    case Step.Switch s:
                        await handle.SendAdmittedAsync(new Message(Kinds.ConsumerAttrs, key.Session) { Body = $$"""{"consumer":{{consumer}},"attrs":{{s.Attrs.ToJson()}}}""" })
                            .ConfigureAwait(false);
                        break;
                    case Step.Join j:
                        if (j.Refused is { } why) throw new InvalidOperationException(why);
                        await handle.SendAdmittedAsync(new Message(j.Leave ? Kinds.GroupLeave : Kinds.GroupJoin, Group(j.Queue))
                            { Body = JsonSerializer.Serialize(new { group = Group(j.Queue), consumer }) })
                            .ConfigureAwait(false);
                        break;
                    case Step.End e:
                        await ConfigurationService.EndConsumerAsync(handle, consumer!.Value, key.Session, e.Reason).ConfigureAwait(false);
                        break;
                    case Step.Keep k:
                        kept = k.Session is null ? null : k.Session with { Given = k.Session.Given with { Consumer = consumer } };
                        if (helper) break;
                        if (reuse is not null) live.Remove((key.Session, key.Attempt - 1));
                        if (kept is null) live.Remove(key);
                        else live[key] = kept;
                        break;
                    case Step.Retire r:
                        await Retire(r.Profile).ConfigureAwait(false);
                        break;
                }
        }
        catch (Exception) when (opened is { } id)
        {
            await ConfigurationService.EndConsumerAsync(handle, id, key.Session, "a queue its role serves was refused").ConfigureAwait(false);
            if (plan.Undo is { } undo) await Retire(undo).ConfigureAwait(false);
            throw;
        }
        return kept;
    }

    public Task RegisterStandingAsync() => Register("standing", [
        new(0, Effect.Allow, new("*", [new("consumer.kind", Op.Eq, Value.Of("helper"))])),
        new(0, Effect.Deny, new(Kinds.ConsumerAttrs, [new("msg.sender", Op.Ne, Value.Of(handle.Consumer))])),
        .. Services.Continuation(Effect.Allow, new Test("consumer.session", Op.Eq, Other: "msg.previous.session"))]);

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

    static Key? Attempt(Message m) => (Text(m, "session"), m.Attrs["attempt"]) is ({ } session, Value.Number attempt) ? (session, attempt.V) : null;

    internal static IReadOnlyCollection<string>? Except(Message m) => m.Attrs["except"] switch
    {
        null => null,
        Value.Texts names => names.V,
        _ => throw new ArgumentException("except must be a list of account names"),
    };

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
