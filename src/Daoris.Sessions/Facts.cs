using Asked = Daoris.Work.Asked;
using System.Text.Json.Serialization;

namespace Daoris.Sessions;

/// <summary>One fact of a session's log; nothing else about a session is stored, its state is the fold of these. A word is kept (`Said`) before
/// anyone is told it was said, marked `Sending` before it is said and `Delivered` once saying it succeeded: a `Sending` with neither
/// `Delivered` nor `Unsent` after it is uncertain, and is never said again unasked.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(Started), "started")]
[JsonDerivedType(typeof(PartOpened), "part-opened")]
[JsonDerivedType(typeof(PartTier), "part-tier")]
[JsonDerivedType(typeof(PartMode), "part-mode")]
[JsonDerivedType(typeof(PartNoted), "part-noted")]
[JsonDerivedType(typeof(Handing), "handing")]
[JsonDerivedType(typeof(MoveFailed), "move-failed")]
[JsonDerivedType(typeof(Said), "said")]
[JsonDerivedType(typeof(Sending), "sending")]
[JsonDerivedType(typeof(Delivered), "delivered")]
[JsonDerivedType(typeof(Unsent), "unsent")]
[JsonDerivedType(typeof(Withdrawn), "withdrawn")]
[JsonDerivedType(typeof(Reworded), "reworded")]
[JsonDerivedType(typeof(Hastened), "hastened")]
[JsonDerivedType(typeof(Finishing), "finishing")]
[JsonDerivedType(typeof(TurnStopped), "turn-stopped")]
[JsonDerivedType(typeof(TurnEnded), "turn-ended")]
[JsonDerivedType(typeof(Spoke), "spoke")]
[JsonDerivedType(typeof(Settled), "settled")]
[JsonDerivedType(typeof(PartEnded), "part-ended")]
[JsonDerivedType(typeof(Submitted), "submitted")]
[JsonDerivedType(typeof(Requested), "requested")]
[JsonDerivedType(typeof(Waits), "waits")]
[JsonDerivedType(typeof(Retrying), "retrying")]
[JsonDerivedType(typeof(Replied), "replied")]
[JsonDerivedType(typeof(Stopped), "stopped")]
[JsonDerivedType(typeof(Released), "released")]
[JsonDerivedType(typeof(LandedOn), "landed-on")]
[JsonDerivedType(typeof(Closed), "closed")]
[JsonDerivedType(typeof(LandedFiles), "landed-files")]
[JsonDerivedType(typeof(Tidied), "tidied")]
[JsonDerivedType(typeof(SaidDone), "said-done")]
[JsonDerivedType(typeof(Called), "called")]
public abstract record SessionFact;

/// <summary>The session as opened (its repository; its id and branch are the log's name, its title, brief and words are the ledger's) and the copy it took: its path goes to the
/// builder, never to a row. Base is the commit the copy stood on, which is not the builder's work; Line is the repository's line it took the copy on, which its tidy reads. Standing
/// is the one field of a session's kind: a conversation with no repository, copy, ledger session or landing, whose owner gives its role, folder, tools and brief each start (<see cref="StandingSession"/>); its other fields are empty.</summary>
public sealed record Started(string Repo, string Base,
    string CopyId, string CopyPath, string Agent, string Line, bool Standing = false) : SessionFact;
/// <summary>Access is what the agent's asks came to in the mode it reported once open (asks, full, readonly, own, review; unreported where it named none or its open failed), Mode that mode's
/// own id, and PreAllowed whether its own settings allow some acts without asking.</summary>
public sealed record PartOpened(int Part, string Agent, string Account, string AccountId, string Conversation, string Why, string? Actor = null, string? Access = null,
    string? Mode = null, bool PreAllowed = false) : SessionFact;
