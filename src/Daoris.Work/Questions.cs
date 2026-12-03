using System.Security.Cryptography;
using System.Text;
using Daoris.Kernel;

namespace Daoris.Work;

/// <summary>Held: `role` (a holder was cast), `vacant` (nobody is; the casting may fill the role until `Until`, then it is the exit), `owner`
/// (the question was theirs) or `exit` (nobody could answer: the notice, whole, is the state). `holder` binds the session started for a role's
/// question; `withdrawn` says its asker withdrew it unanswered; `casting.unreadable` and `casting.restored` say the cast's state once. `asked` is followed
/// by `opened`, which names what the bus opened for it, citing it: Request is the bus request open to the holder it stands at; Review is the one its asker
/// waits on, its term the question's deadline.</summary>
sealed record QuestionFact(string Type, string Id, string? Key = null, Question? Asked = null, string? Held = null, Seat? Holder = null,
    IReadOnlyList<Tried>? Tried = null, Outcome? Outcome = null, string? Words = null, string? By = null, string? Tier = null, DateTimeOffset? Until = null,
    string? Request = null, string? Reason = null, string? Review = null);

/// <summary>Last is the sequence of the question's latest fact, which the next one cites; Requests are those the bus opened for it, in order; VacantFrom is when it
/// first became vacant, which its vacancy is counted from.</summary>
sealed record QuestionState(string Id, string Key, Question Asked, string Held, Seat? Holder, IReadOnlyList<Tried> Tried, QuestionAnswer? Answer,
    long Version, DateTimeOffset Since, string? Session, DateTimeOffset? VacantUntil = null, string? Request = null, bool Withdrawn = false,
    long Last = 0, bool Opened = false, string? Prompt = null, IReadOnlyList<string>? Requests = null, DateTimeOffset? VacantFrom = null, string? Review = null);

/// <summary>Questions as one fact log under the home, each fact enveloped for the bus; every state is a fold. A question is told to its party once:
/// asking again for the same (asker, role, place, subject, and agent where it names one) returns the same question, and its request, while it waits, so a restart never
/// repeats a notice; the answer is the reply of the bus request its asker waits on, which a restart reads again. Withdrawn before it is answered, a question's
/// requests end and nobody may answer it. The holder
/// a role's question stands at is sent a bus request for its turn (the casting's `turnMinutes`, 30 unless it says, never past the question's deadline); the question's
/// deadline is the term of its asker's request, and a vacancy's is a timer on the bus. Each fact of a question cites the one before it (or the bus fact that caused it), and what the bus
/// opens for it cites the fact that put it there, so one question is one correlation: its `asked` fact's. A question whose `asked` has no `opened`
/// (a kill came between) was never asked: asking again asks it anew, and what the bus held for it ends by its own deadline.</summary>
sealed class Questions
{
    static readonly TimeSpan Wait = TimeSpan.FromSeconds(30);
    public const string VacancyKind = "question.vacancy@1";
    /// <summary>The kind of the bus request that stands for a question its asker waits on: opened with it, ended with its answer or its withdrawal.</summary>
    public const string ReviewKind = "review";
    const string Unit = "work";

    readonly FileStore locks;
    readonly FactLog<QuestionFact> log;
    readonly IClock clock;
    readonly IActors actors;
    readonly Bus bus;
    readonly Actor self;
    readonly IPermits permits;

    public Questions(string home, IClock clock, IActors actors, Bus bus, Actor self, IPermits permits)
    {
        this.permits = permits;
        this.actors = actors;
        this.bus = bus;
        this.self = self;
        locks = new FileStore(home);
        log = new FactLog<QuestionFact>(home, "questions", clock);
        bus.Attach(Unit, log);
        Casting = new Casting(home);
        this.clock = clock;
    }

    public Casting Casting { get; }

    /// <summary>A vacancy past its deadline is the final exit: read from the clock, so it holds across a restart with no write.</summary>
    public IReadOnlyList<QuestionState> States() =>
        [.. Fold().Select(q => q.Held == "vacant" && q.VacantUntil <= clock.Now ? q with { Held = "exit", Version = q.Version | ExitVersion } : q)];

    /// <summary>Marks the version of a row that became the exit by the clock alone, so it differs from every version a fact gives.</summary>
    const long ExitVersion = 1L << 40;

