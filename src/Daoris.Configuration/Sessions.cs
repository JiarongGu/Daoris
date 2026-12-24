using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Key = (string Session, double Attempt);

namespace Daoris.Configuration;

/// <summary>One cast of a role checked for a launch without one (note 80): why its driver cannot carry the role, why no account of it is ready, and the
/// variables its launch still lacks.</summary>
public sealed record LaunchCheck(Cast Cast, Unfit? Unfit, string? Refusal, string[] MissingVariables)
{
    public bool Ready => Unfit is null && Refusal is null && MissingVariables.Length == 0;
}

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
    /// <summary>The role's rules on the provider's own acts, in force when this was read.</summary>
    public OwnRules Own { get; init; } = OwnRules.None;
    /// <summary>The cast given and then each cast that may follow it, in order, as an explain checks them.</summary>
    public ImmutableArray<LaunchCheck>? Launch { get; init; }
    public bool Pinned { get; init; }
    public string? AccountId { get; init; }
    /// <summary>The site the chosen account lives at, whose spelling <see cref="Env"/> is in. None for the system Daoris runs on.</summary>
    public string? Site { get; init; }
    public int AskSeconds { get; init; } = Profile.DefaultAskSeconds;
    public string? Refusal { get; init; }
    public ImmutableArray<LimitStep> OnLimit { get; init; } = Profile.DefaultOnLimit;
    public ImmutableArray<Cast> Next { get; init; } = [];
    public string? Instructions { get; init; }
    /// <summary>The companion who takes the role up, by the name the settings give them.</summary>
    public string? Named { get; init; }
    /// <summary>Whether the session may take a reader's fix of its result back once (D43). Off unless the role sets it.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool ReviseOnce { get; init; }
    /// <summary>What a session brings of the setup its maker's program already has, and what a reader brings (note 117).</summary>
    public Setup Setup { get; init; } = Setup.Usual;
    public Setup ReaderSetup { get; init; } = Setup.None;
    [System.Text.Json.Serialization.JsonIgnore] public ImmutableArray<Delegate> Delegates { get; init; } = [];
    [System.Text.Json.Serialization.JsonIgnore] internal ImmutableArray<Mate> Mates { get; init; } = [];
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
            ["setup.personal"] = Json(Setup.Personal),
            ["setup.project"] = Json(Setup.Project),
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
    /// and none where the role names no one, so a reload that revokes or narrows them reaches the consumer Work judges a split by. The companions there are
    /// go the same way.</summary>
    public Attrs Delegating(Attrs attrs)
    {
        var kept = attrs.All.Where(a => a.Key is not ("delegates" or Mate.Attr)).Aggregate(Attrs.None, (all, a) => all.With(a.Key, a.Value));
        if (!Mates.IsDefaultOrEmpty) kept = kept.With(Mate.Attr, Mate.Carried(Mates));
        return Delegates.IsDefaultOrEmpty ? kept
            : kept.With("delegates", Value.List([.. Delegates.Select(d => d.Carried).OfType<string>()]));
    }

    /// <summary>Keep the attempt's permissions and queues when binding a separately resolved cast.</summary>
    public Given WithCastFrom(Given choice) => this with
    {
        Cast = choice.Cast, Env = choice.Env, AccountId = choice.AccountId, Site = choice.Site, Pinned = choice.Pinned, Refusal = choice.Refusal,
    };

    public static Given Of(long? consumer, Profile profile, string revision) =>
        new(consumer, profile.Harness, profile.Doors, profile.Env, profile.Cast, profile.Queues, profile.ProfileHash, revision, profile.Compaction)
            { Pinned = profile.Pinned, AccountId = profile.AccountId, Site = profile.Selected?.Site, Refusal = profile.Refusal, OnLimit = profile.OnLimit, Next = profile.Next,
                AskSeconds = profile.AskSeconds, Instructions = profile.Instructions, Named = profile.Named, Delegates = profile.Delegates, Mates = profile.Mates, ReviseOnce = profile.ReviseOnce,
                Setup = profile.Setup, ReaderSetup = profile.ReaderSetup };
}

