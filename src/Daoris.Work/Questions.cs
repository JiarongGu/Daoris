using System.Security.Cryptography;
using System.Text;
using Daoris.Kernel;

namespace Daoris.Work;

/// <summary>Held: `role` (a holder was cast), `vacant` (nobody is; the casting may fill the role until `Until`, then it is the exit), `owner`
/// (the question was theirs) or `exit` (nobody could answer: the notice, whole, is the state). `holder` binds the session started for a role's
/// question; `taken` is its asker's receipt for the answer; `casting.unreadable` and `casting.restored` say the cast's state once. Request is the
/// bus request open to the holder it stands at; Timer is the question's deadline on the bus.</summary>
sealed record QuestionFact(string Type, string Id, string? Key = null, Question? Asked = null, string? Held = null, Holder? Holder = null,
    IReadOnlyList<string>? Tried = null, Outcome? Outcome = null, string? Words = null, string? By = null, string? Tier = null, DateTimeOffset? Until = null,
    string? Request = null, string? Timer = null);

sealed record QuestionState(string Id, string Key, Question Asked, string Held, Holder? Holder, IReadOnlyList<string> Tried, QuestionAnswer? Answer,
    long Version, DateTimeOffset Since, string? Session, DateTimeOffset? VacantUntil = null, string? Request = null, string? Timer = null, bool Taken = false);

/// <summary>Questions as one fact log under the home, each fact enveloped for the bus; every state is a fold. A question is told to its party once:
/// asking again for the same (asker, role, place, subject) returns the same question while it waits, and once answered until its asker takes the
/// answer (`taken`, the receipt), so a restart never repeats a notice and an answer that came while nobody awaited it is read by the next ask. The holder
/// a role's question stands at is sent a bus request for its turn (the casting's `turnMinutes`, 30 unless it says, never past the question's deadline); the question's
/// deadline and a vacancy's are timers on the bus.</summary>
sealed class Questions
{
    static readonly TimeSpan Wait = TimeSpan.FromSeconds(30);
    public const string DeadlineKind = "question.deadline@1", VacancyKind = "question.vacancy@1";

    readonly FileStore locks;
    readonly FactLog<QuestionFact> log;
    readonly IClock clock;
    readonly IActors actors;
    readonly Bus bus;
    readonly Actor self;

    public Questions(string home, IClock clock, IActors actors, Bus bus, Actor self)
    {
        this.actors = actors;
        this.bus = bus;
        this.self = self;
        locks = new FileStore(home);
        log = new FactLog<QuestionFact>(home, "questions", clock);
        bus.Attach("work", log);
        Casting = new Casting(home);
        this.clock = clock;
    }

    public Casting Casting { get; }

    /// <summary>A vacancy past its deadline is the final exit: read from the clock, so it holds across a restart with no write.</summary>
    public IReadOnlyList<QuestionState> States() =>
        [.. Fold().Select(q => q.Held == "vacant" && q.VacantUntil <= clock.Now ? q with { Held = "exit", Version = q.Version | ExitVersion } : q)];

    /// <summary>Marks the version of a row that became the exit by the clock alone, so it differs from every version a fact gives.</summary>
    const long ExitVersion = 1L << 40;

    List<QuestionState> Fold()
    {
        var states = new List<QuestionState>();
        foreach (var (seq, at, f) in log.Read())
        {
            var i = states.FindIndex(q => q.Id == f.Id);
            if (f.Type == "asked" && i < 0)
                states.Add(new QuestionState(f.Id, f.Key!, f.Asked!, f.Held!, f.Holder, f.Tried ?? [], null, seq, at, null, f.Until, f.Request, f.Timer));
            else if (f.Type == "answered" && i >= 0 && states[i].Answer is null)
                states[i] = states[i] with { Answer = new QuestionAnswer(new QuestionId(f.Id), f.Outcome!.Value, f.Words!, f.By!, f.Tier!), Version = seq };
            else if (f.Type == "taken" && i >= 0 && states[i].Answer is not null)
                states[i] = states[i] with { Taken = true };
            else if (f.Type == "holder" && i >= 0 && states[i].Answer is null)
                states[i] = states[i] with { Session = f.By, Version = seq };
            else if (f.Type == "moved" && i >= 0 && states[i].Answer is null)
                states[i] = states[i] with { Held = f.Held!, Holder = f.Holder, Tried = f.Tried ?? [], Session = null, Version = seq, VacantUntil = f.Until, Request = f.Request };
        }
        return states;
    }

