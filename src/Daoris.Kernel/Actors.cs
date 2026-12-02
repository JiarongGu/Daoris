using Daoris.Kernel.Rows;

namespace Daoris.Kernel;

public enum ActorKind { Owner, Agent, Job, Anonymous, Plugin }

/// <summary>Where an actor works, given at its start and never changed by itself; Agent is the kind of agent behind it, where one is.</summary>
public sealed record ActorScope(string? Role = null, string? Line = null, string? Repository = null, string? Agent = null);

/// <summary>Who acted: an opaque id never reused, minted by the core. Ended is why it ended, null while it lives.</summary>
public sealed record Actor(string Id, ActorKind Kind, string? StartedBy, string Family, string? Role, string? Line, string? Repository, string Epoch, string? Ended = null, string? Agent = null)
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
    /// <summary>The one independence predicate: the same family. An anonymous caller shares none.</summary>
    bool SameFamily(Actor a, Actor b);
}

/// <summary>Each actor's record as facts under a folder; the record outlives the channel. Opening starts a new epoch and ends every actor still live
/// from an earlier one as interrupted.</summary>
public sealed class Actors : IActors
{
    sealed record ActorFact(string Type, string Id, ActorKind? Kind = null, string? StartedBy = null, string? Family = null, string? Role = null,
        string? Line = null, string? Repository = null, string? Epoch = null, string? Why = null, string? Agent = null);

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
        var actor = new Actor(id, kind, startedBy?.Id, family, scope.Role, scope.Line, scope.Repository, Epoch, Agent: scope.Agent);
        lock (gate)
        {
            log.Append(new ActorFact("minted", id, kind, startedBy?.Id, family, scope.Role, scope.Line, scope.Repository, Epoch, Agent: scope.Agent));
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

    /// <summary>The one wording of an actor: the owner, an outside caller, an agent (a holder when it works on no line, else a line's agent; the front desk is the `desk` role) or a job, each with its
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
            ActorKind.Job => role is null ? new Words("actor.job.background") : JobRoles.Contains(role) ? new Words("actor.job." + role) : new Words("actor.job", null, Role(role)),
            _ => new Words("actor." + (role == "desk" ? "desk" : role is null ? "unnamed" : line is null ? "holder" : "agent") + (agent is null ? ".alone" : ""),
                Args(("agent", agent)), role is null or "desk" ? null : Role(role)),
        };
    }

    static readonly HashSet<string> JobRoles = ["work", "delivery", "lines", "intake", "bus"];

    static Dictionary<string, Words> Role(string role) => new() { ["role"] = Wording.Role(role) };   // a part of the actor's words, said in the reader's language

    public bool SameFamily(Actor a, Actor b) => a.Kind != ActorKind.Anonymous && b.Kind != ActorKind.Anonymous && a.Family == b.Family;

    Dictionary<string, Actor> All() => log.Fold(new Dictionary<string, Actor>(), (all, f) =>
    {
        if (f.Type == "minted") all[f.Id] = new(f.Id, f.Kind!.Value, f.StartedBy, f.Family!, f.Role, f.Line, f.Repository, f.Epoch!, Agent: f.Agent);
        else if (all.TryGetValue(f.Id, out var a) && a.Ended is null) all[f.Id] = a with { Ended = f.Why };
        return all;
    });
}
