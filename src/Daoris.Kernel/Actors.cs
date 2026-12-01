namespace Daoris.Kernel;

public enum ActorKind { Owner, Agent, Job, Anonymous, Plugin }

/// <summary>Where an actor works, given at its start and never changed by itself.</summary>
public sealed record ActorScope(string? Role = null, string? Line = null, string? Repository = null);

/// <summary>Who acted: an opaque id never reused, minted by the core. Ended is why it ended, null while it lives.</summary>
public sealed record Actor(string Id, ActorKind Kind, string? StartedBy, string Family, string? Role, string? Line, string? Repository, string Epoch, string? Ended = null)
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
    /// <summary>The one independence predicate: the same family. An anonymous caller shares none.</summary>
    bool SameFamily(Actor a, Actor b);
}

/// <summary>Each actor's record as facts under a folder; the record outlives the channel. Opening starts a new epoch and ends every actor still live
/// from an earlier one as interrupted.</summary>
public sealed class Actors : IActors
{
    sealed record ActorFact(string Type, string Id, ActorKind? Kind = null, string? StartedBy = null, string? Family = null, string? Role = null,
        string? Line = null, string? Repository = null, string? Epoch = null, string? Why = null);

    readonly FactLog<ActorFact> log;

    public Actors(string folder, IClock clock)
    {
        Directory.CreateDirectory(folder);
        log = new FactLog<ActorFact>(folder, "actors", clock);
        Epoch = Guid.NewGuid().ToString("N")[..12];
        foreach (var live in All().Values.Where(a => a.Ended is null))
            log.Append(new ActorFact("ended", live.Id, Why: "interrupted"));
        Owner = Mint(ActorKind.Owner, null, false, new ActorScope());
    }

    public Actor Owner { get; }

    public string Epoch { get; }

    public Actor Mint(ActorKind kind, Actor? startedBy, bool inheritFamily, ActorScope scope)
    {
        var id = "actor-" + Guid.NewGuid().ToString("N")[..12];
        var family = inheritFamily && startedBy is not null ? startedBy.Family : id;
        log.Append(new ActorFact("minted", id, kind, startedBy?.Id, family, scope.Role, scope.Line, scope.Repository, Epoch));
        return new(id, kind, startedBy?.Id, family, scope.Role, scope.Line, scope.Repository, Epoch);
    }

    public void End(Actor actor, string why)
    {
        if (Get(actor.Id) is { Ended: null }) log.Append(new ActorFact("ended", actor.Id, Why: why));
    }

    public Actor? Get(string id) => All().GetValueOrDefault(id);

    public bool SameFamily(Actor a, Actor b) => a.Kind != ActorKind.Anonymous && b.Kind != ActorKind.Anonymous && a.Family == b.Family;

    Dictionary<string, Actor> All() => log.Fold(new Dictionary<string, Actor>(), (all, f) =>
    {
        if (f.Type == "minted") all[f.Id] = new(f.Id, f.Kind!.Value, f.StartedBy, f.Family!, f.Role, f.Line, f.Repository, f.Epoch!);
        else if (all.TryGetValue(f.Id, out var a) && a.Ended is null) all[f.Id] = a with { Ended = f.Why };
        return all;
    });
}