    void Append(QuestionFact fact, Actor by) => log.Append(fact, new Envelope($"question.{fact.Type}@1", fact.Id, by.Id));

    /// <summary>The cast, read once; a table that cannot be read is said once, and said again only after it was read well.</summary>
    CastTable Cast()
    {
        var table = Casting.Read();
        var said = log.Fold(false, (s, f) => f.Type switch { "casting.unreadable" => true, "casting.restored" => false, _ => s });
        if (!table.Readable && !said) Append(new QuestionFact("casting.unreadable", "casting"), self);
        else if (table.Readable && said) Append(new QuestionFact("casting.restored", "casting"), self);
        return table;
    }

    public (Holder? Holder, IReadOnlyList<string> Tried) Walk(string role, string place) => Cast().Walk(role, Casting.Normalize(place));

    /// <summary>Asked as the asker's own minted actor, which the question records; Work never stands in for an asker.</summary>
    public async Task<QuestionId> AskAsync(Question question, Actor by, CancellationToken ct)
    {
        question.Check();
        var asker = actors.Get(by.Id) ?? throw WorkWords.Refuse($"{by.Id} is not an actor of this home", WorkWords.RefusedActor);
        var place = Casting.Normalize(question.Place);
        using var _ = await locks.LockAsync("questions", Wait, ct);
        var key = Key(question, place);
        if (States().LastOrDefault(q => q.Key == key) is { } latest && (latest.Answer is null || !latest.Taken)) return new QuestionId(latest.Id);

        var id = "n-" + Guid.NewGuid().ToString("N")[..8];
        question = question with { Place = place, AskerActor = asker.Id };
        var timer = bus.Set(DeadlineKind, id, question.Deadline, self);
        if (question.ToOwner) Append(new QuestionFact("asked", id, key, question, "owner", Timer: timer), asker);
        else
        {
            var table = Cast();
            var (holder, tried) = table.Walk(question.Role!, place);
            var (request, until) = Next(table, question, id, holder, null, asker);
            Append(new QuestionFact("asked", id, key, question, holder is null ? "vacant" : "role", holder, tried, Until: until, Request: request, Timer: timer), asker);
        }
        return new QuestionId(id);
    }

    /// <summary>What the question does at the holder it now stands at: a request to it for its turn, or, vacant, the vacancy's deadline, set once when
    /// it first becomes vacant (the casting's `vacancyHours` from now, or the question's own deadline when that comes first).</summary>
    (string? Request, DateTimeOffset? Until) Next(CastTable table, Question asked, string id, Holder? holder, DateTimeOffset? vacantUntil, Actor by)
    {
        if (holder is not null)
        {
            var turn = clock.Now + TimeSpan.FromMinutes(table.TurnMinutes);
            return (bus.Open(new Request($"role:{holder.Role}@{holder.Place}", turn < asked.Deadline ? turn : asked.Deadline, id), by), vacantUntil);
        }
        if (vacantUntil is { } kept) return (null, kept);
        var end = clock.Now + TimeSpan.FromHours(table.VacancyHours);
        var until = asked.Deadline < end ? asked.Deadline : end;
        bus.Set(VacancyKind, id, until, self);
        return (null, until);
    }

    /// <summary>The open question, still standing at the holder the caller started for: else it is answered, or has moved on and the caller's
    /// attempt is stale.</summary>
    QuestionState Standing(QuestionId id, Holder holder)
    {
        var q = States().FirstOrDefault(s => s.Id == id.Value) ?? throw WorkWords.Refuse($"no question {id.Value}", WorkWords.RefusedQuestion);
        if (q.Answer is not null) throw WorkWords.Refuse($"{id.Value} is answered", WorkWords.RefusedAnswered);
        if (q.Held != "role" || q.Holder != holder) throw WorkWords.Refuse($"{id.Value} no longer stands at this holder", WorkWords.RefusedMoved);
        return q;
    }

