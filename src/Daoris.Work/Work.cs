using System.Text.Json;
using Daoris.Access;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Work;

/// <summary>Asks, sessions, the one judge and the row sources. Every state is a fold of a fact log under the home. Its questions ride the
/// composition's bus: a question's deadline and vacancy are timers, a holder's turn a request. Disposing it ends its subscription.</summary>
public sealed class Work : IWork, IDisposable
{
    readonly Ledger ledger;
    readonly Gate policy;
    readonly IClock clock;
    readonly IActors actors;
    readonly Questions questions;
    readonly Panel panel;
    readonly WorkRows asks, sessions, questionRows, holders, requests;
    readonly SettingRows settings;
    readonly IDisposable subscription;
    readonly Actor self;

    /// <summary>A read of the casting is due on the bus a moment after the file is touched (the events of one edit are one read, and a write still
    /// under way is not read mid-way), and again a few times while it reads as unreadable.</summary>
    const string CastingReadKind = "casting.read@1";
    static readonly TimeSpan CastingSettles = TimeSpan.FromSeconds(2);
    const int Rereads = 3;
    readonly object castingGate = new();
    bool readDue;
    int rereads;

    public Work(WorkOptions options)
    {
        clock = options.Clock ?? new SystemClock();
        ledger = new Ledger(options.Home, clock);
        policy = new Gate(options.Home, clock);
        gone = options.Gone;
        start = options.Start;
        placeOf = options.PlaceOf;
        asks = new WorkRows("ask", () => WorkRows.AskRows(Folded().Saids, Folded().Sessions, Earlier()));   // read once the questions are open
        sessions = new WorkRows("session", () => WorkRows.SessionRows(Folded().Sessions));
        actors = options.Actors ?? new Actors(Path.Combine(options.Home, "actors"), clock);
        self = actors.Mint(ActorKind.Job, null, new ActorScope("work"));   // what this unit writes on its own: a deadline's answer, a holder's failure
        Bus = options.Bus;
        questions = new Questions(options.Home, clock, actors, Bus, self, policy);
        EndClosedSessions();   // a session rule whose session is not open in the ledger (a kill between an exit and its removal) goes now
        questions.Reconcile();   // an answer a kill cut off from its request's end is ended now
        panel = new Panel(this, questions.Casting, clock);
        questionRows = new WorkRows("question", () => WorkRows.QuestionRows(WorkRows.Bounded(questions.States(), gone).Shown, actors.Describe, Own, Talk, Reviewers, id => OpenSession(id) is not null), PressQuestion);
        requests = new WorkRows("request", () => WorkRows.RequestRows(WorkRows.Bounded(questions.States(), gone).Shown, Bus.Request, actors.Describe, Own, Talk));
        holders = new WorkRows("holder", () => WorkRows.HolderRows(questions.States()));
        settings = new SettingRows(policy, questions.Casting, clock, actors.Describe, Reviewers, id => Folded().Sessions.FirstOrDefault(s => s.Id == id)?.Title, options.Machine);
        policy.Changed += settings.Refresh;   // a verb of the policy, the console's or the window's, shows at once
        subscription = Bus.Subscribe(new Subscriber("work", ["question.vacancy", "request.ended", "casting.read"], async (told, ct) =>
        {
            if (told.Kind == CastingReadKind) await ReadCastingAsync(ct);
            else await questions.ChainAsync(told, ct);
            RefreshQuestions();   // a vacancy's deadline shows the exit, read from the clock
        }));
    }

    /// <summary>The settings read again (a new account is a new pick of the machine's casting form).</summary>
    public void RefreshSettings() => settings.Refresh();

    public void Dispose() => subscription.Dispose();

    /// <summary>The questions and the holders they stand at are one fold, so they are read together; each subject's earlier questions are counted once here, an
    /// ask's row counts its own, and a count that moved is told (<see cref="EarlierChanged"/>), after the rows.</summary>
    void RefreshQuestions()
    {
        var counted = WorkRows.Bounded(questions.States(), gone).Earlier;
        bool moved;
        lock (earlierGate)
        {
            moved = earlier is { } was && (was.Count != counted.Count || was.Any(c => counted.GetValueOrDefault(c.Key) != c.Value));
            earlier = counted;
        }
        questionRows.Refresh();
        asks.Refresh();
        holders.Refresh();
        requests.Refresh();
        settings.Refresh();   // a casting read or a bus event: the machine's settings and the record are read again
        if (moved) EarlierChanged?.Invoke();
    }