    /// <summary>How many times the log was folded whole: a test's seam, read by nothing else.</summary>
    internal int Reads;

    List<QuestionState> Fold()
    {
        Interlocked.Increment(ref Reads);
        var states = new List<QuestionState>();
        foreach (var (seq, at, f) in log.Read())
        {
            var i = states.FindIndex(q => q.Id == f.Id);
            if (f.Type == "asked" && i < 0)
                states.Add(new QuestionState(f.Id, f.Key!, f.Asked!, f.Held!, f.Holder, f.Tried ?? [], null, seq, at, null, Last: seq));
            else if (f.Type == "opened" && i >= 0 && !states[i].Opened)
                states[i] = states[i] with { VacantUntil = f.Until, Request = f.Request, Review = f.Review, Opened = true, Version = seq, Last = seq, Requests = With(states[i].Requests, f.Request), VacantFrom = f.Until is null ? null : at };
            else if (f.Type == "answered" && i >= 0 && states[i].Answer is null)
                states[i] = states[i] with { Answer = new QuestionAnswer(new QuestionId(f.Id), f.Outcome!.Value, f.Words!, f.By!, f.Tier, Reason: f.Reason), Version = seq, Last = seq };
            else if (f.Type == "withdrawn" && i >= 0 && !states[i].Withdrawn)
                states[i] = states[i] with { Withdrawn = true, Version = seq, Last = seq };
            else if (f.Type == "holder" && i >= 0 && states[i].Answer is null)
                states[i] = states[i] with { Session = f.By, Prompt = f.Words ?? states[i].Prompt, Version = seq, Last = seq };
            else if (f.Type == "moved" && i >= 0 && states[i].Answer is null)
                states[i] = states[i] with { Held = f.Held!, Holder = f.Holder, Tried = f.Tried ?? [], Session = null, Prompt = null, Version = seq, VacantUntil = f.Until, Request = f.Request, Last = seq, Requests = With(states[i].Requests, f.Request), VacantFrom = states[i].VacantFrom ?? (f.Until is null ? null : at) };
        }
        return [.. states.Where(q => q.Opened)];
    }

    static IReadOnlyList<string> With(IReadOnlyList<string>? requests, string? opened) => opened is null ? requests ?? [] : [.. requests ?? [], opened];

    /// <summary>Written and journaled citing <paramref name="causes"/>; its sequence.</summary>
    long Append(QuestionFact fact, Actor by, IReadOnlyList<string>? causes = null) =>
        log.Append(fact, new Envelope($"question.{fact.Type}@1", fact.Id, by.Id, causes));

    /// <summary>The question's latest fact, as a cause.</summary>
    string[] Cite(long seq) => [$"{Unit}/{log.Stream}/{seq}"];

    /// <summary>The cast, read once; a table that cannot be read is said once, and said again only after it was read well.</summary>
    SeatTable Cast()
    {
        var table = Casting.Read();
        var said = log.Fold(false, (s, f) => f.Type switch { "casting.unreadable" => true, "casting.restored" => false, _ => s });
        if (!table.Readable && !said) Append(new QuestionFact("casting.unreadable", "casting"), self);
        else if (table.Readable && said) Append(new QuestionFact("casting.restored", "casting"), self);
        return table;
    }

    /// <summary>Whether a role has a holder at a place (its own row or a wider one): what Intake and the panel ask before they put a question to one.</summary>
    public bool Seated(string role, string place) => Cast().Of(role, Casting.Normalize(place)) is not null;

