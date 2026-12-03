using System.Text.Json.Serialization;
using Daoris.Kernel;

namespace Daoris.Delivery;

/// <summary>One fact of a run's log. Nothing else about a run is stored: its state is the fold of these (the judge reads them).</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(Taken), "taken")]
[JsonDerivedType(typeof(Submitted), "submitted")]
[JsonDerivedType(typeof(Requested), "requested")]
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
/// <summary>A requirement put to a bus request for one candidate, named by its Commit: a fact for another is ignored. The request is a check (Delivery opens and ends it: a declared command or a
/// reading, its subject `&lt;repo&gt;/&lt;name&gt;@&lt;tree or change&gt;`) or a review (Work opens and ends it, its question behind). Its answerer, deadline, outcome, findings, tier and time are the request's
/// and its reply's; this fact is the one thing the run keeps, so the run waits on the request's end.</summary>
public sealed record Requested(string Requirement, string Request, string Commit) : RunFact;
/// <summary>The run goes back to Build: what the requirement found, for the builder; Question, where a decision's yes sent it (the request that carried it). Moved: a check red on a
/// candidate whose own `daoris.json` declares that check otherwise, which runs as the line declares it all the same. The requirement `stopped` is the owner's stop of the run.</summary>
public sealed record Red(string Requirement, string Findings, string Commit = "", string? Question = null, bool Moved = false) : RunFact;
/// <summary>Why code could not act at a step; written once per reason, so its time is when the wait began.</summary>
public sealed record Blocked(Step Step, string On, string Why, IReadOnlyList<string> Paths) : RunFact;
/// <summary>The first line commit seen with the candidate on the line; written once. Before is the line's tip before it landed (the one its merge was proved
/// on, or the one the route was last asked at), what the landing's own work is read from; null where the candidate was found landed with nothing asked.</summary>
public sealed record Landed(string Witness, string? Before = null) : RunFact;
public sealed record Returned : RunFact;
/// <summary>Question, where a decision's no stopped it (the request that carried it). Said is the reason in the catalogue's words, for the line's story, where Delivery stopped it itself; Reason stays the English an agent reads.</summary>
public sealed record Stopped(string Reason, string? Question = null, Daoris.Kernel.Rows.Words? Said = null) : RunFact;
/// <summary>A landing conflict the rebases did not settle, or a route's landing abandoned (Abandoned: the route's words), put to a role (the line's
/// supervisor, else the owner) as a review: Question is the bus request Work opened for it, which the run waits on, with what it was asked about.</summary>
public sealed record Deciding(string Role, string Question, string Commit, string Line, string Tip, IReadOnlyList<string> Paths, string? Abandoned = null) : RunFact;

/// <summary>The candidate put to the declared route: an <c>Ask</c> (perform, or what was done) under the key `&lt;run&gt;/&lt;commit&gt;`. A perform is
/// written as intended, with no request, before it is sent, then with the bus request that carries it, whose end wakes the run. Tip is the line's tip it was
/// asked at, without the candidate.</summary>
public sealed record Routed(string Route, string Commit, string Ask, string? Request = null, string? Tip = null) : RunFact;

/// <summary>What a candidate must pass: a check of the content (a declared check) or a review of the change (the reader, or a role or the owner the policy asks), which
/// the owner sets where the requirement is made, so no code tells one by its name.</summary>
public sealed record Need(string Name, bool Review = false);

/// <summary>A request the run named that is still open for the candidate now.</summary>
internal sealed record Pending(string Requirement, RequestState State)
{
    public string Request => State.Id;
    public DateTimeOffset Deadline => State.Asked.Deadline;
    /// <summary>A check Delivery runs, else a review Work holds.</summary>
    public bool Check => State.Asked.Kind == Delivery.CheckKind;
    /// <summary>Who is asked: `check:&lt;name&gt;` or `role:&lt;role&gt;` for a check, `holder` for a review.</summary>
    public string Who => Check ? State.Asked.Answerer : "holder";
}