/// <summary>An attempt keeps its role and place for reload, the consumer attributes and the reply given to the runtime.
/// Once the runtime has accepted the consumer on any attempt, it owns the release.</summary>
sealed record Session(string Role, Place Place, Attrs Attrs, Given Given, Account? Selected)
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
/// session's attributes, judged by its profile's rule set while a live session carries the profile. Register before the first open or switch,
/// retire after the last consumer leaves. A refused join ends the new consumer and undoes only its own registration.
/// The queues the settings declare are declared as they are read. Its requests, the asks and the reloads come one at a time, as configuration
/// reads them. <paramref name="lease"/> is how long a take of a queue holds unrenewed.</summary>
sealed class Sessions(Handle handle, Services services, TimeSpan lease)
{
    readonly Dictionary<Key, Session> live = [];
    public StringComparer Variables { get; init; } = StringComparer.Ordinal;
    /// <summary>The person's own search path as it is now (<see cref="Profile.Found"/>).</summary>
    public Func<string?>? SearchPath { get; init; }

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

    /// <summary>A resend keeps its attempt. Only an unaccepted opening is undone when its reply arrives late.</summary>
    public async Task PrepareAsync(Read read, IReadOnlyList<SettingsFile> settings, string revision)
    {
        var m = read.Message.Message;
        Key key;
        Session session;
        var reuse = m.Attrs["reuse"] is Value.Number id ? (long?)id.V : null;
        try
        {
            key = Attempt(m) ?? throw new ArgumentException("it lacks its session or its attempt");
            var (role, place) = Where(m);
            var except = Except(m);
            var load = AccountLoad.Read(m.Body);
            if (!live.TryGetValue(key, out session!))
            {
                var profile = Profile.Resolve(settings, place, role, ConfigurationService.RequestedCast(m), except,
                    Text(m, "selection") == "automatic", load, Variables).Found(SearchPath);
                if (Text(m, "companion") is { } who) profile = Companion.Of(settings, who).Take(profile);
                session = await OpenAsync(key, m, role, place, profile, revision, reuse).ConfigureAwait(false);
            }
            else if (reuse is not null && Text(m, "kind") != "helper") live.Remove((key.Session, key.Attempt - 1));
        }
        catch (Exception e)
        {
            await handle.Acknowledge(read.Receipt, ConfigurationService.Refusal(m, e.Message)).ConfigureAwait(false);
            return;
        }
        var reply = new Message(ConfigurationService.Prepared, m.Subject) { Body = session.Given.ToBody() };
        if ((await handle.Acknowledge(read.Receipt, reply).ConfigureAwait(false)).Verdict == Verdict.Admitted || reuse is not null) session.Accepted = true;
        else if (!session.Accepted) await EndAsync(key, session, "its prepare's reply was refused late").ConfigureAwait(false);
    }

