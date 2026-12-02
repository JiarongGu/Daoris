using Daoris.Kernel.Rows;

namespace Daoris.Kernel;

public enum ActorKind { Owner, Agent, Job, Anonymous, Plugin }

/// <summary>Where an actor works, given at its start and never changed by itself; Agent is the kind of agent behind it, where one is; Vendor is the maker of the model behind it (the agent's own statement).</summary>
public sealed record ActorScope(string? Role = null, string? Line = null, string? Repository = null, string? Agent = null, string? Vendor = null);

/// <summary>Who acted: an opaque id never reused, minted by the core. Ended is why it ended, null while it lives.</summary>
public sealed record Actor(string Id, ActorKind Kind, string? StartedBy, string Family, string? Role, string? Line, string? Repository, string Epoch, string? Ended = null, string? Agent = null, string? Vendor = null)
{
    /// <summary>The one actor of a caller the core opened no channel to: it reads and does `none`-class acts.</summary>
    public static readonly Actor Anonymous = new("anonymous", ActorKind.Anonymous, null, "anonymous", null, null, null, "-");
}

public interface IActors
{
    string Epoch { get; }
    /// <summary>The owner's seat in this epoch: the actor of the console (later the window) that runs the host.</summary>
    Actor Owner { get; }
    /// <summary>A new actor; its family is its starter's when inherited (and there is a starter), else its own.</summary>
    Actor Mint(ActorKind kind, Actor? startedBy, bool inheritFamily, ActorScope scope);
    void End(Actor actor, string why);
    Actor? Get(string id);
    /// <summary>One actor in words, by what the core knows of it (kind, role, agent) as catalogue keys with arguments, never its id; an id no actor of this home has is `actor.unknown`. Reads an
    /// in-memory fold, so a row build words each of its actors without reading the log.</summary>
    Words Describe(string? id);
}

/// <summary>Each actor's record as facts under a folder; the record outlives the channel. Opening starts a new epoch and ends every actor still live
/// from an earlier one as interrupted.</summary>
public sealed class Actors : IActors
{
    sealed record ActorFact(string Type, string Id, ActorKind? Kind = null, string? StartedBy = null, string? Family = null, string? Role = null,
        string? Line = null, string? Repository = null, string? Epoch = null, string? Why = null, string? Agent = null, string? Vendor = null);

    readonly FactLog<ActorFact> log;
    readonly object gate = new();
    readonly Dictionary<string, Actor> known;   // the fold of the log, kept as it is appended: this instance is the log's one writer

    public Actors(string folder, IClock clock)
    {
        Directory.CreateDirectory(folder);
        log = new FactLog<ActorFact>(folder, "actors", clock);
        Epoch = Guid.NewGuid().ToString("N")[..12];
        known = All();
        foreach (var live in known.Values.Where(a => a.Ended is null).ToList())
        {
            log.Append(new ActorFact("ended", live.Id, Why: "interrupted"));
            known[live.Id] = live with { Ended = "interrupted" };
        }
        Owner = Mint(ActorKind.Owner, null, false, new ActorScope());
    }

    public Actor Owner { get; }

    public string Epoch { get; }

    public Actor Mint(ActorKind kind, Actor? startedBy, bool inheritFamily, ActorScope scope)
    {
        var id = "actor-" + Guid.NewGuid().ToString("N")[..12];
        var family = inheritFamily && startedBy is not null ? startedBy.Family : id;
        var actor = new Actor(id, kind, startedBy?.Id, family, scope.Role, scope.Line, scope.Repository, Epoch, Agent: scope.Agent, Vendor: scope.Vendor);
        lock (gate)
        {
            log.Append(new ActorFact("minted", id, kind, startedBy?.Id, family, scope.Role, scope.Line, scope.Repository, Epoch, Agent: scope.Agent, Vendor: scope.Vendor));
            known[id] = actor;
        }
        return actor;
    }

    public void End(Actor actor, string why)
    {
        lock (gate)
        {
            if (!known.TryGetValue(actor.Id, out var now) || now.Ended is not null) return;
            log.Append(new ActorFact("ended", actor.Id, Why: why));
            known[actor.Id] = now with { Ended = why };
        }
    }

    public Actor? Get(string id) { lock (gate) return known.GetValueOrDefault(id); }

    public Words Describe(string? id) => id == Actor.Anonymous.Id ? Worded(ActorKind.Anonymous) : id is null || Get(id) is not { } actor ? new Words("actor.unknown") : Worded(actor.Kind, actor.Role, actor.Line, actor.Agent);

    /// <summary>The one wording of an actor: the owner, an outside caller, an agent (a holder when it works on no line, else a line's agent) or a job, each with its
    /// role and the agent behind it where the core knows them. A unit that words an actor it holds no id for (a gate's answerer, a speaker a line's story names) calls this too. The catalogue words
    /// are `actor.*` in the Kernel's `Words.json`; a job of a unit it names has a key of its own and the rest say their role.</summary>
    public static Words Worded(ActorKind kind, string? role = null, string? line = null, string? agent = null)
    {
        Dictionary<string, string> Args(params (string, string?)[] pairs) => pairs.Where(p => p.Item2 is not null).ToDictionary(p => p.Item1, p => p.Item2!);
        return kind switch
        {
            ActorKind.Owner => new Words("actor.owner"),
            ActorKind.Anonymous => new Words("actor.anonymous"),
            ActorKind.Plugin => new Words("actor.plugin", Args(("plugin", role?[(role.IndexOf(':') + 1)..]))),   // its scope is `plugin:<id>`
            ActorKind.Job => JobRoles.Contains(role!) ? new Words("actor.job." + role) : new Words("actor.job", null, new Dictionary<string, Words> { ["role"] = Wording.Role(role!) }),   // a job always has its role
            _ => new Words("actor." + (role is null ? "unnamed" : line is null ? "holder" : "agent") + (agent is null ? ".alone" : ""),
                Args(("agent", agent)), role is null ? null : new Dictionary<string, Words> { ["role"] = Wording.Role(role) }),   // the role a part, in the reader's language
        };
    }

    static readonly HashSet<string> JobRoles = ["work", "delivery", "lines", "intake", "bus"];

    Dictionary<string, Actor> All() => log.Fold(new Dictionary<string, Actor>(), (all, f) =>
    {
        if (f.Type == "minted") all[f.Id] = new(f.Id, f.Kind!.Value, f.StartedBy, f.Family!, f.Role, f.Line, f.Repository, f.Epoch!, Agent: f.Agent, Vendor: f.Vendor);
        else if (all.TryGetValue(f.Id, out var a) && a.Ended is null) all[f.Id] = a with { Ended = f.Why };
        return all;
    });
}

/// <summary>Separation of duties, written once: who may check what others made. Lineage is never a maker's, on every check (never check your own work);
/// for a review of a run's change the vendor is never a maker's either (a check from another maker of model). The owner is root and never a maker. An
/// anonymous caller shares no lineage; an actor with no agent has no vendor, and is never barred by one.</summary>
public static class Separation
{
    public static bool Allows(Actor checker, IEnumerable<Actor> makers, bool review) =>
        checker.Kind == ActorKind.Anonymous || makers.All(m => m.Kind == ActorKind.Anonymous || m.Family != checker.Family) && Allows(checker.Vendor, makers, review);

    /// <summary>A checker not yet an actor (a holder still to be started, a reader) has no lineage of a maker's, only its vendor.</summary>
    public static bool Allows(string? vendor, IEnumerable<Actor> makers, bool review) => !review || vendor is null || makers.All(m => m.Vendor != vendor);
}