    readonly Func<string, bool>? gone;
    readonly Action<SessionId, RepoId>? start;
    readonly Func<RepoId, string>? placeOf;
    readonly object earlierGate = new();
    IReadOnlyDictionary<string, long>? earlier;

    /// <summary>Each subject's count of earlier questions as the last change left it (counted at the first ask where no change came yet).</summary>
    IReadOnlyDictionary<string, long> Earlier()
    {
        lock (earlierGate) return earlier ??= WorkRows.Bounded(questions.States(), gone).Earlier;
    }

    public event Action? EarlierChanged;

    public IActors Actors => actors;

    /// <summary>The bus this unit's questions ride; whoever composes it runs its waiter.</summary>
    public Bus Bus { get; }

    public IReadOnlyList<IRowSource> Rows => [asks, sessions, questionRows, holders, requests, settings.Source];

    /// <summary>Whether an actor's words are its own to show: an agent's or a plugin's, not root's press or a unit's job.</summary>
    bool Own(string? id) => actors.Get(id ?? "")?.Kind is ActorKind.Agent or ActorKind.Plugin;

    /// <summary>Whether an actor is a line's agent (its session is one the ledger holds), whose asks are agents' talk and calls of its line.</summary>
    bool Talk(string? id) => actors.Get(id ?? "") is { Kind: ActorKind.Agent, InSession: true } actor && Folded().Sessions.Any(s => s.Id == actor.Session);   // a session of the ledger's, not a role cast outside any

    /// <summary>Whether root has asked for anything in this home (the Daoris assistant place's last step of *Get started*).</summary>
    public bool Asked => ledger.Saids().Count > 0;

    public Task<SaidId> SayAsync(string words, Actor by, CancellationToken ct) =>
        Changed(() => ledger.Say(words, by.Id));

    public IReadOnlyList<(SessionId Session, RepoId Repo)> Open() => [.. ledger.Sessions().Where(s => !s.Exited).Select(s => (new SessionId(s.Id), new RepoId(s.Repo)))];

    public IReadOnlyList<(SessionId Part, string Repo, string Title)> PartsOf(SessionId from) => [.. ledger.Sessions().Where(s => s.From == from.Value).Select(s => (new SessionId(s.Id), s.Repo, s.Title))];

    public IReadOnlyDictionary<string, SessionWords> WordsOfSessions() => Folded() switch { var (saids, sessions) => sessions.ToDictionary(s => s.Id, s => new SessionWords(s.Title, s.Brief, saids.First(a => a.Id == s.Said).Words)) };

    const string Part = "part";
    static readonly TimeSpan PartTerm = TimeSpan.FromDays(7);
    readonly object partGate = new();

    public string PlaceOf(RepoId? repo) => repo is null ? "machine" : placeOf?.Invoke(repo) ?? "machine";

    public async Task<Acted> ActAsync(ActAsk ask, Actor by, CancellationToken ct)
    {
        var decision = policy.Decide(by, Call.Of(ask.Act, PlaceOf(ask.Repo), by.Id, by.Role, ask.Paths, by.Session));
        if (decision.Effect != Effect.Ask) return new(decision.Effect == Effect.Allow ? Outcome.Pass : Outcome.Refused, null);   // a deny refuses with no card
        var resolver = decision.Resolver == IReviews.Root ? null : decision.Resolver;
        var answered = await (ask.Put is { } put ? put(resolver) : PutAsync(ask with { Ended = decision.Ended }, resolver, by, ct));
        return new(answered.Outcome, answered);
    }

    public async Task<QuestionAnswer> PutAsync(ActAsk ask, string? resolver, Actor by, CancellationToken ct)
    {
        var role = ask.Role ?? by.Role ?? "caller";
        var question = new Question($"{role}:ask-{Guid.NewGuid().ToString("N")[..8]}", ask.Agent, resolver, resolver is null, ask.Words, $"the {role} goes on with it", $"the {role} is refused and goes on without it", role,
            $"the {role} asked through its agent's own door", clock.Now + ask.Within, role)
        {
            Place = Casting.Normalize(PlaceOf(ask.Repo)), ActKind = ask.Act, Principal = ask.Role ?? by.Role, Evidence = ask.Evidence, Places = ask.Places, Paths = ask.Paths,
            Ended = ask.Ended, Suggestion = ask.Suggestion ?? (Acts.Held.Contains(ask.Act) && by.Role is not null ? new Suggestion(by.Role, [], ask.Act) : null),
        };
        var id = await AskAsync(question, by, ct);
        try { return await HeardAsync(id, ct); }
        finally { await WithdrawAsync(id, by, CancellationToken.None); }
    }

