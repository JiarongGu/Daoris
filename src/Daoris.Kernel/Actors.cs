using Daoris.Kernel.Rows;

namespace Daoris.Kernel;

public enum ActorKind { Root, Agent, Job, Anonymous, Plugin }

/// <summary>Where an actor works, given at its start and never changed by itself; Agent is the kind of agent behind it, where one is.</summary>
public sealed record ActorScope(string? Role = null, string? Session = null, string? Repository = null, string? Agent = null);

/// <summary>Who acted: an opaque id never reused, minted by the core. Ended is why it ended, null while it lives.</summary>
public sealed record Actor(string Id, ActorKind Kind, string? StartedBy, string Session, string? Role, string? Repository, string Epoch, string? Ended = null, string? Agent = null)
{
    /// <summary>Whether it works for a session of root's (a part, a hand-over, a helper, a session's own job) and not for itself.</summary>
    public bool InSession => Session != Id;

    /// <summary>What a line of English calls it: its role, else its kind (`root`, `agent`, `job`).</summary>
    public string Called => Role ?? Kind.ToString().ToLowerInvariant();
    public bool Speaks => Kind is ActorKind.Agent or ActorKind.Plugin;   // its words are its own to show: not root's press or a unit's job

    /// <summary>The one actor of a caller the core opened no channel to: it reads and does `none`-class acts.</summary>
    public static readonly Actor Anonymous = new("anonymous", ActorKind.Anonymous, null, "anonymous", null, null, "-");
}

public interface IActors
{
    string Epoch { get; }
    /// <summary>Root's seat in this epoch: the actor of the console (later the window) that runs the host.</summary>
    Actor Root { get; }
    /// <summary>A new actor; its session (the Daoris session it serves) is the scope's, else its own.</summary>
    Actor Mint(ActorKind kind, Actor? startedBy, ActorScope scope);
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
    sealed record ActorFact(string Type, string Id, ActorKind? Kind = null, string? StartedBy = null, string? Session = null, string? Role = null,
        string? Repository = null, string? Epoch = null, string? Why = null, string? Agent = null);

    readonly FactLog<ActorFact> log;
    readonly object gate = new();
    readonly Dictionary<string, Actor> known;   // the fold of the log, kept as it is appended: this instance is the log's one writer

    public Actors(string folder, TimeProvider clock)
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
        Root = Create(ActorKind.Root, null, new ActorScope());
    }

    public Actor Root { get; }

    public string Epoch { get; }

    /// <summary>A new actor of any kind but root's: root is the one `Root` each epoch, minted by the opening alone, and `Get` resolves one of any epoch.</summary>
    public Actor Mint(ActorKind kind, Actor? startedBy, ActorScope scope) =>
        kind == ActorKind.Root ? throw new ArgumentException("only opening the actors mints root", nameof(kind)) : Create(kind, startedBy, scope);

    Actor Create(ActorKind kind, Actor? startedBy, ActorScope scope)
    {
        var id = "actor-" + Guid.NewGuid().ToString("N")[..12];
        var session = scope.Session ?? id;
        var actor = new Actor(id, kind, startedBy?.Id, session, scope.Role, scope.Repository, Epoch, Agent: scope.Agent);
        lock (gate)
        {
            log.Append(new ActorFact("minted", id, kind, startedBy?.Id, session, scope.Role, scope.Repository, Epoch, Agent: scope.Agent));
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

    public Words Describe(string? id) => id == Actor.Anonymous.Id ? Worded(ActorKind.Anonymous) : id is null || Get(id) is not { } actor ? new Words("actor.unknown") : Worded(actor.Kind, actor.Role, actor.InSession, actor.Agent);

    /// <summary>The one wording of an actor: root, an outside caller, an agent (a holder when it works for no session, else a session's agent) or a job, each with its
    /// role and the agent behind it where the core knows them. A unit that words an actor it holds no id for (a check's reviewer, a speaker a session's story names) calls this too. The catalogue words
    /// are `actor.*` in the Kernel's `Words.json`; a job of a unit it names has a key of its own and the rest say their role.</summary>
    public static Words Worded(ActorKind kind, string? role = null, bool inSession = false, string? agent = null)
    {
        Dictionary<string, string> Args(params (string, string?)[] pairs) => pairs.Where(p => p.Item2 is not null).ToDictionary(p => p.Item1, p => p.Item2!);
        return kind switch
        {
            ActorKind.Root => new Words("actor.root"),
            ActorKind.Anonymous => new Words("actor.anonymous"),
            ActorKind.Plugin => new Words("actor.plugin", Args(("plugin", role?[(role.IndexOf(':') + 1)..]))),   // its scope is `plugin:<id>`
            ActorKind.Job => JobRoles.Contains(role!) ? new Words("actor.job." + role) : new Words("actor.job", null, new Dictionary<string, Words> { ["role"] = Wording.Role(role!) }),   // a job always has its role
            _ => new Words("actor." + (role is null ? "unnamed" : inSession ? "agent" : "holder") + (agent is null ? ".alone" : ""),
                Args(("agent", agent)), role is null ? null : new Dictionary<string, Words> { ["role"] = Wording.Role(role) }),   // the role a part, in the reader's language
        };
    }

    static readonly HashSet<string> JobRoles = ["work", "delivery", "lines", "bus"];

    Dictionary<string, Actor> All() => log.Fold(new Dictionary<string, Actor>(), (all, f) =>
    {
        if (f.Type == "minted") all[f.Id] = new(f.Id, f.Kind!.Value, f.StartedBy, f.Session!, f.Role, f.Repository, f.Epoch!, Agent: f.Agent);
        else if (all.TryGetValue(f.Id, out var a) && a.Ended is null) all[f.Id] = a with { Ended = f.Why };
        return all;
    });
}

/// <summary>Separation of duties, written once: neither a check (of a result: a gate, a reader, a holder reading a change) nor a review (of a request) is ever answered from a session that made
/// the work, whatever the model: even the same one in a fresh session reaches its own conclusions. A session is the Daoris session an actor serves (its id, `SessionId`); every part of a session, a hand-over and any helper
/// a part starts is minted with it. A checker or holder is minted with none and is its own; root is root and never a maker, and an anonymous caller shares no session.</summary>
public static class Separation
{
    public static bool Allows(Actor checker, string session) => checker.Session != session;
}