    /// <summary>End the consumer before forgetting its attempt. A refused end leaves it live for a retry.</summary>
    public async Task ReleaseAsync(Read read)
    {
        var m = read.Message.Message;
        if (Attempt(m) is not { } key || !live.TryGetValue(key, out var session))
        {
            await handle.Acknowledge(read.Receipt, ConfigurationService.Refusal(m, "it names no attempt that is prepared")).ConfigureAwait(false);
            return;
        }
        Message answer;
        try
        {
            await EndAsync(key, session, "released").ConfigureAwait(false);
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
                var was = live[key];
                if (was.Given.Revision == revision) { was.SwitchError = null; continue; }
                var profile = Profile.Reload(settings, was, Variables).Found(SearchPath);
                var given = Plans.ForRun(was.Consumer, profile, revision, was.Role, was.Place, services);
                var attrs = given.Delegating(was.Attrs.With("profile", given.ProfileHash).With("revision", revision));
                var next = was.WithRules(profile) with { Attrs = attrs, Given = given };
                await RegisterFirstAsync(profile).ConfigureAwait(false);
                await SwitchAsync(key, next).ConfigureAwait(false);
                live[key] = next;
                await RetireUnusedAsync(was.Profile).ConfigureAwait(false);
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

    public Asking Ask(JsonNode ask, Folder settings) => Plans.Ask(services, live, sets, settings.Files, ask);

    public bool InForce(Asking asked) => live.Values.Any(s => s.Consumer == asked.Session!.Consumer && asked.Matches(s.Doors, Cell.Allow));

    async Task<Session> OpenAsync(Key key, Message request, string role, Place place, Profile profile, string revision, long? reuse)
    {
        var given = Plans.ForRun(reuse, profile, revision, role, place, services);
        if (reuse is not null && Text(request, "kind") == "helper")
        {
            var child = given.ConsumerAttrs("helper", key.Session, place).With("role", role);
            var helper = new Session(role, place, child, given, profile.Selected);
            await SwitchAsync(key, helper).ConfigureAwait(false);
            return helper;
        }

        var attrs = Plans.Agent(given, key.Session, role, place);
        // Records answers an independent reader by the work it checks. Each attempt of the session keeps the mark.
        if (Text(request, "reads") is { } reads) attrs = attrs.With("reads", reads);
        var session = new Session(role, place, attrs, given, profile.Selected).WithRules(profile);
        if (reuse is not null)
        {
            Key prior = (key.Session, key.Attempt - 1);
            if (!live.TryGetValue(prior, out var previous) || previous.Consumer != reuse
                || (previous.Role, previous.Place) != (role, place) || previous.Profile != session.Profile)
                throw new InvalidOperationException("the previous attempt does not hold this consumer and profile");
            await JoinAsync(session, previous.Joined).ConfigureAwait(false);
            await SwitchAsync(key, session).ConfigureAwait(false);
            live.Remove(prior);
        }
        else
        {
            var registered = await RegisterFirstAsync(profile).ConfigureAwait(false);
            var open = ConfigurationService.OpenConsumer(request.Subject, attrs);
            var id = (await handle.SendAdmittedAsync(open).ConfigureAwait(false)).Made!.Value;
            session = session with { Given = given with { Consumer = id } };
            try { await JoinAsync(session, []).ConfigureAwait(false); }
            catch
            {
                await ConfigurationService.EndConsumerAsync(handle, id, key.Session, "a queue its role serves was refused").ConfigureAwait(false);
                if (registered) await Retire(session.Profile).ConfigureAwait(false);
                throw;
            }
        }
        return live[key] = session;
    }

    async Task JoinAsync(Session session, ImmutableArray<string> joined)
    {
        Task Change(string kind, string group) => handle.SendAdmittedAsync(new Message(kind, group)
            { Body = JsonSerializer.Serialize(new { group, consumer = session.Consumer }) });
        // Reusing a queue name can hide a refused change of kind. Check the whole role before changing any membership.
        foreach (var queue in session.Joined)
            if (queues.GetValueOrDefault(queue).Refused is { } why) throw new InvalidOperationException(why);
        foreach (var queue in session.Joined.Except(joined))
            await Change(Kinds.GroupJoin, Group(queue)).ConfigureAwait(false);
        foreach (var queue in joined.Except(session.Joined))
            await Change(Kinds.GroupLeave, Group(queue)).ConfigureAwait(false);
    }

    Task SwitchAsync(Key key, Session session) => handle.SendAdmittedAsync(new Message(Kinds.ConsumerAttrs, key.Session)
        { Body = $$"""{"consumer":{{session.Consumer}},"attrs":{{session.Attrs.ToJson()}}}""" });

    async Task EndAsync(Key key, Session session, string reason)
    {
        await ConfigurationService.EndConsumerAsync(handle, session.Consumer, key.Session, reason).ConfigureAwait(false);
        live.Remove(key);
        await RetireUnusedAsync(session.Profile).ConfigureAwait(false);
    }

    async Task<bool> RegisterFirstAsync(Profile profile)
    {
        var hash = profile.ProfileHash;
        if (live.Values.Any(s => s.Profile == hash)) return false;
        var rules = Compiler.Compile(profile);
        if (rules.IsEmpty) return false;
        sets[hash] = (await Register(Origin(hash), rules).ConfigureAwait(false), [.. profile.Doors.Keys]);
        return true;
    }

    Task RetireUnusedAsync(string hash) =>
        sets.ContainsKey(hash) && !live.Values.Any(s => s.Profile == hash) ? Retire(hash) : Task.CompletedTask;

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