    public async Task<Parted> PartAsync(PartAsk ask, Actor by, CancellationToken ct)
    {
        var said = ask.From is { } from && ledger.Sessions().FirstOrDefault(x => x.Id == from.Value) is { } row ? row.Said : ask.Said?.Value;   // the asker's said where it has a row, else the caller's
        var found = ask.From is { } asker ? ledger.PartOf(asker, ask.Repo.Value, ask.Title, said) : null;   // the cycle refusal, before anyone is asked; a part is found again only under its said
        QuestionAnswer? answered = null;
        if (found is null)
        {
            var acted = await ActAsync(new ActAsk(Call.Part, ask.Repo, "", "", default) { Put = ask.Put }, by, ct);
            if (acted.Outcome != Outcome.Pass) return new Parted(null, acted.Answered, acted.Outcome);
            answered = acted.Answered;
        }
        var part = found ?? await Changed(async () => await ledger.OpenAsync(ask.Said ?? (ask.Saying is { } saying ? await saying() : null), ask.Repo.Value, ask.Title, ask.Brief, by.Id, ct, ask.From));
        if (ask.From is not null)   // root's say is the head of its thread: no request waits on it
        {
            Requested(part);
            Replied(part);
        }
        start?.Invoke(part, ask.Repo);
        return new Parted(part, answered, Outcome.Pass);
    }

    /// <summary>How a session exited, as the ledger holds it: what a reader of a part's outcome reads first.</summary>
    public (bool Exited, string? Landed, string? Reason) ExitOf(SessionId session) =>
        ledger.Sessions().FirstOrDefault(s => s.Id == session.Value) is { } s ? (s.Exited, s.Landed, s.Reason) : (false, null, null);

    /// <summary>The reply of the part's request where it ended, else null: what a reader that waits for nothing asks.</summary>
    public Reply? ReplyOf(SessionId part) => Bus.Find(Part, part.Value)?.End;

    public async Task<Reply> ReplyAsync(SessionId part, CancellationToken ct)
    {
        var request = Requested(part);   // a kill between the session and its request is mended here
        Replied(part);
        await Bus.WaitAsync(new Wait(Request: request.Id), ct);
        var end = Bus.Request(request.Id)!.End!;
        if (end.Outcome == Outcome.TimedOut) { Bus.Open(PartRequest(part), self); Replied(part); }   // the part may still be running: its next reply is awaited
        return end;
    }

    Request PartRequest(SessionId part)
    {
        var s = ledger.Sessions().First(x => x.Id == part.Value);
        return new Request("part:" + s.Repo, clock.Now + PartTerm, part.Value, Part);
    }

    /// <summary>The part's latest request, opened where it has none.</summary>
    RequestState Requested(SessionId part)
    {
        lock (partGate)
        {
            if (Bus.Find(Part, part.Value) is { } found) return found;
            return Bus.Request(Bus.Open(PartRequest(part), self))!;
        }
    }

    /// <summary>Ends the part's open request with what its session's exit says: landed (a pass, its evidence the landed reference), nothing to land (a pass), given up (refused, the reason).</summary>
    void Replied(SessionId session)
    {
        if (Bus.Find(Part, session.Value) is not { End: null } open || ledger.Sessions().FirstOrDefault(s => s.Id == session.Value) is not { Exited: true } s) return;
        if (s.Landed is { } landed) Bus.End(open.Id, Outcome.Pass, $"landed as {landed}", self, null, landed);
        else if (s.Reason is null) Bus.End(open.Id, Outcome.Pass, "finished with nothing to land", self);
        else Bus.End(open.Id, Outcome.Refused, s.Reason, self);
    }

    public Task<PanelAnswer> PanelAsync(Question question, Actor asker, CancellationToken ct) => panel.AskAsync(question, asker, ct);