    /// <summary>Written when a holder session is started for a role's question: the one session that may answer it. Refused when the question
    /// no longer stands at that holder.</summary>
    public async Task BindHolderAsync(QuestionId id, string session, Holder holder, CancellationToken ct)
    {
        using var _ = await locks.LockAsync("questions", Wait, ct);
        Standing(id, holder);
        Append(new QuestionFact("holder", id.Value, By: session), self);
    }

    /// <summary>The holder of a role's question could not answer (it could not start, ran out of time or was refused): its request ends, and the
    /// question goes to the next up the line, or waits vacant until its exit when there is none. Why is kept in what was tried. Refused when the
    /// question was answered or no longer stands at the holder that failed.</summary>
    public async Task MoveUpAsync(QuestionId id, Holder failed, string why, CancellationToken ct)
    {
        using var _ = await locks.LockAsync("questions", Wait, ct);
        var q = Standing(id, failed);
        var table = Cast();
        var (next, tried) = table.Above(failed, Casting.Normalize(q.Asked.Place));
        var (request, until) = Next(table, q.Asked, q.Id, next, q.VacantUntil, self);
        Append(new QuestionFact("moved", q.Id, Held: next is null ? "vacant" : "role", Holder: next, Tried: [.. q.Tried, $"{failed.Role} at {failed.Place}: {why}", .. tried], Until: until, Request: request), self);
        if (q.Request is { } ended) bus.End(ended, Outcome.Refused, why, self);
    }

    /// <summary>A vacant role is looked for again when the casting changes: a holder cast since takes the question (the walk up its line again).
    /// True when something changed.</summary>
    public async Task<bool> RevisitAsync(CancellationToken ct)
    {
        if (!Fold().Any(q => q.Answer is null && q.Held == "vacant")) return false;
        using var _ = await locks.LockAsync("questions", Wait, ct);
        var table = Cast();
        var changed = false;
        foreach (var q in Fold().Where(q => q.Answer is null && q.Held == "vacant" && q.VacantUntil > clock.Now))
        {
            var (holder, _) = table.Walk(q.Asked.Role!, Casting.Normalize(q.Asked.Place));
            if (holder is null || q.Tried.Any(t => t.StartsWith($"{holder.Role} at {holder.Place}:", StringComparison.Ordinal))) continue;   // a holder that failed is not the one it moves to
            var (request, until) = Next(table, q.Asked, q.Id, holder, q.VacantUntil, self);   // the first vacancy keeps its deadline
            Append(new QuestionFact("moved", q.Id, Held: "role", Holder: holder, Tried: q.Tried, Until: until, Request: request), self);
            changed = true;
        }
        return changed;
    }

    /// <summary>What the bus tells this unit about a question: its deadline answers it `TimedOut`; a holder's request the bus ended `TimedOut` before
    /// the question's deadline moves it up its line.</summary>
    public async Task ChainAsync(Pointer told, CancellationToken ct)
    {
        if (States().FirstOrDefault(s => s.Id == told.Subject) is not { Answer: null } q) return;
        try
        {
            if (told.Kind == DeadlineKind) await ExpireAsync(q.Id, ct);
            else if (q is { Held: "role", Request: { } r } && bus.Request(r)?.End?.Outcome == Outcome.TimedOut && q.Asked.Deadline > clock.Now)
                await MoveUpAsync(new QuestionId(q.Id), q.Holder!, "no answer came within its turn", ct);
        }
        catch (WorkRefusedException) { }   // answered, or moved on, meanwhile
    }