/// <summary>A hand-over to this agent is asked for and waits for the turn that runs to end; a part opening clears it.</summary>
public sealed record Handing(string Agent) : SessionFact;
/// <summary>Opening the next part failed; the session waits to place it, and the look tries again after a backoff counted from this fact.</summary>
public sealed record MoveFailed(string Why, string? NoAccountOf = null) : SessionFact;   // NoAccountOf: the agent none of whose accounts was ready
/// <summary>The tier that actually ran, as the agent acknowledged it.</summary>
public sealed record PartTier(int Part, string? Ran) : SessionFact;
/// <summary>The mode the part's agent said it runs in after it opened, kept as <see cref="PartOpened"/> keeps the one it opened in.</summary>
public sealed record PartMode(int Part, string Access, string Mode, bool PreAllowed) : SessionFact;
/// <summary>A word the part's agent door had for root as it ran (Codex preparing its Windows sandbox), by its catalogue key: a step of the story, changing nothing.</summary>
public sealed record PartNoted(int Part, string Key) : SessionFact;
/// <summary>Key names where a word came from (a red's answer), so a replay of that source adds it once. Red is the requirement a word Delivery relays is about;
/// Rest the file that keeps the whole of its findings past their bound, which the builder is told and no row shows; Commit the candidate it is about.</summary>
public sealed record Said(int Word, string Words, Level Level, string By, string? Key, string? Red = null, string? Rest = null, string? Commit = null, string? Place = null) : SessionFact;
public sealed record Sending(int Word) : SessionFact;
public sealed record Delivered(int Word) : SessionFact;
/// <summary>Saying the word failed: it is held again, for the next turn's end.</summary>
public sealed record Unsent(int Word) : SessionFact;
/// <summary>Root took a held word back before it was said; it is never said.</summary>
public sealed record Withdrawn(int Word) : SessionFact;
/// <summary>Root changed what a held word says.</summary>
public sealed record Reworded(int Word, string Words) : SessionFact;
/// <summary>Root sent a held word now: it is raised to `now`, and goes as any word of theirs at that level does.</summary>
public sealed record Hastened(int Word) : SessionFact;
/// <summary>Root (By, their actor) asked the builder to finish: Daoris's own words, held as word Word for the end of the turn, which they never start.</summary>
public sealed record Finishing(int Word, string By) : SessionFact;
/// <summary>Root (By, their actor) stopped the part's turn: the part ends, nothing is told, and the session waits for their next word. The turn counts toward no streak.</summary>
public sealed record TurnStopped(int Part, string By) : SessionFact;
/// <summary>Written before anything else is done with the turn. Last is the part's last message of it, built from its chunks and bounded; Rest the file that
/// keeps the whole where it was longer; Used what its agent reported the turn spent.</summary>
public sealed record TurnEnded(int Part, string Last, Spent? Used = null, string? Rest = null) : SessionFact;
/// <summary>One whole message of a standing session's agent, written as it ends (a call or the turn's end closes it): Text bounded at the turn's last-message bound, Rest the file that keeps the
/// whole where it was longer. The tier that ran is the part's (<see cref="PartTier"/>, which the agent reports at a turn's end, after the turn's messages): the rows read each message's from it.
/// A builder's session keeps only each turn's last message (<see cref="TurnEnded"/>).</summary>
public sealed record Spoke(int Part, string Text, string? Rest = null) : SessionFact;
/// <summary>The turn's end was dealt with: the head read, a new commit submitted, the decision acted on.</summary>
public sealed record Settled(int Part) : SessionFact;
/// <summary>Words is what the agent said of a provider failure that passes, bounded: the next try is told it. Used is what a turn the part ended in
/// (or a result that came after its turn's end) spent and no TurnEnded holds.</summary>
public sealed record PartEnded(int Part, string How, string? Words = null, Spent? Used = null) : SessionFact;
/// <summary>Tokens as a session keeps them, a record of its own (the part's pump maps the agent's to it, so a name changed there never changes what a session
/// stored): new input (what was written to the cache included), input read from the cache, output, and by model where the agent split them.</summary>
public sealed record Spent(long Input, long Cached, long Output, IReadOnlyDictionary<string, Spent>? ByModel = null)
{
    /// <summary>Two turns' tokens summed, by model too: Daoris sums a part's turns, since no agent reports a session total.</summary>
    public Spent Plus(Spent other) => new(Input + other.Input, Cached + other.Cached, Output + other.Output, ByModel is null && other.ByModel is null ? null
        : (other.ByModel ?? new Dictionary<string, Spent>()).Aggregate(new Dictionary<string, Spent>(ByModel ?? new Dictionary<string, Spent>()), (sum, m) =>
        {
            sum[m.Key] = sum.TryGetValue(m.Key, out var had) ? had.Plus(m.Value) : m.Value;
            return sum;
        }));
}
public sealed record Submitted(string Commit) : SessionFact;
/// <summary>A call Daoris served the session's builder: a tool over its connection (`ask`, `ask_part`, `say`, and Daoris's own tools; Asked the words it was given, an own
/// tool's arguments worded with no machine path, its `description` first where it gave one), or a permission ask the ruler put to a
/// role's holder or root (Verdict `role:&lt;role&gt;` or `root`), as its tool and the places it names as the window may show them (Asked; never its raw
/// arguments). Outcome and Words are the answer (a `say` told is a pass; an own tool's output as rows show it, folded), By the actor that settled it, Tier the tier that ran,
/// Request the bus request of a `say`'s question, Requests the bus requests its question opened, Reason the catalogue key of why Daoris refused it with nothing asked (its Outcome `Refused`), Why the copy's own words
/// where Copies refused an own tool, Opener the tool call a helper was started by where a helper asked (tracing only), Question a `say`'s own question, whose answer the session tells its builder, Rule the id of the rule its answer made (From now on, Never). An ask a rule allows writes none: the session counts it by tool.</summary>
public sealed record Called(string Tool, string Asked, Daoris.Kernel.Outcome? Outcome = null, string? Words = null, string? Verdict = null, string? By = null, string? Tier = null, IReadOnlyList<string>? Requests = null, string? Reason = null,
    string? Question = null, Daoris.Kernel.Rows.Words? Why = null, string? Request = null, string? Opener = null, string? Rule = null) : SessionFact;