    /// <summary>Asked as the asker's own minted actor, which the question records; Work never stands in for an asker.</summary>
    public async Task<Asked> AskAsync(Question question, Actor by, CancellationToken ct)
    {
        question.Check();
        var asker = actors.Get(by.Id) ?? throw WorkWords.Refuse($"{by.Id} is not an actor of this home", WorkWords.RefusedActor);
        var place = Casting.Normalize(question.Place);
        using var _ = await locks.LockAsync("questions", Wait, ct);
        var key = Key(question, place);
        if (States().LastOrDefault(q => q.Key == key) is { Answer: null, Withdrawn: false } latest) return new Asked(latest.Id, latest.Review!);

        var id = "n-" + Guid.NewGuid().ToString("N")[..8];
        question = (question with { Place = place, AskerActor = asker.Id }).Bounded();
        var table = question.ToOwner ? null : Cast();
        if (question.ActKind == Question.Say && table is not null) question = question with { Deadline = clock.Now + TimeSpan.FromHours(table.VacancyHours) + TimeSpan.FromDays(1) };   // a say's exit comes first, with a day to answer it
        var root = question.Role == IReviews.Root;   // root's card for a check not given: the owner's at once, no holder walked to and no vacancy waited out
        var (holder, tried) = root ? ((Seat?)null, (IReadOnlyList<Tried>)[]) : question.NoChecker ? ((Seat?)null, (IReadOnlyList<Tried>)[new Tried(question.Role!, place, "separation")]) : table?.Walk(question.Role!, place, question.Agent) ?? (null, []);
        var cause = Cite(Append(new QuestionFact("asked", id, key, question, table is null ? "owner" : root ? "exit" : holder is null ? "vacant" : "role", holder, tried), asker));
        var (request, until) = table is null || root ? (null, null) : Next(table, question, id, holder, null, asker, cause);
        var review = bus.Open(new Daoris.Kernel.Request(question.Role ?? "owner", question.Deadline, id, ReviewKind), asker, cause);
        Append(new QuestionFact("opened", id, Until: until, Request: request, Review: review), self, cause);
        return new Asked(id, review);
    }

    /// <summary>What the question does at the holder it now stands at: a request to it for its turn, or, vacant, the vacancy's deadline, set once when
    /// it first becomes vacant (the casting's `vacancyHours` from now, or the question's own deadline when that comes first). Each cites the fact that
    /// put the question there.</summary>
    (string? Request, DateTimeOffset? Until) Next(SeatTable table, Question asked, string id, Seat? holder, DateTimeOffset? vacantUntil, Actor by, string[] cause)
    {
        if (holder is not null)
        {
            var turn = clock.Now + TimeSpan.FromMinutes(table.TurnMinutes);
            return (bus.Open(new Daoris.Kernel.Request($"role:{holder.Role}@{holder.Place}", turn < asked.Deadline ? turn : asked.Deadline, id), by, cause), vacantUntil);
        }
        if (vacantUntil is { } kept) return (null, kept);
        var until = Min(clock.Now + TimeSpan.FromHours(table.VacancyHours), asked.Deadline);
        bus.Set(VacancyKind, id, until, self, cause);
        return (null, until);
    }

