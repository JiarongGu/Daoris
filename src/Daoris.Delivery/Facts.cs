using System.Text.Json.Serialization;
using Daoris.Kernel;

namespace Daoris.Delivery;

/// <summary>One fact of a run's log. Nothing else about a run is stored: its state is the fold of these (the judge reads them).</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(Taken), "taken")]
[JsonDerivedType(typeof(Submitted), "submitted")]
[JsonDerivedType(typeof(Asked), "asked")]
[JsonDerivedType(typeof(Answered), "answered")]
[JsonDerivedType(typeof(Red), "red")]
[JsonDerivedType(typeof(Blocked), "blocked")]
[JsonDerivedType(typeof(Landed), "landed")]
[JsonDerivedType(typeof(Returned), "returned")]
[JsonDerivedType(typeof(Stopped), "stopped")]
[JsonDerivedType(typeof(Deciding), "deciding")]
[JsonDerivedType(typeof(Routed), "routed")]
public abstract record RunFact;

/// <summary>The copy the run took; its path goes to the builder, never to a row.</summary>
public sealed record Taken(string Repo, string Quest, string Branch, string Line, string CopyId, string CopyPath) : RunFact;
/// <summary>Paths are the files the candidate changes against the line (what the owner's condition reads).</summary>
public sealed record Submitted(Candidate Candidate, IReadOnlyList<string>? Paths = null) : RunFact;
/// <summary>Asked, Answered and Red are for one candidate, named by its Commit: a fact for another is ignored.
/// A requirement put to an answerer (`gate:&lt;name&gt;`, `agent:&lt;id&gt;[:&lt;account&gt;]` or `holder`), to answer by Deadline; a holder's is the work
/// unit's Question, which the run waits on.</summary>
public sealed record Asked(string Requirement, string Answerer, DateTimeOffset? Deadline, string Commit = "", string? Question = null) : RunFact;
/// <summary>The answer to the open ask. Key is what it was given for: the candidate's tree for a gate, its change for the reader and the owner.
/// Tier is the model tier that ran, where a model read. Question names the holder's question it records, written before that question is taken.</summary>
public sealed record Answered(string Requirement, Outcome Outcome, string? Findings, string Key = "", string? Tier = null, string Commit = "", string? Question = null) : RunFact;
/// <summary>The run goes back to Build: what the requirement found, for the builder; Question, where a decision's yes sent it. Moved: a gate red on a
/// candidate whose own `daoris.json` declares that gate otherwise, which runs as the line declares it all the same. The requirement `stopped` is the owner's stop of the run.</summary>
public sealed record Red(string Requirement, string Findings, string Commit = "", string? Question = null, bool Moved = false) : RunFact;
/// <summary>Why code could not act at a step; written once per reason, so its time is when the wait began.</summary>
public sealed record Blocked(Step Step, string On, string Why, IReadOnlyList<string> Paths) : RunFact;
/// <summary>The first line commit seen with the candidate on the line; written once. Before is the line's tip before it landed (the one its merge was proved
/// on, or the one the route was last asked at), what the landing's own work is read from; null where the candidate was found landed with nothing asked.</summary>
public sealed record Landed(string Witness, string? Before = null) : RunFact;
public sealed record Returned : RunFact;
/// <summary>Question, where a decision's no stopped it. Said is the reason in the catalogue's words, for the line's story, where Delivery stopped it itself; Reason stays the English an agent reads.</summary>
public sealed record Stopped(string Reason, string? Question = null, Daoris.Kernel.Rows.Words? Said = null) : RunFact;
/// <summary>A landing conflict the rebases did not settle, or a route's landing abandoned (Abandoned: the route's words), put to a role (the line's
/// supervisor, else the owner) as the work unit's Question: the run waits on its answer, with what it was asked about.</summary>
public sealed record Deciding(string Role, string Question, string Commit, string Line, string Tip, IReadOnlyList<string> Paths, string? Abandoned = null) : RunFact;

/// <summary>The candidate put to the declared route: an <c>Ask</c> (perform, or what was done) under the key `&lt;run&gt;/&lt;commit&gt;`. A perform is
/// written as intended, with no request, before it is sent, then with the bus request that carries it, whose end wakes the run. Tip is the line's tip it was
/// asked at, without the candidate.</summary>
public sealed record Routed(string Route, string Commit, string Ask, string? Request = null, string? Tip = null) : RunFact;

/// <summary>What a candidate must pass: a check of the content (a declared gate) or a review of the change (the reader, or a role or the owner the policy asks), which
/// the owner sets where the requirement is made, so no code tells one by its name.</summary>
public sealed record Need(string Name, bool Review = false)
{
    public static implicit operator Need(string name) => new(name);
}

/// <summary>An answer as the fold keeps it, with who gave it and when.</summary>
internal sealed record Response(string Requirement, string Answerer, Outcome Outcome, string? Findings, string Key, string? Tier, DateTimeOffset At);