/// <summary>The session asked: Topic is `grant` (a builder's permission ask put to root: the session needs them until it is answered or its part ends), `stall` (the
/// supervisor, about a streak of commitless turns, a new commit ends it; Until when the wait on it reaches root), `place` (the supervisor, about a part that could
/// not be opened) or `transient` (the supervisor, about a provider that kept failing: the session reads its answer). Question is Work's question and Request the bus request it
/// opened, which the session reads the reply of again after a restart; null where nobody is seated to be asked.</summary>
public sealed record Requested(string Topic, string? Question = null, DateTimeOffset? Until = null, string? Request = null) : SessionFact;
/// <summary>The session took the answer to a question it asked, written before the session acts on it: after the transient tries, a yes is another round and anything else (a no, no
/// answer by its deadline) leaves the session to root. A grant's is written when it is answered.</summary>
public sealed record Replied(string Question, Daoris.Kernel.Outcome Outcome) : SessionFact;
/// <summary>Why the session waits on someone: `ended:&lt;kind&gt;` or `fault:&lt;why&gt;`. Cleared when a turn begins.</summary>
public sealed record Waits(string Why) : SessionFact;
/// <summary>A part ended on a provider failure that passes: the try numbered Try (from one) goes in this conversation at At. A turn that ends ends the count.</summary>
public sealed record Retrying(int Part, int Try, DateTimeOffset At) : SessionFact;
/// <summary>Why the session stopped: Said, where its landing's stop gave the reason in the catalogue's words, is what the story says; else the reason as written. Unchanged: the
/// root's Finish of a session that changed nothing, which ends it Done with nothing to land; By is the actor whose press it was, whom Work checks at the close.</summary>
public sealed record Stopped(string Reason, Daoris.Kernel.Rows.Words? Said = null, string? By = null, string? Actor = null) : SessionFact;
/// <summary>The builder said, through its `done` tool, that its ask needs no commit, and why: no word asks it to commit after.</summary>
public sealed record SaidDone(string Why) : SessionFact;
/// <summary>A stopped session's landing is stopped, its copy returned and its ledger session declined.</summary>
public sealed record Released : SessionFact;
/// <summary>The landing put the candidate on the line at this tip; the session is not closed until Closed. Before is the line's tip before it landed, where the
/// landing knows it.</summary>
public sealed record LandedOn(string Tip, string Line, string Candidate, string? Before = null) : SessionFact;
/// <summary>What the landing brought to the line, read from the commits once it landed (the line before it to after): the Changes pane once the copy is returned.</summary>
public sealed record LandedFiles(string Commit, string Message, IReadOnlyList<LandedChange> Files) : SessionFact;
/// <summary>A file a landing changed, as the session keeps it: its path (a rename `old → new`), the lines added and removed, or that it is binary.</summary>
public sealed record LandedChange(string Path, int Added, int Removed, bool Binary);
/// <summary>The session returned its copy, landed or stopped, and what Daoris made for it was tidied (or git would not): a session found over without it is watched
/// again. Kept names the session's branches that stay, holding work that is not on the line.</summary>
public sealed record Tidied(IReadOnlyList<string>? Kept = null) : SessionFact;
/// <summary>The session closed Done on this landed tip.</summary>
public sealed record Closed(string Tip) : SessionFact;
/// <summary>One thing the session asked, as its state keeps it: Open until answered, superseded or ended by what came after; Outcome the answer it took.</summary>
public sealed record Ask(string Kind, string? Question, DateTimeOffset? Until, bool Open = true, Daoris.Kernel.Outcome? Outcome = null, string? Request = null);

