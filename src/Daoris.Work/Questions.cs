using System.Security.Cryptography;
using System.Text;
using Daoris.Kernel;

namespace Daoris.Work;

/// <summary>Held: `role` (a holder was cast), `vacant` (nobody is; the casting may fill the role until `Until`, then it is the exit), `owner`
/// (the question was theirs) or `exit` (nobody could answer: the notice, whole, is the state). `holder` binds the session started for a role's
/// question; `casting.unreadable` and `casting.restored` say the cast's state once.</summary>
sealed record QuestionFact(string Type, string Id, string? Key = null, Question? Asked = null, string? Held = null, Holder? Holder = null,
    IReadOnlyList<string>? Tried = null, Outcome? Outcome = null, string? Words = null, string? By = null, string? Tier = null, DateTimeOffset? Until = null);

sealed record QuestionState(string Id, string Key, Question Asked, string Held, Holder? Holder, IReadOnlyList<string> Tried, QuestionAnswer? Answer,
    long Version, DateTimeOffset Since, string? Session, DateTimeOffset? VacantUntil = null);

sealed record Cursor(long At);

/// <summary>Questions as one fact log under the home; every state is a fold. A question is told to its party once: asking again for the
/// same (asker, role, place, subject) while it waits returns the same question, so a restart never repeats a notice.</summary>
sealed class Questions
{
    static readonly TimeSpan Wait = TimeSpan.FromSeconds(30);

    readonly FileStore locks;
    readonly FactLog<QuestionFact> log;
    readonly IClock clock;
    TaskCompletionSource changed = New();

    readonly IActors actors;

    public Questions(string home, IClock clock, IActors actors)
    {
        this.actors = actors;
        locks = new FileStore(home);
        log = new FactLog<QuestionFact>(home, "questions", clock);
        Casting = new Casting(home);
        this.clock = clock;
    }

    public Casting Casting { get; }