    public async Task ExitAsync(SessionId session, string? landed, string? reason, Actor by, CancellationToken ct)
    {
        await Changed(() => ledger.ExitAsync(session, landed, reason, by.Id, ct));   // the same exit again is no change: a kill before the request ended is mended by its retry
        Replied(session);   // a part's asker is told how it ended, before anything that can fail
        try { await policy.EndAsync(session.Value); }   // its grants end with it; a lock that times out leaves them for the sweep at the next start
        catch (Exception e) when (e is IOException or TimeoutException) { }
    }

    /// <summary>A question reaches root only for an act the judge classes root, or a permission ask the ruler gives them (Lines asks it so); the flag alone is never enough.</summary>
    public Task<Asked> AskAsync(Question question, Actor asker, CancellationToken ct)
    {
        question.Check();
        if (question.ToRoot && question.ActKind != Call.Run)
        {
            if (string.IsNullOrWhiteSpace(question.ActKind) || policy.Explain(Call.Of(question.ActKind, Casting.Normalize(question.Place), question.Asker, question.Principal, question.Paths ?? [])) is not { Effect: Effect.Ask, Resolver: IReviews.Root, Reason: not Decision.Unknown } decision)
                throw WorkWords.Refuse("the policy does not make this root's", WorkWords.RefusedNotRoot);
            question = question with { Named = decision.Rule?.Paths is { Count: > 0 } };
        }
        return Moved(() => questions.AskAsync(question, asker, ct));
    }

    /// <summary>Written when a holder is started for a role's question: only that session may answer it.</summary>
    public Task BindHolderAsync(QuestionId id, string session, Seat holder, CancellationToken ct, string? prompt = null) => Moved(() => questions.BindHolderAsync(id, session, holder, ct, prompt));

    /// <summary>The holder could not answer: the question stands vacant, and is root's at its exit.</summary>
    internal Task FailedAsync(QuestionId id, Seat failed, string why, CancellationToken ct, string reason = "fault") => Moved(() => questions.FailedAsync(id, failed, why, ct, reason: reason));

    /// <summary>How many of a subject's ended questions no row shows (<see cref="WorkRows.Bounded"/>): its row counts them. Read from the count the last change
    /// made, so a refresh of every line reads no log.</summary>
    public long QuestionsEarlier(string subject) => Earlier().GetValueOrDefault(subject);

    /// <summary>How many times the question log was read: a test's seam, read by nothing else.</summary>
    internal int LogReads => questions.Reads;

    internal string? BoundSession(QuestionId id) => questions.BoundSession(id);

    /// <summary>The questions a holder is yet to answer.</summary>
    internal IReadOnlyList<QuestionState> Unanswered() => [.. questions.States().Where(q => q is { Answer: null, Withdrawn: false, Held: "role", Holder: not null })];

    /// <summary>Looks again for a holder of each vacant role, and of a failed one's own seat when it is cast to someone new: the holder runner calls it at its start, and each read of the casting a touch of the
    /// file brought.</summary>
    internal async Task RevisitAsync(CancellationToken ct)
    {
        await questions.RevisitAsync(ct);
        RefreshQuestions();   // a casting change alone says again who is next after each holder
    }

    /// <summary>Tells <paramref name="changed"/> each time the casting file changes, until disposed.</summary>
    internal IDisposable WatchCasting() => questions.Casting.Watch(CastingTouched);

    /// <summary>The casting file was touched (or its watch erred): a read is due a moment later, unless one is already due.</summary>
    internal void CastingTouched()
    {
        lock (castingGate)
        {
            rereads = 0;
            if (readDue) return;
            readDue = true;
        }
        ReadLater();
    }

    /// <summary>The read the bus timer brought: a holder cast since takes a vacant question; a file that reads as unreadable (an editor half way
    /// through it) is read again a moment later, a few times.</summary>
    async Task ReadCastingAsync(CancellationToken ct)
    {
        lock (castingGate) readDue = false;
        await RevisitAsync(ct);
        settings.Refresh();   // a builder's mode, as the file has it now
        if (questions.Casting.Read().Readable) return;
        lock (castingGate)
        {
            if (readDue || rereads >= Rereads) return;
            rereads++;
            readDue = true;
        }
        ReadLater();
    }

    void ReadLater()
    {
        try { Bus.Set(CastingReadKind, "casting", clock.Now + CastingSettles, self); }
        catch (Exception e) when (e is IOException or TimeoutException)
        {
            lock (castingGate) readDue = false;   // the next touch sets it
        }
    }