    /// <summary>The asker's receipt, written by its own actor once it has acted on the answer: the next ask with the question's key is a new question.
    /// True when this wrote it; false when the question has no answer yet or its answer was taken.</summary>
    public async Task<bool> TakeAsync(QuestionId id, Actor by, CancellationToken ct)
    {
        var taker = actors.Get(by.Id) ?? throw WorkWords.Refuse($"{by.Id} is not an actor of this home", WorkWords.RefusedActor);
        using var _ = await locks.LockAsync("questions", Wait, ct);
        if (States().FirstOrDefault(s => s.Id == id.Value) is not { Answer: not null, Taken: false } q) return false;
        Append(new QuestionFact("taken", q.Id), taker);
        return true;
    }

    /// <summary>The session started for a question, if any: the one that may answer it.</summary>
    public string? BoundSession(QuestionId id) => States().FirstOrDefault(s => s.Id == id.Value)?.Session;

    public async Task AnswerAsync(QuestionId id, Outcome outcome, string words, Actor by, string? tier, CancellationToken ct)
    {
        using var _ = await locks.LockAsync("questions", Wait, ct);
        var q = States().FirstOrDefault(s => s.Id == id.Value) ?? throw WorkWords.Refuse($"no question {id.Value}", WorkWords.RefusedQuestion);
        if (q.Answer is not null) throw WorkWords.Refuse($"{id.Value} is answered", WorkWords.RefusedAnswered);
        if (by.Kind != ActorKind.Owner)
        {
            if (q.Held != "role") throw WorkWords.Refuse("only the owner's channel answers this", WorkWords.RefusedOwnerOnly);
            // One predicate: an answer counts only from a family that is neither the asker's nor a maker's of the work judged.
            // An id this home never minted cannot be checked, so it refuses rather than passes.
            var excluded = new[] { q.Asked.AskerActor }.Concat(q.Asked.Makers ?? []).OfType<string>().Select(m => actors.Get(m) ?? throw WorkWords.Refuse($"{m} is not an actor of this home", WorkWords.RefusedOwnWork)).ToList();
            if (excluded.Any(m => actors.SameFamily(m, by)))
                throw WorkWords.Refuse("the asker, its makers and their family do not answer this question", WorkWords.RefusedOwnWork);
            if (q.Session != by.Id) throw WorkWords.Refuse("no holder was started as this actor for the question", WorkWords.RefusedUnbound);
        }
        Settle(q, outcome, words, by, by.Kind == ActorKind.Owner ? "owner" : tier ?? "unreported");
    }

    /// <summary>The answer, then the request it stood at ended with it and the deadline's timer cancelled: every wait on the question ends.</summary>
    void Settle(QuestionState q, Outcome outcome, string words, Actor by, string tier)
    {
        Append(new QuestionFact("answered", q.Id, Outcome: outcome, Words: words, By: by.Id, Tier: tier), by);
        if (q.Request is { } request) bus.End(request, outcome, words, by, tier);
        if (q.Timer is { } timer) bus.Cancel(timer, self);
    }

    /// <summary>A question whose deadline came unanswered is answered `TimedOut` by this unit.</summary>
    async Task ExpireAsync(string id, CancellationToken ct)
    {
        using var _ = await locks.LockAsync("questions", Wait, ct);
        if (States().FirstOrDefault(s => s.Id == id) is { Answer: null } q && q.Asked.Deadline <= clock.Now)
            Settle(q, Outcome.TimedOut, "no answer came by its deadline", self, "none");
    }

    /// <summary>The question's answer, read from its facts. The wait names the question's deadline timer and its `question.answered` fact, and ends
    /// at whichever comes first; at the deadline the question is answered `TimedOut`.</summary>
    public async Task<QuestionAnswer> AnsweredAsync(QuestionId id, CancellationToken ct)
    {
        while (true)
        {
            var q = States().FirstOrDefault(s => s.Id == id.Value) ?? throw WorkWords.Refuse($"no question {id.Value}", WorkWords.RefusedQuestion);
            if (q.Answer is { } answer) return answer;
            await bus.WaitAsync(new Wait(Timer: q.Timer, Fact: ("question.answered", q.Id)), ct);
            await ExpireAsync(q.Id, ct);
        }
    }

    static string Key(Question q, string place) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{q.Asker}\n{q.Role}\n{q.ToOwner}\n{place}\n{q.Subject}")))[..16];
}