    static TaskCompletionSource New() => new(TaskCreationOptions.RunContinuationsAsynchronously);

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
                states.Add(new QuestionState(f.Id, f.Key!, f.Asked!, f.Held!, f.Holder, f.Tried ?? [], null, seq, at, null, f.Until));
            else if (f.Type == "answered" && i >= 0 && states[i].Answer is null)
                states[i] = states[i] with { Answer = new QuestionAnswer(new QuestionId(f.Id), f.Outcome!.Value, f.Words!, f.By!, f.Tier!), Version = seq };
            else if (f.Type == "holder" && i >= 0 && states[i].Answer is null)
                states[i] = states[i] with { Session = f.By, Version = seq };
            else if (f.Type == "moved" && i >= 0 && states[i].Answer is null)
                states[i] = states[i] with { Held = f.Held!, Holder = f.Holder, Tried = f.Tried ?? [], Session = null, Version = seq, VacantUntil = f.Until };
        }
        return states;
    }

    /// <summary>The cast, read once; a table that cannot be read is said once, and said again only after it was read well.</summary>
    CastTable Cast()
    {
        var table = Casting.Read();
        var said = log.Fold(false, (s, f) => f.Type switch { "casting.unreadable" => true, "casting.restored" => false, _ => s });
        if (!table.Readable && !said) log.Append(new QuestionFact("casting.unreadable", ""));
        else if (table.Readable && said) log.Append(new QuestionFact("casting.restored", ""));
        return table;
    }

    public (Holder? Holder, IReadOnlyList<string> Tried) Walk(string role, string place) => Cast().Walk(role, Casting.Normalize(place));

    public async Task<QuestionId> AskAsync(Question question, CancellationToken ct)
    {
        question.Check();
        var place = Casting.Normalize(question.Place);
        using var _ = await locks.LockAsync("questions", Wait, ct);
        var key = Key(question, place);
        if (States().LastOrDefault(q => q.Key == key) is { Answer: null } waiting) return new QuestionId(waiting.Id);

        var id = "n-" + Guid.NewGuid().ToString("N")[..8];
        question = question with { Place = place };
        if (question.ToOwner) log.Append(new QuestionFact("asked", id, key, question, "owner"));
        else
        {
            var table = Cast();
            var (holder, tried) = table.Walk(question.Role!, place);
            log.Append(new QuestionFact("asked", id, key, question, holder is null ? "vacant" : "role", holder, tried, Until: holder is null ? Deadline(table, question) : null));
        }
        Notify();
        return new QuestionId(id);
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
        log.Append(new QuestionFact("holder", id.Value, By: session));
    }

    /// <summary>The holder of a role's question could not answer (it could not start, ran out of time or was refused): the question goes to
    /// the next up the line, or is the final exit when there is none. Why is kept in what was tried. Refused when the question was answered or no longer stands at the holder that failed.</summary>
    public async Task MoveUpAsync(QuestionId id, Holder failed, string why, CancellationToken ct)
    {
        using var _ = await locks.LockAsync("questions", Wait, ct);
        var q = Standing(id, failed);
        var table = Cast();
        var (next, tried) = table.Above(failed, Casting.Normalize(q.Asked.Place));
        log.Append(new QuestionFact("moved", q.Id, Held: next is null ? "vacant" : "role", Holder: next, Tried: [.. q.Tried, $"{failed.Role} at {failed.Place}: {why}", .. tried], Until: next is null ? q.VacantUntil ?? Deadline(table, q.Asked) : q.VacantUntil));
        Notify();
    }

    /// <summary>When a vacancy that begins now reaches the final exit: the casting's `vacancyHours` from now, or the question's own deadline when that comes first.</summary>
    DateTimeOffset Deadline(CastTable table, Question asked)
    {
        var by = clock.Now + TimeSpan.FromHours(table.VacancyHours);
        return asked.Deadline > default(DateTimeOffset) && asked.Deadline < by ? asked.Deadline : by;
    }

    readonly HashSet<string> exited = [];

    /// <summary>A vacant role is looked for again: a holder cast since takes the question (the walk up its line again); a vacancy that has reached
    /// its deadline is said once, so the rows show the exit. True when something changed.</summary>
    public async Task<bool> RevisitAsync(CancellationToken ct)
    {
        var vacant = Fold().Where(q => q.Answer is null && q.Held == "vacant").ToList();
        if (vacant.Count == 0) return false;
        var changed = false;
        foreach (var q in vacant.Where(q => q.VacantUntil <= clock.Now))
            changed |= exited.Add(q.Id);
        using var _ = await locks.LockAsync("questions", Wait, ct);
        var table = Cast();
        foreach (var q in Fold().Where(q => q.Answer is null && q.Held == "vacant" && q.VacantUntil > clock.Now))
        {
            var (holder, tried) = table.Walk(q.Asked.Role!, Casting.Normalize(q.Asked.Place));
            if (holder is null || q.Tried.Any(t => t.StartsWith($"{holder.Role} at {holder.Place}:", StringComparison.Ordinal))) continue;   // a holder that failed is not the one it moves to
            log.Append(new QuestionFact("moved", q.Id, Held: "role", Holder: holder, Tried: q.Tried, Until: q.VacantUntil));   // the first vacancy keeps its deadline
            changed = true;
        }
        if (changed) Notify();
        return changed;
    }

    /// <summary>The session started for a question, if any: the one that may answer it.</summary>
    public string? BoundSession(QuestionId id) => States().FirstOrDefault(s => s.Id == id.Value)?.Session;

    /// <summary>Completes when a question next changes in this process.</summary>
    public Task Changes => changed.Task;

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
        log.Append(new QuestionFact("answered", id.Value, Outcome: outcome, Words: words, By: by.Id, Tier: by.Kind == ActorKind.Owner ? "owner" : tier ?? "unreported"));
        Notify();
    }

    /// <summary>The asker's answers from its persisted cursor on, at least once: one handled (its reader came back for the next, or ended) is not given again after a restart. A question past
    /// its deadline is answered `TimedOut` here. Another process's answer is seen at the next look, within a moment.</summary>
    public async IAsyncEnumerable<QuestionAnswer> Answers(string asker, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var cursorName = "cursor-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(asker)))[..16];
        var cursor = locks.Read<Cursor>(cursorName)?.At ?? 0;
        // At least once: an answer's place is kept only once its consumer has come back for the next (or disposed), never before it
        // is yielded, so a crash while it is handled delivers it again.
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await Expire(asker, ct);
                var signal = changed.Task;
                foreach (var q in States().Where(q => q.Asked.Asker == asker && q.Answer is not null && q.Version > cursor).OrderBy(q => q.Version))
                {
                    cursor = q.Version;
                    yield return q.Answer!;

                    locks.Write(cursorName, new Cursor(cursor));
                }
                try { await Task.WhenAny(signal, Task.Delay(250, ct)); }
                catch (OperationCanceledException) { yield break; }
            }
        }
        finally { if (cursor > (locks.Read<Cursor>(cursorName)?.At ?? 0)) locks.Write(cursorName, new Cursor(cursor)); }   // disposed: its consumer is done
    }

    bool Late(QuestionState q) => q.Answer is null && q.Asked.Deadline > default(DateTimeOffset) && q.Asked.Deadline <= clock.Now;

    async Task Expire(string asker, CancellationToken ct)
    {
        if (!States().Any(q => q.Asked.Asker == asker && Late(q))) return;
        using var _ = await locks.LockAsync("questions", Wait, ct);
        foreach (var q in States().Where(q => q.Asked.Asker == asker && Late(q)))
            log.Append(new QuestionFact("answered", q.Id, Outcome: Outcome.TimedOut, Words: "no answer came by its deadline", By: "deadline", Tier: "none"));
        Notify();
    }

    void Notify() => Interlocked.Exchange(ref changed, New()).SetResult();

    static string Key(Question q, string place) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{q.Asker}\n{q.Role}\n{q.ToOwner}\n{place}\n{q.Subject}")))[..16];
}