    static DateTimeOffset Min(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;

    /// <summary>The open question, still standing at the holder the caller started for: else it is answered, or has moved on and the caller's
    /// attempt is stale.</summary>
    QuestionState Standing(QuestionId id, Seat holder)
    {
        var q = States().FirstOrDefault(s => s.Id == id.Value) ?? throw WorkWords.Refuse($"no question {id.Value}", WorkWords.RefusedQuestion);
        if (q.Answer is not null || q.Withdrawn) throw WorkWords.Refuse($"{id.Value} is answered or withdrawn", WorkWords.RefusedAnswered);
        if (q.Held != "role" || q.Holder != holder) throw WorkWords.Refuse($"{id.Value} no longer stands at this holder", WorkWords.RefusedMoved);
        return q;
    }

    const int PromptCap = 2000;

    static string Cut(string text) => text.Length <= PromptCap ? text : string.Concat(text.AsSpan(0, char.IsHighSurrogate(text[PromptCap - 1]) ? PromptCap - 1 : PromptCap), "…");   // never inside a surrogate pair

    /// <summary>Written when a holder session is started for a role's question: the one session that may answer it. Refused when the question
    /// no longer stands at that holder.</summary>
    public async Task BindHolderAsync(QuestionId id, string session, Seat holder, CancellationToken ct, string? prompt = null)
    {
        using var _ = await locks.LockAsync("questions", Wait, ct);
        var q = Standing(id, holder);
        var told = prompt is null ? null : Cut(prompt);
        // The prompt is written once for the holder a question stands at: a part after a restart is told the same words and adds a line, not the prompt again.
        Append(new QuestionFact("holder", id.Value, Words: told == q.Prompt ? null : told, By: session), self, Cite(q.Last));
    }

    /// <summary>The holder of a role's question could not answer (it could not start, ran out of time or was refused): its request ends and the question is at its exit at
    /// once, the owner's to answer; nobody above it is asked in its place, and only its own seat cast to someone new is asked again (<see cref="RevisitAsync"/>). Why is kept in what
    /// was tried. Refused when the question was answered or no longer stands at the holder that failed. The move cites the bus fact that caused it, else the question's last. A
    /// question put to one agent's row is answered `Refused` with why instead, ended by that reason: nobody stands in for that holder. What was tried keeps the reason, a word of
    /// the catalogue's (<see cref="Tried"/>); why, in Daoris's words, ends the holder's request and is the asker's to read.</summary>
    public async Task FailedAsync(QuestionId id, Seat failed, string why, CancellationToken ct, string[]? cause = null, string reason = "fault")
    {
        using var _ = await locks.LockAsync("questions", Wait, ct);
        var q = Standing(id, failed);
        if (q.Asked.Agent is not null) { Settle(q, Outcome.Refused, why, self, null, cause ?? Cite(q.Last), reason); return; }
        cause ??= Cite(q.Last);
        Append(new QuestionFact("moved", q.Id, Held: "exit", Tried: [.. q.Tried, new Tried(failed.Role, failed.Place, reason, failed.Agent)]), self, cause);
        if (q.Request is { } ended) bus.End(ended, Outcome.Refused, why, self);
    }

    /// <summary>A vacant role is looked for again when the casting changes: a holder cast since takes the question (the walk again), and a question whose holder failed
    /// is asked again only where the narrowest seat of its own role is cast to someone new, never at a wider row; one still vacant is counted again from when it became vacant by the casting's `vacancyHours` now, its timer set again (none
    /// left is the exit at once). True when something changed.</summary>
    public async Task<bool> RevisitAsync(CancellationToken ct)
    {
        if (!Fold().Any(q => q is { Answer: null, Withdrawn: false, Held: "vacant" or "exit" })) return false;
        using var _ = await locks.LockAsync("questions", Wait, ct);
        var table = Cast();
        var changed = false;
        foreach (var q in Fold().Where(q => q is { Answer: null, Withdrawn: false } && !q.Asked.NoChecker && (q.Held == "exit" || q is { Held: "vacant" } && q.VacantUntil > clock.Now)))
        {
            var failed = q.Tried.Where(t => t.Reason is not ("unset" or "unreadable")).ToList();   // a holder that failed is not the one it is asked again; another agent cast there is
            bool Failed(Seat h) => failed.Any(t => t.Role == h.Role && t.Place == h.Place && t.Agent == h.Agent);
            var place = Casting.Normalize(q.Asked.Place);
            var holder = q.Held == "exit" ? table.Of(q.Asked.Role!, place) is { } own && !Failed(own) && (q.Asked.Agent is null || own.Agent == q.Asked.Agent) ? own : null
                : table.Walk(q.Asked.Role!, place, q.Asked.Agent, Failed).Holder;
            if (holder is not null)
            {
                var (request, until) = Next(table, q.Asked, q.Id, holder, q.VacantUntil, self, Cite(q.Last));   // the first vacancy keeps its deadline
                Append(new QuestionFact("moved", q.Id, Held: "role", Holder: holder, Tried: q.Tried, Until: until, Request: request), self, Cite(q.Last));
            }
            else if (q.Held == "vacant" && table.Readable && q.VacantFrom is { } from && Min(from + TimeSpan.FromHours(table.VacancyHours), q.Asked.Deadline) is var counted && counted != q.VacantUntil)
            {
                var cause = Cite(Append(new QuestionFact("moved", q.Id, Held: "vacant", Tried: q.Tried, Until: counted), self, Cite(q.Last)));
                bus.Set(VacancyKind, q.Id, counted, self, cause);
            }
            else continue;
            changed = true;
        }
        return changed;
    }

    /// <summary>What the bus tells this unit about a question: its deadline answers it `TimedOut`; a holder's request the bus ended `TimedOut` before
    /// the question's deadline leaves it vacant.</summary>
    public async Task ChainAsync(Pointer told, CancellationToken ct)
    {
        if (States().FirstOrDefault(s => s.Id == told.Subject) is not { Answer: null, Withdrawn: false } q) return;
        string[] cause = [$"{told.Unit}/{told.Stream}/{told.Seq}"];
        try
        {
            var ended = q.Review is { } review ? bus.Request(review)?.End : null;
            if (ended is { Outcome: not Outcome.TimedOut }) await WithdrawAsync(new QuestionId(q.Id), self, ct);   // its asker ended the request first: it wants no answer
            else if (ended is not null) await ExpireAsync(q.Id, ct, cause);   // its term came: the question's deadline
            else if (q is { Held: "role", Request: { } r } && bus.Request(r)?.End?.Outcome == Outcome.TimedOut && q.Asked.Deadline > clock.Now)
                await FailedAsync(new QuestionId(q.Id), q.Holder!, "no answer came within its turn", ct, cause, "turn");
        }
        catch (WorkRefusedException) { }   // answered, or moved on, meanwhile
    }

    /// <summary>A kill between a question's answer (or its withdrawal) and the end of its review request leaves the request open: at the start it is ended with what the question recorded.
    /// A question still open whose asking agent (a builder's part) ended with the host is withdrawn: nobody waits on it, and no card is left for nobody.</summary>
    public void Reconcile()
    {
        foreach (var q in Fold().Where(q => q is { Answer: null, Withdrawn: false } && AskingPartEnded(q)))
            WithdrawAsync(new QuestionId(q.Id), self, CancellationToken.None).GetAwaiter().GetResult();
        foreach (var q in Fold().Where(q => q.Answer is not null || q.Withdrawn))
            if (bus.Request(q.Review!) is { End: null })
                _ = q.Answer is { } a ? bus.End(q.Review!, a.Outcome, a.Words, actors.Get(a.By) ?? self, a.Tier) : bus.End(q.Review!, Outcome.Refused, WithdrawnWords, self);
    }

    /// <summary>Whether the part of an agent that asked the question has ended (a unit's or a plugin's asker ending says nothing of what it asked).</summary>
    bool AskingPartEnded(QuestionState q) => actors.Get(q.Asked.AskerActor ?? "") is { Kind: ActorKind.Agent, Ended: not null };

    /// <summary>The asker needs the answer no more (what it asked about has changed, or it is gone): the question is withdrawn and the requests it stands at end, so every
    /// wait on it ends and nobody answers it. True when this withdrew it; false when it was answered or withdrawn already.</summary>
    public async Task<bool> WithdrawAsync(QuestionId id, Actor by, CancellationToken ct)
    {
        var taker = actors.Get(by.Id) ?? throw WorkWords.Refuse($"{by.Id} is not an actor of this home", WorkWords.RefusedActor);
        using var _ = await locks.LockAsync("questions", Wait, ct);
        if (States().FirstOrDefault(s => s.Id == id.Value) is not { Answer: null, Withdrawn: false } q) return false;
        var workItself = taker.Id == self.Id;   // Work's own channel: what its holders and requests no longer need
        var askingSession = actors.Get(q.Asked.AskerActor ?? "") is { } asker && asker.Session == taker.Session;   // the session survives a restart: its supervisor is minted again with its id
        if (!workItself && !askingSession)
            throw WorkWords.Refuse("only the session that asked withdraws a question", WorkWords.RefusedNotAsker);
        Append(new QuestionFact("withdrawn", q.Id), taker, Cite(q.Last));
        if (q.Request is { } request) bus.End(request, Outcome.Refused, WithdrawnWords, taker);
        bus.End(q.Review!, Outcome.Refused, WithdrawnWords, taker);
        return true;
    }

    const string WithdrawnWords = "withdrawn by its asker";

    /// <summary>The session started for a question, if any: the one that may answer it.</summary>
    public string? BoundSession(QuestionId id) => States().FirstOrDefault(s => s.Id == id.Value)?.Session;

    public async Task AnswerAsync(QuestionId id, Outcome outcome, string words, Actor by, string? tier, CancellationToken ct, string? reason = null)
    {
        using var _ = await locks.LockAsync("questions", Wait, ct);
        var q = States().FirstOrDefault(s => s.Id == id.Value) ?? throw WorkWords.Refuse($"no question {id.Value}", WorkWords.RefusedQuestion);
        if (q.Answer is not null || q.Withdrawn) throw WorkWords.Refuse($"{id.Value} is answered or withdrawn", WorkWords.RefusedAnswered);
        if (q.Review is { } ended && bus.Request(ended)?.End is not null) throw WorkWords.Refuse($"{id.Value} is answered or withdrawn", WorkWords.RefusedAnswered);   // its asker was told already (the bus's deadline came first): a card never says yes to a denied asker
        var holds = permits.Holds(by, Acts.Answer, Casting.Normalize(q.Asked.Place));
        if (!holds && q.Held != "role") throw WorkWords.NoPermission(Acts.Answer);
        if (!permits.IsRoot(by))   // root's session is its own; a holder of `answer` is still a session that made nothing it judges
        {
            // One predicate (Separation): an answer counts only from a session other than the asking one, which is the session of the work judged. An asker this home never minted cannot
            // be checked, so it refuses rather than passes.
            var asking = actors.Get(q.Asked.AskerActor ?? "") ?? throw WorkWords.Refuse($"{q.Asked.AskerActor} is not an actor of this home", WorkWords.RefusedOwnWork);
            if (!Separation.Allows(by, asking.Session))
                throw WorkWords.Refuse("the session that asked, which made the work, does not answer this question", WorkWords.RefusedOwnWork);
        }
        if (!holds && q.Session != by.Id) throw WorkWords.Refuse("no holder was started as this actor for the question", WorkWords.RefusedUnbound);
        if (outcome == Outcome.Refused && q.Asked.ActKind == Reviews.Check) outcome = Outcome.Red;   // the one mapping of a no on a check, whoever answers and through whichever channel
        Settle(q, outcome, words, by, tier, Cite(q.Last), reason);   // the tier the answerer told: none from a press, and from an agent that told none, none (its card says so in words)
    }

    /// <summary>The answer, then the requests it stood at ended with it: every wait on the question ends.</summary>
    void Settle(QuestionState q, Outcome outcome, string words, Actor by, string? tier, string[] cause, string? reason = null)
    {
        Append(new QuestionFact("answered", q.Id, Outcome: outcome, Words: words, By: by.Id, Tier: tier, Reason: reason), by, cause);
        if (q.Request is { } request) bus.End(request, outcome, words, by, tier);
        bus.End(q.Review!, outcome, words, by, tier);   // who answered and the tier are the reply its asker reads
    }

    /// <summary>A question whose deadline came unanswered is answered `TimedOut` by this unit, by that reason, citing the deadline's fact where it is the cause.</summary>
    async Task ExpireAsync(string id, CancellationToken ct, string[]? cause = null)
    {
        using var _ = await locks.LockAsync("questions", Wait, ct);
        if (States().FirstOrDefault(s => s.Id == id) is { Answer: null, Withdrawn: false } q && q.Asked.Deadline <= clock.Now)
            Settle(q, Outcome.TimedOut, "no answer came by its deadline", self, null, cause ?? Cite(q.Last), "deadline");
    }

    /// <summary>The question's answer, heard when its request has ended: the request's end is only the wake, and what is heard is what this unit recorded, never the reply (a
    /// request any caller ended is no answer). At the question's deadline the bus ends it `TimedOut` and the question is answered so at once; one with no answer recorded
    /// is withdrawn and reads as refused.</summary>
    public async Task<QuestionAnswer> HeardAsync(Asked asked, CancellationToken ct)
    {
        await bus.WaitAsync(new Wait(Request: asked.Request), ct);
        await ExpireAsync(asked.Value, ct);
        var q = States().FirstOrDefault(s => s.Id == asked.Value) ?? throw WorkWords.Refuse($"no question {asked.Value}", WorkWords.RefusedQuestion);
        if (q is { Answer: null, Withdrawn: false })
        {
            await WithdrawAsync(asked, self, ct);   // ended by someone else with nothing recorded: nobody answered it
            q = States().First(s => s.Id == asked.Value);
        }
        return q.Answer is { } answer ? answer with { Id = asked, Requests = q.Requests } : new QuestionAnswer(asked, Outcome.Refused, WithdrawnWords, q.Asked.AskerActor ?? "", "none", q.Requests);
    }

    static string Key(Question q, string place) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{q.Asker}\n{q.Role}\n{q.ToOwner}\n{place}\n{q.Subject}" + (q.Agent is null ? "" : $"\n{q.Agent}"))))[..16];
}
