using System.Text.Json.Serialization;
using Daoris.Kernel;

namespace Daoris.Delivery;

/// <summary>One fact of a session's landing log (`landings/<session>.jsonl`, from its first commit). Nothing else about the landing is stored: its state is the fold of these (the judge reads them).</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(Land), "land")]
[JsonDerivedType(typeof(Submitted), "submitted")]
[JsonDerivedType(typeof(Requested), "requested")]
[JsonDerivedType(typeof(Red), "red")]
[JsonDerivedType(typeof(Blocked), "blocked")]
[JsonDerivedType(typeof(Landed), "landed")]
[JsonDerivedType(typeof(Stopped), "stopped")]
[JsonDerivedType(typeof(Deciding), "deciding")]
[JsonDerivedType(typeof(Routed), "routed")]
public abstract record LandingFact;

/// <summary>What the act is for, written at the session's first candidate: the repository and the line it lands on (the declared one then). The session's id is the log's name, the branch and the copy's holder.</summary>
public sealed record Land(string Repo, string Line) : LandingFact;
/// <summary>Paths are the files the candidate changes against the line (what the owner's condition reads).</summary>
public sealed record Submitted(Candidate Candidate, IReadOnlyList<string>? Paths = null) : LandingFact;
/// <summary>A requirement put to a bus request for one candidate, named by its Commit: a check (Delivery opens and ends it, its subject `&lt;repo&gt;/&lt;name&gt;@&lt;tree or change&gt;`) or a review (Work opens
/// and ends it). Its answerer, deadline, outcome, findings, tier and time are the request's and its reply's; this is all the landing keeps of it.</summary>
public sealed record Requested(string Requirement, string Request, string Commit) : LandingFact;
/// <summary>The act ends for this candidate, and the session is told: what the requirement found; Question, where a decision's yes sent it (the request that carried it). Moved: a check red on a
/// candidate whose own `daoris.json` declares that check otherwise, which landings as the line declares it all the same. The requirement `stopped` is the owner's stop of the landing.</summary>
public sealed record Red(string Requirement, string Findings, string Commit = "", string? Question = null, bool Moved = false, bool Review = false) : LandingFact;
/// <summary>Why code could not act at a step; written once per reason, so its time is when the wait began.</summary>
public sealed record Blocked(Step Step, string On, string Why, IReadOnlyList<string> Paths) : LandingFact;
/// <summary>The first line commit seen with the candidate on the line; written once. Before is the line's tip before it landed (the one its merge was proved
/// on, or the one the route was last asked at), what the landing's own work is read from; null where the candidate was found landed with nothing asked.</summary>
public sealed record Landed(string Witness, string? Before = null) : LandingFact;
/// <summary>Question, where a decision's no stopped it (the request that carried it). Said is the reason in the catalogue's words, for the line's story, where Delivery stopped it itself; Reason stays the English an agent reads.</summary>
public sealed record Stopped(string Reason, string? Question = null, Daoris.Kernel.Rows.Words? Said = null) : LandingFact;
/// <summary>A landing conflict the rebases did not settle, or a route's landing abandoned (Abandoned: the route's words), put to a role (the line's
/// supervisor, else the owner) as a review: Question is the bus request Work opened for it, which the landing waits on, with what it was asked about.</summary>
public sealed record Deciding(string Role, string Question, string Commit, string Line, string Tip, IReadOnlyList<string> Paths, string? Abandoned = null) : LandingFact;

/// <summary>The candidate put to the declared route: an <c>Ask</c> (perform, or what was done) under the key `&lt;landing&gt;/&lt;commit&gt;`. A perform is
/// written as intended, with no request, before it is sent, then with the bus request that carries it, whose end wakes the landing. Tip is the line's tip it was
/// asked at, without the candidate.</summary>
public sealed record Routed(string Route, string Commit, string Ask, string? Request = null, string? Tip = null) : LandingFact;

/// <summary>What a candidate must pass: a check of the content (a declared check) or a review of the change (the reader, or a role or the owner the policy asks), which
/// the owner sets where the requirement is made, so no code tells one by its name.</summary>
public sealed record Need(string Name, bool Review = false);