/// <summary>A request the run named that has ended with an answer, as the bus holds it (a withdrawn one is never one). A check is bound to what it judged by its subject (the tree, or the change, after the `@`);
/// a review by the candidate it was asked about.</summary>
internal sealed record Given(string Requirement, RequestState State, string Commit, Candidate? Of)
{
    Reply End => State.End!;
    public bool Check => State.Asked.Kind == Delivery.CheckKind;
    public Outcome Outcome => End.Outcome;
    public string? Findings => End.Words.Length == 0 ? null : End.Words;
    public string? Tier => End.Tier;
    public DateTimeOffset At => End.At;
    public string Answerer => State.Asked.Answerer;
    /// <summary>What a check was given for: the tree or the change its subject names.</summary>
    public string Key => State.Asked.Subject[(State.Asked.Subject.LastIndexOf('@') + 1)..];
    public string Who => Check ? Answerer : "holder";

    /// <summary>Whether it was given for what the candidate now is, as the requirement is judged (the content for a check, the change for a review).</summary>
    public bool Fits(Need need, Candidate now) => Check ? Key == RunState.KeyOf(need, now) : Of is { } then && RunState.KeyOf(need, then) == RunState.KeyOf(need, now);
}

/// <summary>A run as its facts and the requests they name leave it. Kept holds each requirement's last pass across candidates (it counts only where it still
/// fits); History holds the answers given for the candidate now; Open the request still open for it.</summary>
internal sealed record RunState(
    Taken Taken, DateTimeOffset TakenAt, Candidate? Candidate, DateTimeOffset CandidateAt, IReadOnlyList<string> Paths,
    IReadOnlyDictionary<string, Given> Kept, IReadOnlyList<Given> History, Pending? Open, DateTimeOffset OpenAt, Red? Red, DateTimeOffset RedAt,
    Landed? Landed, DateTimeOffset LandedAt, bool Freed, DateTimeOffset FreedAt, Stopped? Stopped, DateTimeOffset StoppedAt,
    Blocked? Block, DateTimeOffset BlockedAt, int Conflicts = 0, bool Conflicted = false, int Attempts = 0, DateTimeOffset? FirstSubmittedAt = null,
    Deciding? Deciding = null, Routed? Routing = null, IReadOnlyList<string>? Stale = null)
{
    // Attempts counts the candidates submitted (the run's card says which one it is on) and FirstSubmittedAt is when the first came: where the run's card stands in the line's story.
    // Conflicts is the landing conflicts in a row: each attempt (a submitted candidate) that ended in a conflict adds one, an attempt that
    // ended any other way starts the count again. Conflicted says whether the candidate now judged has conflicted. Deciding is the conflict's open
    // question. Stale holds the requests still open that the run no longer waits on (a superseded candidate's, a run's that ended): the run ends them as withdrawn.

    /// <summary>What a requirement's answer is given for: the content for a check, the change for a review.</summary>
    public static string KeyOf(Need need, Candidate candidate) => need.Review ? candidate.Change : candidate.Tree;

    public bool Passes(Need need) =>
        Candidate is not null && Kept.TryGetValue(need.Name, out var reply) && reply.Fits(need, Candidate);

    /// <summary>The answer of a review, or a red of a check, for the candidate now that the run has not yet acted on: the run writes the red, or stops. Null once it has.</summary>
    public Given? Said => Red is null && Stopped is null ? History.LastOrDefault(h => h.Outcome == Outcome.Red || !h.Check && h.Outcome != Outcome.Pass) : null;

    public static RunState Of(IEnumerable<(DateTimeOffset At, RunFact Fact)> facts, Func<string, RequestState?> request)
    {
        RunState? state = null;
        var asked = new List<(Requested Fact, DateTimeOffset At)>();
        var candidates = new Dictionary<string, Candidate>();
        var live = new HashSet<string>();   // the requests that still count as open for the candidate now
        var deciding = new List<string>();
        foreach (var (at, fact) in facts)
        {
            if (fact is Taken taken)
            {
                state = new RunState(taken, at, null, at, [], new Dictionary<string, Given>(), [], null, at, null, at, null, at, false, at, null, at, null, at);
                (asked, candidates, live, deciding) = ([], [], [], []);
                continue;
            }
            if (state is null) continue;
            if (fact is not (Blocked or Daoris.Delivery.Deciding)) state = state with { Block = null };
            var current = state.Candidate?.Commit;
            switch (fact)
            {
                case Submitted s: candidates[s.Candidate.Commit] = s.Candidate; live.Clear(); break;
                case Requested r: asked.Add((r, at)); if (r.Commit == current) live.Add(r.Request); break;
                case Red r when r.Commit == current: live.Clear(); break;
                case Daoris.Delivery.Deciding d: deciding.Add(d.Question); break;
            }
            state = fact switch
            {
                Submitted s => state with { Attempts = state.Attempts + 1, FirstSubmittedAt = state.FirstSubmittedAt ?? at, Candidate = s.Candidate, CandidateAt = at, Paths = s.Paths ?? [], Red = null, Conflicts = state.Conflicted ? state.Conflicts : 0, Conflicted = false, Deciding = null, Routing = null },
                Routed r when r.Commit == current => state with { Routing = r },
                Daoris.Delivery.Deciding d when d.Commit == current => state with { Deciding = d },
                Red r when r.Commit == current => state with { Red = r, RedAt = at, Conflicts = r.Requirement == "conflict" ? state.Conflicts + 1 : state.Conflicts, Conflicted = r.Requirement == "conflict", Deciding = null },   // what it still asked is withdrawn
                Blocked b => state with { Block = b, BlockedAt = at },
                Landed l => state with { Landed = l, LandedAt = at },
                Returned => state with { Freed = true, FreedAt = at },
                Stopped s => state with { Stopped = s, StoppedAt = at, Deciding = null },
                _ => state,
            };
        }
        return Requests(state ?? throw new InvalidOperationException("a run's log starts with the copy it took"), asked, candidates, live, deciding, request);
    }

    /// <summary>What the requests the facts name came to: each is open, answered or withdrawn, as the bus holds it.</summary>
    static RunState Requests(RunState state, List<(Requested Fact, DateTimeOffset At)> asked, Dictionary<string, Candidate> candidates, HashSet<string> live, List<string> deciding, Func<string, RequestState?> request)
    {
        var active = state.Stopped is null && state.Landed is null;
        var (kept, history, stale) = (new Dictionary<string, Given>(), new List<Given>(), new List<string>());
        Pending? open = null;
        var openAt = state.OpenAt;
        foreach (var (fact, at) in asked)
        {
            if (request(fact.Request) is not { } held) continue;
            if (held.End is null)
            {
                if (active && live.Contains(fact.Request) && fact.Commit == state.Candidate?.Commit) (open, openAt) = (new Pending(fact.Requirement, held), at);
                else stale.Add(fact.Request);
                continue;
            }
            if (held.End.Evidence == Delivery.Withdrawn) continue;
            var current = fact.Commit == state.Candidate?.Commit;
            if (!current && held.End.Outcome != Outcome.Pass) continue;   // a pass still counts where its key fits; nothing else counts for another candidate
            var given = new Given(fact.Requirement, held, fact.Commit, candidates.GetValueOrDefault(fact.Commit));
            if (current) history.Add(given);
            if (held.End.Outcome == Outcome.Pass) kept[fact.Requirement] = given;
        }
        foreach (var question in deciding.Where(q => request(q) is { End: null } && (!active || state.Deciding?.Question != q))) stale.Add(question);
        return state with { Kept = kept, History = history, Open = open, OpenAt = openAt, Stale = stale };
    }
}