/// <summary>A part as its facts leave it; Used is what its turns spent, summed (null where its agent reported none).</summary>
internal sealed record PartView(int Id, string Agent, string Account, string AccountId, string Conversation, string Why, DateTimeOffset At, string? Tier, string? Ended, DateTimeOffset EndedAt, string? Actor = null, string? EndedWords = null, string? Access = null,
    Spent? Used = null, string? Mode = null, bool PreAllowed = false);
internal enum Phase { Held, Sending, Delivered, Withdrawn }
internal sealed record WordView(int Id, string Words, Level Level, string By, string? Key, Phase Phase, string? Place = null);
/// <summary>A turn's last message as its turn kept it, and the file that keeps the whole where it was longer, which only the builder's brief names.</summary>
internal sealed record TurnView(int Part, string Last, string? Rest = null);

/// <summary>A session as its facts leave it. Streak counts the turns that ended with no commit while the landing waits on the build: nothing submitted yet, or a
/// red said about the last submit since it (Redded); a commit ends it, and so ends the ask made for it (`Asked`), whose wait reaches root at AskedUntil. Says
/// are the questions the builder's `say` opened, in order. StoppedTurn is the part whose turn root stopped, until a part opens;
/// Woken that a word of theirs came after it. Since is the last fact's moment; StateSince the moment the session came to stand where it stands. Faults
/// counts the faults in a row since the session last moved on (a part opened, a turn settled, a word delivered, a commit submitted, the end), FaultAt the
/// last one's moment: the fault's timer is read from them. Calls counts the calls Daoris served its builder.</summary>
internal sealed record SessionState(
    Started Started, IReadOnlyList<PartView> Parts, IReadOnlyList<WordView> Words, IReadOnlyList<TurnView> Turns, bool Running,
    string? Submitted, int Streak, int? Unsettled, string? Waits, string? HandingTo, string? Stopped, bool Released, LandedOn? Landing, string? Tip,
    int Failures, string? FailedWhy, DateTimeOffset? FailedAt, IReadOnlyList<Ask> Asks,
    int Tries, DateTimeOffset? RetryAt, DateTimeOffset Since, int? StoppedTurn = null, bool Woken = false, DateTimeOffset StateSince = default,
    int Faults = 0, DateTimeOffset? FaultAt = null, int Calls = 0,
    bool Redded = false, LandedFiles? Work = null, IReadOnlyList<Asked>? Says = null, bool Tidied = false,
    string? UnchangedBy = null, bool SaidDone = false, IReadOnlyList<string>? Kept = null, string? StoppedBy = null, string? FailedAgent = null)
{
    /// <summary>Whether a turn's end is owed a commit: a standing session owes none, and a builder owes none once it said its ask needs none. The one fact the decider reads for it.</summary>
    public bool Owes => !SaidDone && !Started.Standing;
    public bool Changed => Work is not null;
    Ask? Last(string kind) => Asks.LastOrDefault(a => a.Kind == kind);
    /// <summary>Where the wait on the supervisor about a stall stands: `supervisor` while it is asked, `nobody` where none is seated.</summary>
    public string? Asked => Last("stall") is { Open: true } a ? a.Question is null ? "nobody" : "supervisor" : null;
    public DateTimeOffset? AskedUntil => Last("stall") is { Open: true } a ? a.Until : null;
    public bool PlaceAsked => Last("place") is { Open: true };
    /// <summary>The wait on the supervisor about a spent provider: `supervisor` until it answers, `root` once the answer was not a yes; none once a turn ended well or a yes came.</summary>
    public string? TransientAsk => Last("transient") is { } t && (t.Open || t.Outcome is not null and not Daoris.Kernel.Outcome.Pass) ? t.Question is null ? "nobody" : t.Open ? "supervisor" : "root" : null;
    public Asked? TransientQuestion => Last("transient") is { Open: true, Question: { } q, Request: { } r } ? new Asked(q, r) : null;
    /// <summary>The questions root is asked for a builder's permission, still open.</summary>
    public IReadOnlyList<string> RootAsks => [.. Asks.Where(a => a.Kind == "grant" && a.Open).Select(a => a.Question!)];
    /// <summary>Text as the builder is told it: where the whole is in a file, that file named after it. No row shows the file.</summary>
    public static string WithRest(string text, string? rest) => rest is null ? text : $"{text}\n[The rest is in the file {rest}]";
    /// <summary>The key of the word that tells the builder a `say`'s answer, and that word's story line (`lines.story.heard.root`).</summary>
    public static string HeardKey(string who, string question) => $"heard.{who}/{question}";
    /// <summary>The builder's `say` questions whose answer it was not told yet.</summary>
    public IEnumerable<Asked> OpenSays => (Says ?? []).Where(q => !Words.Any(w => w.Key?.EndsWith("/" + q.Value, StringComparison.Ordinal) == true && w.Key.StartsWith("heard.", StringComparison.Ordinal)));
    public PartView? Open => Parts.LastOrDefault(p => p.Ended is null);
    /// <summary>The builder has nothing to do: no part is open, the session is not over, and the last part ended `Parked` (its process ended at the turn's settle); a word wakes it.</summary>
    public bool Parked => Open is null && !Over && Parts.LastOrDefault() is { Ended: "Parked" };
    public IReadOnlyList<WordView> Pending => [.. Words.Where(w => w.Phase == Phase.Held)];
    /// <summary>The held words a speaker may still send now, change or take back: their own, at the end of the turn.</summary>
    public IReadOnlyList<WordView> Queued => [.. Pending.Where(w => !SessionManagerOptions.Own(w.By) && w.Level == Level.Ordinary)];
    /// <summary>The held words of Daoris's own that a standing session is offered to take back (the end of a session it opened): root may remove one, never change it. A builder's held replies are not offered: removing one would keep it from ever hearing them.</summary>
    public IReadOnlyList<WordView> Told => [.. Pending.Where(w => w.By == "lines" && w.Key?.StartsWith(EndedKey, StringComparison.Ordinal) == true)];
    public bool Finishing => Pending.Any(w => w.Key == FinishKey);
    public const string FinishKey = "finish", EndedKey = "ended/";

    /// <summary>Where the session stands, as far as its row's state and wait go: what moves StateSince.</summary>
    string Stand => string.Join('|', Tip is null, Stopped is null, RootAsks.Count, Waits, TransientAsk, Running, Words.Count(w => w.Phase == Phase.Sending), Asked, StoppedTurn, Failures > 0);
    public IReadOnlyList<WordView> Uncertain => [.. Words.Where(w => w.Phase == Phase.Sending)];
    /// <summary>The last part ended on a provider failure that passes and nothing is open (and no later open failed): a try is owed, decided from this alone.</summary>
    public PartView? TransientEnd => Open is null && Failures == 0 && Parts.LastOrDefault() is { Ended: "Transient" } last ? last : null;
    public bool Over => Stopped is not null || Tip is not null;

    /// <summary>The supervisor's questions the session waits on no more: one it read the answer of, one a commit, a turn that ended well or a part opened superseded, every one
    /// once the session is over, every `say` once the session lands. The session withdraws each, which does nothing to one answered.</summary>
    public IEnumerable<Asked> Unwanted => Asks.Where(a => a.Kind != "grant" && a.Question is not null && a.Request is not null && (Over || !a.Open)).Select(a => new Asked(a.Question!, a.Request!))
        .Concat((Says ?? []).Where(_ => Over || Landing is not null));

    public static SessionState Of(IEnumerable<(DateTimeOffset At, SessionFact Fact)> facts) =>
        facts.Aggregate((SessionState?)null, (state, entry) => Step(state, entry.At, entry.Fact)) ?? throw new InvalidOperationException("a line's log starts with the session it took");

    /// <summary>The state once <paramref name="fact"/> is written after those <paramref name="state"/> folds (null before the session's first fact): a log's fold is the steps of its facts, so a session folds each fact once, as it is written.</summary>
    public static SessionState? Step(SessionState? state, DateTimeOffset at, SessionFact fact)
    {
        {
            if (fact is Started started) return new SessionState(started, [], [], [], false, null, 0, null, null, null, null, false, null, null, 0, null, null, [], 0, null, at, StateSince: at);
            if (state is null) return null;
            var stood = state.Stand;
            state = (fact switch
            {
                PartOpened p => state with
                {
                    Parts = [.. state.Parts, new PartView(p.Part, p.Agent, p.Account, p.AccountId, p.Conversation, p.Why, at, null, null, at, p.Actor, null, p.Access, Mode: p.Mode, PreAllowed: p.PreAllowed)], Running = true, Waits = null, Failures = 0, FailedWhy = null, FailedAgent = null, FailedAt = null, RetryAt = null, Asks = Closing(state.Asks, "place"),
                    HandingTo = state.HandingTo == p.Agent ? null : state.HandingTo, StoppedTurn = null, Woken = false,
                },
                Requested r => state with { Asks = [.. state.Asks, new Ask(r.Topic, r.Question, r.Until, Request: r.Request)] },
                Replied r => state with
                {
                    Asks = [.. state.Asks.Select(a => a.Question == r.Question ? a with { Open = false, Outcome = r.Outcome } : a)],
                    Tries = state.Last("transient")?.Question == r.Question && r.Outcome == Daoris.Kernel.Outcome.Pass ? 0 : state.Tries,
                    RetryAt = state.Last("transient")?.Question == r.Question && r.Outcome == Daoris.Kernel.Outcome.Pass ? null : state.RetryAt,
                },
                PartTier t => state with { Parts = [.. state.Parts.Select(p => p.Id == t.Part ? p with { Tier = t.Ran } : p)] },
                PartMode m => state with { Parts = [.. state.Parts.Select(p => p.Id == m.Part ? p with { Access = m.Access, Mode = m.Mode, PreAllowed = m.PreAllowed } : p)] },
                Said s => state with
                {
                    Words = [.. state.Words, new WordView(s.Word, WithRest(s.Words, s.Rest), s.Level, s.By, s.Key, Phase.Held, s.Place)], Woken = state.Woken || state.StoppedTurn is not null && !SessionManagerOptions.Own(s.By),
                    Redded = state.Redded || s.By == "delivery" && s.Red != Daoris.Delivery.Delivery.RootStop && (s.Commit is null || s.Commit == state.Submitted),   // root's stop counts toward no streak: the builder waits for their word   // a red about a candidate since replaced marks nothing
                },
                Finishing f => state with { Words = [.. state.Words, new WordView(f.Word, Session.FinishWords, Level.Ordinary, "lines", FinishKey, Phase.Held)] },
                Hastened h => state with { Words = [.. state.Words.Select(w => w.Id == h.Word ? w with { Level = Level.Now } : w)], Woken = state.Woken || state.StoppedTurn is not null },
                TurnStopped t => state with { StoppedTurn = t.Part, Running = false, Woken = false },
                Sending s => state with { Words = Mark(state, s.Word, Phase.Sending), Running = state.Open is not null, Waits = null },   // a turn runs only in an open part: words sent to one not yet opened run nothing
                Delivered d => state with { Words = Mark(state, d.Word, Phase.Delivered) },
                Withdrawn w => Rested(state with { Words = Mark(state, w.Word, Phase.Withdrawn) }),
                Reworded r => state with { Words = [.. state.Words.Select(w => w.Id == r.Word ? w with { Words = r.Words } : w)] },
                Unsent u => state with { Words = Mark(state, u.Word, Phase.Held), Running = false },
                TurnEnded t when t.Part == state.StoppedTurn => state,   // the end of a turn root stopped: it counts toward nothing
                TurnEnded t => state with
                {
                    Running = false, Turns = [.. state.Turns, new TurnView(t.Part, t.Last, t.Rest)], Unsettled = t.Part, Tries = 0, RetryAt = null, Asks = [.. state.Asks.Select(x => x.Kind == "transient" ? x with { Open = false, Outcome = null } : x)],   // a turn that ended well ends the episode, an answer taken or not
                    Streak = state.Submitted is null || state.Redded ? state.Streak + 1 : state.Streak,
                },
                Settled => state with { Unsettled = null, Waits = null },
                PartEnded e => state with { Running = false, Asks = Closing(state.Asks, "grant"), Parts = [.. state.Parts.Select(p => p.Id == e.Part ? p with { Ended = e.How, EndedAt = at, EndedWords = e.Words } : p)] },
                Submitted s => state with { Submitted = s.Commit, Streak = 0, Asks = Closing(state.Asks, "stall"), Redded = false, SaidDone = false },   // work to deliver: its later idle turns are nudged as any
                Retrying r => state with { Tries = r.Try, RetryAt = r.At, Waits = Session.TransientWait },
                MoveFailed f => state with { Failures = state.Failures + 1, FailedWhy = f.Why, FailedAgent = f.NoAccountOf, FailedAt = at },
                Waits w when w.Why.StartsWith("fault:", StringComparison.Ordinal) => state with { Waits = w.Why, Faults = state.Faults + 1, FaultAt = at },
                Waits w => state with { Waits = w.Why.Length == 0 ? null : w.Why },   // none: a wait that passed
                Handing h => state with { HandingTo = h.Agent },
                Called c => state with { Calls = state.Calls + 1, Says = c is { Tool: "say", Question: { } q, Request: { } r } ? [.. state.Says ?? [], new Asked(q, r)] : state.Says },
                Stopped s => state with { Stopped = s.Reason, Running = false, UnchangedBy = s.By, StoppedBy = s.Actor },
                Daoris.Sessions.SaidDone => state with { SaidDone = true },
                Daoris.Sessions.Released => state with { Released = true, Waits = null },
                LandedOn l => state with { Landing = l },
                Closed c => state with { Tip = c.Tip, Waits = null },
                LandedFiles f => state with { Work = f },
                Daoris.Sessions.Tidied t => state with { Tidied = true, Kept = t.Kept },
                _ => state,
            }) with { Since = at };
            // What a turn spent counts whatever came of it: a stopped turn's, and what a part's end holds.
            if (fact switch { TurnEnded { Used: { } u } t => (t.Part, u), PartEnded { Used: { } u } e => (e.Part, u), _ => default((int, Spent?)) } is (var spentBy, { } used))
                state = state with { Parts = [.. state.Parts.Select(p => p.Id == spentBy ? p with { Used = p.Used?.Plus(used) ?? used } : p)] };
            if (fact is PartOpened or Settled or Daoris.Sessions.Submitted or Delivered or Closed or Daoris.Sessions.Released) state = state with { Faults = 0 };   // the session moved on: a fault counts afresh
            if (state.Stand != stood) state = state with { StateSince = at };
            return state;
        }
    }

    /// <summary>A parked session whose wake waited to be placed, with no word left to tell and no hand-over asked, waits for a place no more.</summary>
    static SessionState Rested(SessionState state) =>
        state is { Parked: true, HandingTo: null, Waits: Session.PlaceWait } && state.Pending.Count == 0 ? state with { Waits = null } : state;

    /// <summary>The asks of a kind that stand open no longer: what ended them took no answer.</summary>
    static IReadOnlyList<Ask> Closing(IReadOnlyList<Ask> asks, string kind) => [.. asks.Select(a => a.Kind == kind && a.Open ? a with { Open = false } : a)];

    static IReadOnlyList<WordView> Mark(SessionState state, int word, Phase phase) =>
        [.. state.Words.Select(w => w.Id == word ? w with { Phase = phase } : w)];
}