    public Task AnswerAsync(QuestionId id, Outcome outcome, string words, Actor by, CancellationToken ct, string? tier = null) =>
        Moved(() => questions.AnswerAsync(id, outcome, words, by, tier, ct));

    /// <summary>An answer Daoris read rather than its answerer said, with the reason (<see cref="QuestionAnswer.Reason"/>).</summary>
    internal Task AnswerAsync(QuestionId id, Outcome outcome, string words, Actor by, string? tier, string? reason, CancellationToken ct) =>
        Moved(() => questions.AnswerAsync(id, outcome, words, by, tier, ct, reason));

    public Task<QuestionAnswer> HeardAsync(Asked asked, CancellationToken ct) => questions.HeardAsync(asked, ct);

    /// <summary>A question as its facts leave it, else null.</summary>
    internal QuestionState? QuestionOf(string id) => questions.States().FirstOrDefault(q => q.Id == id);

    /// <summary>A deadline a day past the longest a question may wait vacant (the casting's `vacancyHours`), so one nobody holds reaches root at its
    /// exit with a day to answer it, never ending as it does.</summary>
    internal DateTimeOffset PastVacancy(DateTimeOffset now) => now + TimeSpan.FromHours(questions.Casting.Read().VacancyHours) + TimeSpan.FromDays(1);

    /// <summary>A role holder's turn on a question (the casting's `turnMinutes`), read now.</summary>
    public TimeSpan Turn => TimeSpan.FromMinutes(questions.Casting.Read().TurnMinutes);

    public Task<bool> WithdrawAsync(Asked asked, Actor asker, CancellationToken ct) => Moved(() => questions.WithdrawAsync(asked, asker, ct));

    /// <summary>The seats the home's `casting.json` holds, for the port that answers them.</summary>
    internal Casting Casting => questions.Casting;


    public Gate Access => policy;