/// <summary>A request the landing named, as the bus holds it: still open for the candidate now, or ended with an answer (a withdrawn one is never one). A check is bound to what it judged by its subject (the
/// tree, or the change, after the `@`); a review by the candidate it was asked about. Who is `check:&lt;name&gt;` or `role:&lt;role&gt;` for a check, `holder` for a review.</summary>
internal sealed record Given(string Requirement, RequestState State, string Commit, Candidate? Of)
{
    Reply End => State.End!;
    public string Request => State.Id;
    public DateTimeOffset Deadline => State.Asked.Deadline;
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
    public bool Fits(Need need, Candidate now) => Check ? Key == LandingState.KeyOf(need, now) : Of is { } then && LandingState.KeyOf(need, then) == LandingState.KeyOf(need, now);
}

/// <summary>A landing as its facts and the requests they name leave it. Kept holds each requirement's last pass across candidates (it counts only where it still
/// fits); History holds the answers given for the candidate now; Open the request still open for it.</summary>
internal sealed record LandingState(
    Land Land, DateTimeOffset LandAt, Candidate? Candidate, DateTimeOffset CandidateAt, IReadOnlyList<string> Paths,
    IReadOnlyDictionary<string, Given> Kept, IReadOnlyList<Given> History, Given? Open, DateTimeOffset OpenAt, Red? Red, DateTimeOffset RedAt,
    Landed? Landed, DateTimeOffset LandedAt, Stopped? Stopped, DateTimeOffset StoppedAt,
    Blocked? Block, DateTimeOffset BlockedAt, int Conflicts = 0, bool Conflicted = false, int Attempts = 0, DateTimeOffset? FirstSubmittedAt = null,
    Deciding? Deciding = null, Routed? Routing = null, IReadOnlyList<string>? Stale = null)
{
    // Attempts counts the candidates submitted and FirstSubmittedAt is when the first came. Conflicts is the landing conflicts in a row (an attempt that ended any other way starts the count again);
    // Conflicted says whether the candidate now judged has conflicted. Stale holds the requests still open that the landing no longer waits on: the landing ends them as withdrawn.

    /// <summary>What a requirement's answer is given for: the content for a check, the change for a review.</summary>
    public static string KeyOf(Need need, Candidate candidate) => need.Review ? candidate.Change : candidate.Tree;

    public bool Passes(Need need) =>
        Candidate is not null && Kept.TryGetValue(need.Name, out var reply) && reply.Fits(need, Candidate);

    /// <summary>A review's answer or a check's red for the candidate now that the landing has not yet acted on (it writes the red, or stops); null once it has.</summary>
    public Given? Said => Red is null && Stopped is null ? History.LastOrDefault(h => h.Outcome == Outcome.Red || !h.Check && h.Outcome != Outcome.Pass) : null;

    public static LandingState Of(IEnumerable<(DateTimeOffset At, LandingFact Fact)> facts, Func<string, RequestState?> request)
    {
        LandingState? state = null;
        var asked = new List<(Requested Fact, DateTimeOffset At)>();
        var candidates = new Dictionary<string, Candidate>();
        var live = new HashSet<string>();   // the requests that still count as open for the candidate now
        var deciding = new List<string>();
        foreach (var (at, fact) in facts)
        {
            if (fact is Land land && state is null)   // the first `Land` is the act; a second is ignored and never resets what the landing folded
            {
                state = new LandingState(land, at, null, at, [], new Dictionary<string, Given>(), [], null, at, null, at, null, at, null, at, null, at);
                (asked, candidates, live, deciding) = ([], [], [], []);
                continue;
            }
            if (state is null || fact is Land) continue;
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
                Stopped s => state with { Stopped = s, StoppedAt = at, Deciding = null },
                _ => state,
            };
        }
        return Requests(state ?? throw new InvalidOperationException("a landing's log starts with what it lands"), asked, candidates, live, deciding, request);
    }

    static LandingState Requests(LandingState state, List<(Requested Fact, DateTimeOffset At)> asked, Dictionary<string, Candidate> candidates, HashSet<string> live, List<string> deciding, Func<string, RequestState?> request)
    {
        var active = state.Stopped is null && state.Landed is null;
        var (kept, history, stale) = (new Dictionary<string, Given>(), new List<Given>(), new List<string>());
        Given? open = null;
        var openAt = state.OpenAt;
        foreach (var (fact, at) in asked)
        {
            if (request(fact.Request) is not { } held) continue;
            if (held.End is null)
            {
                if (active && live.Contains(fact.Request) && fact.Commit == state.Candidate?.Commit) (open, openAt) = (new Given(fact.Requirement, held, fact.Commit, null), at);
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