/// <summary>A run as its facts leave it. Kept holds each requirement's last pass across candidates (it counts only where its key still
/// fits); History holds the answers given for the candidate now.</summary>
internal sealed record RunState(
    Taken Taken, DateTimeOffset TakenAt, Candidate? Candidate, DateTimeOffset CandidateAt, IReadOnlyList<string> Paths,
    IReadOnlyDictionary<string, Response> Kept, IReadOnlyList<Response> History, Asked? Open, DateTimeOffset OpenAt, Red? Red, DateTimeOffset RedAt,
    Landed? Landed, DateTimeOffset LandedAt, bool Freed, DateTimeOffset FreedAt, Stopped? Stopped, DateTimeOffset StoppedAt,
    Blocked? Block, DateTimeOffset BlockedAt, int Conflicts = 0, bool Conflicted = false, int Attempts = 0, DateTimeOffset? FirstSubmittedAt = null,
    Deciding? Deciding = null, IReadOnlyList<string>? Asks = null, Routed? Routing = null)
{
    // Attempts counts the candidates submitted (the run's card says which one it is on) and FirstSubmittedAt is when the first came: where the run's card stands in the line's story.
    // Conflicts is the landing conflicts in a row: each attempt (a submitted candidate) that ended in a conflict adds one, an attempt that
    // ended any other way starts the count again. Conflicted says whether the candidate now judged has conflicted. Deciding is the conflict's open
    // question; Asks every holder question the run asked, in order.

    /// <summary>What a requirement's answer is given for: the content for a check, the change for a review.</summary>
    public static string KeyOf(Need need, Candidate candidate) => need.Review ? candidate.Change : candidate.Tree;

    public bool Passes(Need need) =>
        Candidate is not null && Kept.TryGetValue(need.Name, out var reply) && reply.Key == KeyOf(need, Candidate);

    /// <summary>The holder questions the run waits on no more: one a fact recorded the answer of, one a new candidate superseded, every one once the
    /// run has ended. The run takes each (its receipt), which withdraws one still unanswered, so none is left open.</summary>
    public IEnumerable<string> Owed =>
        (Asks ?? []).Where(q => Stopped is not null || Landed is not null || q != Open?.Question && q != Deciding?.Question);

    public static RunState Of(IEnumerable<(DateTimeOffset At, RunFact Fact)> facts)
    {
        RunState? state = null;
        foreach (var (at, fact) in facts)
        {
            if (fact is Taken taken)
            {
                state = new RunState(taken, at, null, at, [], new Dictionary<string, Response>(), [], null, at, null, at, null, at, false, at, null, at, null, at);
                continue;
            }
            if (state is null) continue;
            if (fact is not (Blocked or Daoris.Delivery.Deciding)) state = state with { Block = null };
            if (((fact as Asked)?.Question ?? (fact as Daoris.Delivery.Deciding)?.Question) is { } asked && !(state.Asks ?? []).Contains(asked))
                state = state with { Asks = [.. state.Asks ?? [], asked] };
            state = fact switch
            {
                Submitted s => state with { Attempts = state.Attempts + 1, FirstSubmittedAt = state.FirstSubmittedAt ?? at, Candidate = s.Candidate, CandidateAt = at, Paths = s.Paths ?? [], History = [], Open = null, Red = null, Conflicts = state.Conflicted ? state.Conflicts : 0, Conflicted = false, Deciding = null, Routing = null },
                Routed r when r.Commit == state.Candidate?.Commit => state with { Routing = r },
                Daoris.Delivery.Deciding d when d.Commit == state.Candidate?.Commit => state with { Deciding = d },
                Asked a when a.Commit == state.Candidate?.Commit => state with { Open = a, OpenAt = at },
                Answered a => Answer(state, a, at),
                Red r when r.Commit == state.Candidate?.Commit => state with { Red = r, RedAt = at, Conflicts = r.Requirement == "conflict" ? state.Conflicts + 1 : state.Conflicts, Conflicted = r.Requirement == "conflict", Deciding = null, Open = null },   // what it still asked is owed: withdrawn
                Blocked b => state with { Block = b, BlockedAt = at },
                Landed l => state with { Landed = l, LandedAt = at },
                Returned => state with { Freed = true, FreedAt = at },
                Stopped s => state with { Stopped = s, StoppedAt = at, Deciding = null },
                _ => state,
            };
        }
        return state ?? throw new InvalidOperationException("a run's log starts with the copy it took");
    }

    static RunState Answer(RunState state, Answered a, DateTimeOffset at)
    {
        var current = a.Commit == state.Candidate?.Commit;
        if (!current && a.Outcome != Outcome.Pass) return state;   // a pass still counts where its key fits; nothing else counts for another candidate
        var reply = new Response(a.Requirement, state.Open?.Answerer ?? "", a.Outcome, a.Findings, a.Key, a.Tier, at);
        var kept = a.Outcome == Outcome.Pass ? new Dictionary<string, Response>(state.Kept) { [a.Requirement] = reply } : state.Kept;
        return state with { History = current ? [.. state.History, reply] : state.History, Kept = kept, Open = current ? null : state.Open };
    }
}