    /// <summary>A press on a question's row, yes as pass, no as refused (made red where Work answers a check, from any channel). A grant (offered only on a permission ask a rule may name; <see cref="Policy.Grant"/>) is a yes, then writes its rules,
    /// one a line of the card's field as root left it (the suggestions where it says none; five at most), each answered allow or, for an always, by the role its verb names: *always* at the scope it names, *this session* and a time at the ask's own place,
    /// keyed to the asking session or ending at the time. An allow broader than any suggestion is said on the card, never refused; a grant its answerer may not set (a loosening of a pattern act is root's alone, D401) is refused as that, before the answer stands.</summary>
    async Task<Words?> PressQuestion(Row row, Press press, CancellationToken ct)
    {
        var grant = Policy.Parse(press.Verb);
        if (grant is null && press.Verb is not ("yes" or "no")) return WorkWords.Say(WorkWords.RefusedVerb);   // never read as a "no"
        try
        {
            var id = new QuestionId(row.Id["question/".Length..]);
            if (press.By is not { } by) return WorkWords.Say(WorkWords.RefusedPermission, ("act", Acts.Answer));   // the permission to answer is judged once, where the answer is made
            List<Rule> rules = [];
            if (grant is not null && QuestionOf(id.Value)?.Asked is { Suggestion: { } s } asked)
            {
                var session = grant.Session ? OpenSession(asked.AskerActor) ?? throw WorkWords.Refuse("that session is not open", WorkWords.RefusedVerb) : null;
                var typed = press.Payload is { ValueKind: JsonValueKind.Object } p && p.TryGetProperty(WorkRows.PatternField, out var v) ? v.GetString() : null;
                var lines = (typed ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                var scopes = Policy.Scopes(Casting.Normalize(asked.Place));
                var place = (grant.Scope is null ? scopes[0] : scopes.Single(x => x.Scope == grant.Scope)).Place;   // a session's or a time's grant holds at the ask's own place
                var until = grant.Minutes is { } minutes ? clock.Now.AddMinutes(minutes) : (DateTimeOffset?)null;
                if (lines.Length > Suggestion.Most)   // never cut short in silence: nothing is answered
                    throw WorkWords.Refuse($"at most {Suggestion.Most} rules at once", WorkWords.RuleMany, ("most", $"{Suggestion.Most}"), ("count", $"{lines.Length}"));
                rules = s.Act is { } held ? [new Rule(s.Role, held, null, place, null, Effect.Allow, null, clock.Now, by.Id, Until: until, Session: session)]   // a held act's grant is the role's allow at the place
                    : [.. (lines.Length > 0 ? lines : s.Patterns).Select(Policy.Checked)
                    .Select(pattern => new Rule(s.Role, Call.Run, pattern, place, null, grant.Role is null ? Effect.Allow : Effect.Ask, grant.Role, clock.Now, by.Id, Until: until, Session: session))];
            }
            if (grant is { Scope: null })   // a grant that ends adds beside what stands: an always already there is enough, a restriction would outlast it
            {
                var standing = policy.Standing().Rules;
                if (rules.Any(r => standing.FirstOrDefault(x => Gate.Key(x) == Gate.Key(r)) is { Effect: not Effect.Allow })) return WorkWords.Say(WorkWords.RefusedVerb);
                rules = [.. rules.Where(r => standing.FirstOrDefault(x => Gate.Key(x) == Gate.Key(r)) is not { Until: null, Session: null })];
            }
            foreach (var rule in rules)   // before the answer stands, so a yes is never given half
                if (policy.WhyNot(by, rule) is { } why) return why == Refusal.Wider ? WorkWords.WiderWords(rule.Role) : WorkWords.Say(WorkWords.RefusedPermission, ("act", Acts.Grant));
            var outcome = press.Verb != "no" ? Outcome.Pass : Outcome.Refused;   // a no on a check is red where Work answers it, from any channel
            var broad = rules.Any(r => r is { Effect: Effect.Allow, Pattern: { } p } && Policy.Broad(p));
            await AnswerAsync(id, outcome, press.Verb, by, null, broad ? "broad" : null, ct);
            foreach (var rule in rules) await Policy.Written(policy.SetAsync(rule, by, ct));   // only once the answer stands; one a part
            return null;
        }
        catch (WorkRefusedException e) { return e.Reason; }
    }

    void EndClosedSessions()
    {
        var open = ledger.Sessions().Where(s => !s.Exited).Select(s => s.Id).ToHashSet();
        try { foreach (var session in policy.Standing().Rules.Select(r => r.Session).OfType<string>().Where(id => !open.Contains(id)).Distinct()) policy.EndAsync(session).GetAwaiter().GetResult(); }
        catch (Exception e) when (e is IOException or TimeoutException) { }   // the next start sweeps again
    }

    /// <summary>The session of an actor, where the ledger holds it open: the one a grant for this session is keyed to (an asker whose session never ends has none).</summary>
    string? OpenSession(string? actor) => actors.Get(actor ?? "")?.Session is { } id && Folded().Sessions.Any(s => s.Id == id && !s.Exited) ? id : null;

    /// <summary>The roles that may review a permission ask at a place: those cast there or above, but the builder's own and the roles that answer no act.</summary>
    IReadOnlyList<string> Reviewers(string? place) => [.. questions.Casting.Read().Rows
        .Where(r => Casting.Normalize(place) is var at && (at == r.Place || at.StartsWith(r.Place + "/", StringComparison.Ordinal)))
        .Select(r => r.Role).Except([CastRoles.Builder, Panel.Role, "assistant"]).Distinct().Order(StringComparer.Ordinal)];

    internal bool Seated(string role, string place) => questions.Seated(role, place);

    /// <summary>The ledger's saids and sessions, read once per change and shared by the two kinds of rows built from them.</summary>
    (IReadOnlyList<SaidState> Saids, IReadOnlyList<SessionState> Sessions) Folded()
    {
        lock (foldGate) return folded ??= ledger.Read();
    }

    readonly object foldGate = new();
    (IReadOnlyList<SaidState> Saids, IReadOnlyList<SessionState> Sessions)? folded;

    /// <summary>A write to the ledger: the saids and sessions are read again, once, and the questions with them (the saids among those).</summary>
    async Task<T> Changed<T>(Func<Task<T>> write)
    {
        var result = await write();
        lock (foldGate) folded = null;
        sessions.Refresh();
        RefreshQuestions();
        return result;
    }

    Task<T> Changed<T>(Func<T> write) => Changed(() => Task.FromResult(write()));

    async Task Changed(Func<Task> write) => await Changed<object?>(async () => { await write(); return null; });

    /// <summary>A write to the questions alone: the saids and sessions stand as they were.</summary>
    async Task<T> Moved<T>(Func<Task<T>> write)
    {
        var result = await write();
        RefreshQuestions();
        return result;
    }

    async Task Moved(Func<Task> write) => await Moved<object?>(async () => { await write(); return null; });
}
