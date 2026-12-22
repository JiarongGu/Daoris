using System.Collections.Immutable;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

/// <summary>A session waiting on input may still hold a run or be parked (note 41).</summary>
public enum SessionState { Queued, Starting, Working, Acting, WaitingOnPerson, Done, Failed, Stopping, Stopped }

public sealed record OpenAct(long Seq, SessionFact.ActIntended Intent, string? Child = null);

public enum OfferOutcome { Taken, Deferred, Unconfirmed }

public sealed record Offer(int? Input, OfferOutcome? Outcome = null)
{
    internal bool Accepts(OfferOutcome next) => Outcome is null || Outcome == OfferOutcome.Unconfirmed && next == OfferOutcome.Taken;
}

/// <summary>A session as the fold of the facts written about it: its attempt and consumer, its role, its place and the cast
/// its start asked, its state and why, whether a run of it is resident, each opening, its entries and those waiting as a turn's input,
/// oldest first, its run, its turn and whether that turn is running, the acts it proposed that have no outcome yet, and the result it handed back.</summary>
public sealed record Session(string Id)
{
    /// <summary>The door by which a session ends, handing back its result.</summary>
    public const string HandBack = RuntimeProtocol.HandBackDoor;
    public const string Ask = RuntimeProtocol.AskDoor;
    public const string HelperStart = RuntimeProtocol.HelperDoor;
    /// <summary>The door by which an agent leaves the session's unfinished work to another cast of its role (<see cref="HandOffs"/>).</summary>
    public const string HandOver = RuntimeProtocol.HandOverDoor;

    public Parent? Parent { get; init; }
    internal long RequestedAt { get; init; }
    internal (SessionFact.Closed Fact, long Seq)? Close { get; init; }
    internal bool Ended => State is SessionState.Done or SessionState.Failed;
    internal bool Inactive => Ended || State is SessionState.Stopping or SessionState.Stopped;
    public bool CanRunCommand => !Inactive && !ReadOnly && Consumer != 0;
    public int Attempt { get; init; }
    public long Consumer { get; init; }
    internal bool Serves { get; init; }
    public ImmutableSortedDictionary<long, Question> Questions { get; init; } = ImmutableSortedDictionary<long, Question>.Empty;
    // A refused resend settles the question here, but the original request can still wait under its old maker.
    ImmutableList<string> RefusedKeys { get; init; } = [];
    internal IEnumerable<string> Withdrawals => Questions.Values.Select(q => q.Key).OfType<string>().Concat(RefusedKeys);
    public string Role { get; init; } = "";
    public Place Place { get; init; } = new();
    public string Folder { get; private init; } = "";
    internal bool Leased { get; private init; }
    internal sealed record Handover(Cast To, string Input, ImmutableArray<Cast> Worked);
    internal Handover? Handed { get; init; }
    internal IEnumerable<Cast> Workers => (Handed?.Worked ?? []).Concat(Runs.Where(r => r.Summary is null).Select(r => r.Cast));
    internal bool ReadOnly { get; private init; }
    internal ReaderCompletion? Reader { get; private init; }
    internal ImmutableArray<string> ReaderDoors { get; private init; } = [];
    internal ImmutableArray<string> ReaderMay { get; private init; } = [];
    internal ImmutableArray<string> Avoid { get; private init; } = [];
    public Cast? Asked { get; init; }
    public LimitState Limits { get; init; } = new();
    public SessionState State { get; init; }
    public int? ExitWaitRun { get; private init; }
    public bool ExitWait => ExitWaitRun.HasValue;
    public bool Resident { get; init; }
    internal ImmutableList<(SessionFact.RunOpening Fact, long Seq)> Launches { get; init; } = [];
    public ImmutableList<SessionFact.RunOpened> Runs { get; init; } = [];
    public ImmutableList<SessionFact.Trimmed> Compactions { get; init; } = [];
    internal SessionFact.RunOpened? Resume { get; init; }
    internal (Cast Cast, bool Pinned)? Selected => Limits.Moving is { } move ? (move.To, move.Pinned)
        : (Limits.Wait is not null || Parent is not null) && LastWork is { } work ? (work.Cast, work.Pinned) : null;
    internal bool Summarising => Resident && Runs.LastOrDefault()?.Summary is not null;
    internal bool OpeningWork { get; private init; }
    internal Entry? Summary { get; init; }
    public ImmutableList<Entry> Entries { get; init; } = [];
    bool StatusOnly { get; init; }
    public Entry EntryAt(int n) => n > 0 && n <= Entries.Count && Entries[n - 1].N == n
        ? Entries[n - 1] : Entries.First(e => e.N == n);
    public ImmutableList<int> Delivered { get; init; } = [];
    internal ImmutableList<int> Inputs { get; init; } = [];
    internal ImmutableList<int> Covered { get; init; } = [];
    ImmutableList<int>? BeforeGap { get; init; }
    ImmutableList<int>? BeforeDoor { get; init; }
    public ImmutableSortedDictionary<int, Offer> Offers { get; private init; } = ImmutableSortedDictionary<int, Offer>.Empty;
    public IEnumerable<int> OpenOffers => Offers.Where(p => p.Value.Outcome is null).Select(p => p.Key);
    public ImmutableList<int> Waiting { get; init; } = [];
    internal Entry? NextInput
    {
        get
        {
            if (Waiting.IsEmpty) return null;
            if (Limits.Wait is null) return EntryAt(Waiting[0]);
            return Waiting.Select(EntryAt).FirstOrDefault(e => e.Kind is Entry.Message or Entry.Reset);
        }
    }
    public int Run { get; init; }
    internal int LogicalRun => Resident ? Run : Run + 1;
    internal bool OwnsRun => Resident || ExitWait || !Launches.IsEmpty || State == SessionState.Stopping;
    (long? Re, string? Key) Stop { get; init; }
    // Keep the Stop fact's sequence through later openings. Recovery looks
    // up its admission to compare it with direct takes lacking an entry.
    internal long StoppedAt { get; private init; }
    internal bool Accepted(Kernel.Stored request) => Stop == (request.Seq, request.Message.Key);
    public int Turn { get; init; }
    public bool Turning { get; init; }
    internal SessionFact.Entered? TakenQuestion { get; init; }
    internal bool QuestionQueued => TakenQuestion is { } question && Waiting.Contains(question.Entry.N);
    internal string LastText { get; init; } = "";
    internal string? EndReason { get; init; }
    internal bool HeldByPerson { get; init; }
    internal IEnumerable<OpenAct> PendingActs => Open.Values.Where(a => a.Child is null);
    internal bool Busy => PendingActs.Any();
    internal bool HasChildren => Open.Values.Any(a => a.Child is not null);
    internal bool SettledFully => Ended && Open.IsEmpty;
    internal bool Idle => State == SessionState.WaitingOnPerson && !Turning && !Busy && !OpenOffers.Any();
    internal bool Parkable => Idle && Resident && NextInput is null;
    internal bool Listening => State == SessionState.WaitingOnPerson && NextInput is null;
    /// <summary>A retained wait after a wake is evidence only. Stop offering its
    /// time as soon as a message or timer owns the next attempt.</summary>
    public SessionFact.Waiting? LimitWait => Listening ? Limits.Wait : null;
    internal SessionFact.Waiting? ReadyWait => Idle ? LimitWait : null;
    internal bool NeedsConsumer => Serves || !Questions.IsEmpty || HasChildren || Limits.Wait is not null;
    internal bool CanRelease => !Resident && Listening && !NeedsConsumer && !Busy;
    public Report.Ran? Ran { get; init; }
    // A measurement can precede confirmation. Capacity follows the provider and model
    // across runs. A count must be at least as recent as the last completed turn.
    ImmutableDictionary<(string? Provider, string Model), (int Window, int Turn, SessionFact.Filled? Reading)> Windows { get; init; }
        = ImmutableDictionary<(string?, string), (int, int, SessionFact.Filled?)>.Empty;
    internal string? WorkModel { get; private init; }
    public SessionFact.Filled? Measurement => WorkModel is { } model
        && Windows.GetValueOrDefault((LastWork?.Provider, model)) is { Reading: { } reading } measured
        && reading.Run == Run && measured.Turn >= (Turning ? Turn - 1 : Turn) ? reading : null;
    public Report.Fill? Live => LiveFor(LogicalRun, LastWork?.Cast);
    internal Report.Fill? LiveFor(int run, Cast? cast) =>
        Limits.Moving is null && run == Run && cast == LastWork?.Cast ? Measurement?.Live : null;
    internal SessionFact.RunOpened? LastWork => Runs.LastOrDefault(r => r.Summary is null);
    internal int? LimitFor(Cast cast, int reserve, Card? card)
    {
        var model = LastWork?.Cast == cast ? WorkModel ?? cast.Model : cast.Model;
        return (model is not null && Windows.TryGetValue((cast.Provider, model), out var measured) ? measured.Window : card?.Resolve(model)?.Window) - reserve;
    }

    Session Compacted() => this with
    {
        Windows = Windows.ToImmutableDictionary(p => p.Key, p => (p.Value.Window, p.Value.Turn, (SessionFact.Filled?)null)),
        Resume = null,
    };
    public ImmutableList<string> Fragments { get; init; } = [];
    public ImmutableDictionary<ActId, OpenAct> Open { get; init; } = ImmutableDictionary<ActId, OpenAct>.Empty;
    public string? Result { get; init; }
    public string? Why { get; init; }
    internal string? PendingBrief { get; init; }
    public ImmutableArray<Lesson> Lessons { get; private init; } = [];
    internal string? Instructions { get; private init; }
    // Reserve 1 and 2 until the first prepare supplies the instructions.
    internal int NextNumber => Entries.IsEmpty ? (PendingBrief is null ? 1 : 3) : Entries[^1].N + 1;
    internal long QueuedAt { get; init; }
    internal int Cuts { get; init; }
    internal bool NeedsContinuation { get; private init; }

    /// <summary>A fact folded into the session it is about, the one before it (none before its start). An attempt's opening takes its attempt and its
    /// consumer onto the session already there, which keeps its entries, its runs and its turns, and no result an earlier attempt left pending. The brief,
    /// and a message not given to a running turn, wait as a turn's input. A continue takes up the cut turn ahead of them. A turn keeps what ran and its
    /// unfinished text until its end. An act is open from its intent until its outcome, whose result is an entry and which keeps a hand-back done as the session's result, which it
    /// closes with, or until it is cut off, its note an entry. The state is what `session.state` last told. No other fact moves it.</summary>
    public static Session Fold(Session? was, SessionFact fact, long seq = 0) => (was, fact) switch
    {
        (null, SessionFact.Requested r) => new Session(r.Session)
        {
            Role = r.Role, Place = r.Place, Folder = r.Folder, Leased = r.Lease is not null, Asked = r.Asked, PendingBrief = r.Brief,
            Parent = r.Parent, RequestedAt = seq, Limits = new(r.OnLimit), ReadOnly = r.ReadOnly, Avoid = r.Avoid,
            ReaderDoors = r.ReaderDoors, ReaderMay = r.ReaderMay, Lessons = r.Lessons,
        },
        ({ } s, SessionFact.Requested { Parent: { } parent } r) =>
            s.Settled(parent.Act, new(s.NextNumber, Entry.ActResult, r.Session), ActEnd.Done, child: r.Session),
        ({ } s, SessionFact.Opened o) => s with
        {
            Attempt = o.Attempt, Consumer = o.Consumer, Serves = o.Serves, Result = s.Close?.Fact.Result, Cuts = 0,
            Reader = s.ReadOnly ? new(o.Hashes?.Revision, o.Fallback, Interrupted: s.Reader?.Interrupted == true,
                Unclean: s.Reader?.Unclean == true) : null,
        },
        ({ } s, SessionFact.Entered e) => s.Enter(e.Entry, e.Turn) with { TakenQuestion = e.Entry.Kind == Entry.Question ? e : s.TakenQuestion },
        ({ } s, SessionFact.SteerReceipt receipt) => s.Settle(receipt.Entry, receipt.Outcome),
        ({ } s, SessionFact.Unconfirmed u) => s.Settle(u.Entry, OfferOutcome.Unconfirmed),
        ({ } s, SessionFact.RunOpening r) => s with { Launches = s.Launches.Add((r, seq)) },
        ({ } s, SessionFact.RunOpened r) => s.Opened(r),
        ({ Summarising: true } s, SessionFact.TurnStarted t) => s with { Turn = t.Turn, Turning = true, Summary = null },
        ({ } s, SessionFact.TurnStarted t) => s with
        {
            Turn = t.Turn, Turning = true, EndReason = null, LastText = "", NeedsContinuation = false,
            Waiting = s.Waiting.Remove(t.Input), Delivered = s.Delivered.Add(t.Input),
            Inputs = s.Inputs.Add(t.Input),
            HeldByPerson = s.HeldByPerson && !s.EntryAt(t.Input).FromPerson,
            // An early question stays held while the brief takes its turn.
            TakenQuestion = s.QuestionQueued || s.Continuing || s.Limits.Wait is not null
                || s.EntryAt(t.Input).Kind == Entry.Reset ? s.TakenQuestion : null,
            Limits = s.Limits.Start(s.EntryAt(t.Input).Kind == Entry.Reset || s.Turn == 0),
        },
        ({ } s, SessionFact.TurnRan r) => s.Observe(s.Refine(r.Ran, r.FullTier)),
        ({ } s, SessionFact.Filled f) => s.Summarising ? s : s with
        {
            // The driver's routing turn is absent from the wire. Replay has the session turn.
            Windows = s.Windows.SetItem((s.LastWork?.Provider, f.Live.Model), (f.Live.Window, s.Turn, f)),
        },
        ({ } s, SessionFact.Compacted) => s.Compacted() with { Covered = [] },
        ({ } s, SessionFact.Trimmed t) => s.Trim(t),
        ({ } s, SessionFact.Limited hit) => s with { Limits = s.Limits with { Reported = hit } },
        ({ } s, SessionFact.Waiting wait) => s with { Limits = s.Limits.Waiting(wait, seq) },
        ({ } s, SessionFact.Moved move) => s with
        {
            Limits = s.Limits.Move(move), Asked = move.Pinned ? move.To : move.To with { Account = null }, Resume = null,
            Handed = move.Back is not null || move.ByPerson ? null : s.Handed,
        },
        ({ } s, SessionFact.LimitChanged change) => s with { Limits = s.Limits with { OnLimit = change.OnLimit } },
        ({ } s, SessionFact.Used or SessionFact.AccountUsed or SessionFact.Malformed or SessionFact.Reported) => s,
        ({ } s, SessionFact.Streamed p) => s with { Fragments = s.Fragments.Add(p.Text) },
        ({ } s, SessionFact.ActIntended i) => s with { Open = s.Open.SetItem(i.Act, new(seq, i)) },
        ({ } s, SessionFact.ActEnded { Result.Kind: Entry.Answer } o) => s.Enter(o.Result) with { Open = s.Open.Remove(o.Act) },
        ({ } s, SessionFact.ActEnded o) => s.Settled(o.Act, o.Result, o.End, o.Question),
        ({ } s, SessionFact.QuestionSent a) => s with { Questions = s.Questions.SetItem(a.Question, s.Questions[a.Question] with { Key = a.Key }) },
        ({ } s, SessionFact.Answered a) => s.Enter(a.Input) with
        {
            Questions = s.Questions.Remove(a.Question),
            RefusedKeys = a.End == Kinds.Refused && s.Questions[a.Question].Key is { } key ? s.RefusedKeys.Add(key) : s.RefusedKeys,
        },
        ({ } s, SessionFact.CutOff c) => s.Settled(c.Act, c.Note, null),
        ({ } s, SessionFact.TurnEnded t) => s.Finish(t),
        ({ } s, SessionFact.Closed c) => s.CloseOffers() with
        {
            Result = c.Result, PendingBrief = null, Questions = s.Questions.Clear(), RefusedKeys = [],
            Close = (c, seq), Waiting = [],
        },
        ({ } s, SessionFact.RunWaiting w) => s with { ExitWaitRun = w.Run },
        ({ } s, SessionFact.RunClosed c) => s.CloseOffers() with
        {
            Resident = false, ExitWaitRun = null, Run = c.Run,
            Reader = s.Reader is null ? null : s.Reader with
            {
                // After a hand-back the runtime itself stops the run mid-turn. The provider's exit
                // then answers that stop, so only a known exit is required.
                Exit = c.Exit, Unclean = s.Reader.Unclean || !s.Resident || c.Run != s.Run || c.Cause != RunCause.Runtime
                    || (s.Reader.HandedBack ? c.Exit is null : c.Exit != 0),
            },
            Launches = s.Launches.RemoveAll(l => l.Fact.Run == c.Run),
            Cuts = c.Cause switch { RunCause.Death => s.Cuts + 1, RunCause.Lost => 0, _ => s.Cuts },
        },
        ({ } s, SessionFact.Became b) => s.Move(b, seq),
        _ => throw new InvalidOperationException($"{fact.Kind} needs a session started before it"),
    };

    /// <summary>Run the same queue and verb transitions for a session list. Keep the preview,
    /// pending inputs and current opening. Only a full fold can assemble the model window.</summary>
    public static Session FoldStatus(Session? was, SessionFact fact, long seq)
    {
        if (was != null && fact is SessionFact.Streamed or SessionFact.Trimmed or SessionFact.Malformed
            or SessionFact.Used or SessionFact.AccountUsed or SessionFact.Filled) return was;
        var next = Fold(was, fact, seq);
        var entries = next.Entries;
        if (entries.Count > 1 && (entries != was?.Entries || next.Waiting != was.Waiting || next.Offers != was.Offers))
        {
            var keep = next.Waiting.Concat(next.Offers.Keys).Append(entries[^1].N).ToHashSet();
            entries = entries.RemoveAll(e => !keep.Contains(e.N));
        }
        return next with
        {
            StatusOnly = true, Entries = entries, Runs = next.Resident ? [next.Runs[^1]] : [],
            Delivered = [], Covered = [], Inputs = [], BeforeGap = null, BeforeDoor = null,
            LastText = "", Summary = null, Resume = null,
        };
    }

    Session Move(SessionFact.Became change, long seq)
    {
        var next = this with
        {
            Stop = change is { State: SessionState.Stopping or SessionState.Stopped, Re: not null } ? (change.Re, change.StopKey) : Stop,
            StoppedAt = change.State is SessionState.Stopping or SessionState.Stopped ? Math.Max(seq, StoppedAt) : StoppedAt,
            State = change.State, Why = change.Why, QueuedAt = change.State == SessionState.Queued ? seq : 0,
            OpeningWork = OpeningWork && change.State is SessionState.Starting or SessionState.Queued,
        };
        if (next.Ended || change.State == SessionState.Stopped)
            next = next with { Limits = next.Limits.Cancel(), RefusedKeys = [], NeedsContinuation = false };
        if (next.Limits.Wait is not null && State is SessionState.Working or SessionState.Acting) return next;
        if (change.State == SessionState.Stopped)
            next = next with { Waiting = Waiting.RemoveAll(n => EntryAt(n).Kind is Entry.Continue or Entry.Reset) };
        if (change.State is SessionState.WaitingOnPerson or SessionState.Stopped && TakenQuestion is { } question)
            return next with
            {
                Waiting = next.Continuing ? next.Waiting.RemoveAt(0) : next.Waiting.Remove(question.Entry.N), TakenQuestion = null, Cuts = 0,
                Limits = next.Limits.Cancel(keepWake: !Listening || QuestionQueued), NeedsContinuation = false,
            };
        return next;
    }

    Session Opened(SessionFact.RunOpened opening)
    {
        var seed = opening.Window.SelectMany(span => span.Numbers()).ToImmutableList();
        return this with
        {
            Resident = true, Run = opening.Run, Runs = Runs.Add(opening), OpeningWork = false, ExitWaitRun = null,
            WorkModel = opening.Summary is not null || LastWork?.Cast == opening.Cast ? WorkModel : opening.Cast.Model,
            Limits = Limits.Open(opening),
            Resume = opening.Summary is null ? opening : null,
            Covered = opening switch
            {
                { Summary: not null } => Covered,
                { Seeded: true } => seed,
                { How: Opening.Warm } => Covered,
                _ => [],
            },
            BeforeGap = seed.Count < Delivered.Count ? seed : null,
        };
    }

    Session Trim(SessionFact.Trimmed change)
    {
        var next = this with { Compactions = Compactions.Add(change), OpeningWork = change.Step == "summary" };
        if (change.Dropped.IsEmpty) return next;
        var entries = Entries.ToBuilder();
        var replace = new Dictionary<int, int?>();
        foreach (var span in change.Dropped)
        {
            if (change.Head is { } length)
                entries.Add(Entries[span.First - 1].Head(length) with { N = span.Replacement!.Value, Reference = span.First });
            foreach (var n in span.Numbers()) replace[n] = span.Replacement;
        }
        int? RewriteNumber(int n) => replace.GetValueOrDefault(n, n);
        ImmutableList<int> Rewrite(ImmutableList<int> numbers) => [.. numbers.Select(RewriteNumber).OfType<int>().Distinct()];
        var delivered = Rewrite(Delivered);
        return next.Compacted() with
        {
            Entries = entries.ToImmutable(), Delivered = delivered,
            Covered = Covered == Delivered ? delivered : Rewrite(Covered),
            Offers = Offers.ToImmutableSortedDictionary(p => p.Key, p => p.Value.Input is { } input
                ? p.Value with { Input = RewriteNumber(input) } : p.Value),
            Inputs = change.Step == "summary" ? [.. Inputs.Select(n => replace.GetValueOrDefault(n) ?? n)] : Inputs,
        };
    }

    Session CloseOffers() => OpenOffers.Aggregate(this, (s, n) => s.Settle(n, OfferOutcome.Unconfirmed));

    Session Settle(int number, OfferOutcome? outcome)
    {
        if (outcome is null) return this with { Offers = Offers.Add(number, new(Inputs.LastOrDefault())) };
        if (!Offers.TryGetValue(number, out var offer) || !offer.Accepts(outcome.Value)) return this;
        var next = this with { Offers = StatusOnly ? Offers.Remove(number) : Offers.SetItem(number, offer with { Outcome = outcome }) };
        if (outcome == OfferOutcome.Deferred)
        {
            var before = Waiting.FindIndex(n => n > number && EntryAt(n).Kind == Entry.Message);
            return next with { Waiting = before < 0 ? Waiting.Add(number) : Waiting.Insert(before, number) };
        }
        if (StatusOnly || outcome == OfferOutcome.Unconfirmed) return next;
        // Receipts can arrive in reverse order, even during another turn.
        // Keep the steers together after their input, ahead of that turn's output.
        var anchor = offer.Input is { } input ? Delivered.IndexOf(input) : -1;
        var index = anchor < 0 ? Delivered.Count : anchor + 1;
        while (index < Delivered.Count && Delivered[index] < number && EntryAt(Delivered[index]).Kind == Entry.Message
            && !Inputs.Contains(Delivered[index])) index++;
        // The offer records acceptance even when a gap still precedes the steer.
        ImmutableList<int> Insert(ImmutableList<int> prefix) => index <= prefix.Count ? prefix.Insert(index, number) : prefix;
        return next with
        {
            Delivered = Insert(Delivered), Covered = Insert(Covered),
            BeforeGap = BeforeGap is null ? null : Insert(BeforeGap),
            BeforeDoor = BeforeDoor is null ? null : Insert(BeforeDoor),
        };
    }

    Session Observe(Report.Ran ran) => this with
    {
        Ran = ran, WorkModel = Summarising ? WorkModel : ran.Model ?? WorkModel,
    };

    Report.Ran Refine(Report.Ran evidence, bool fullTier) => evidence with
    {
        Account = evidence.Account ?? Ran?.Account,
        Model = fullTier ? evidence.Model : evidence.Model ?? Ran?.Model,
        Family = fullTier || evidence.Model is not null ? evidence.Family : Ran?.Family,
        Effort = fullTier ? evidence.Effort : evidence.Effort ?? Ran?.Effort,
    };

    Session Finish(SessionFact.TurnEnded end)
    {
        var cut = end.Reason == "cut";
        var after = (cut ? CloseOffers() : this) with
        {
            Turning = false, Ran = null, Fragments = [], Limits = Limits.Finish(end),
            Reader = Reader is null ? null : Reader with
            {
                Run = end.Run, Turn = end.Turn, Provider = end.Ran?.Provider, Model = end.Ran?.Model,
                Effort = end.Ran?.Effort, Family = end.Ran?.Family,
                Interrupted = Reader.Interrupted || !end.SuccessfulYield,
            },
            HeldByPerson = HeldByPerson || end.InterruptedBy == InterruptSource.Person,
        };
        if (Summarising) return after;
        return after with
        {
            Covered = end.Ran is null ? Covered : (cut ? BeforeDoor : null) ?? BeforeGap ?? Delivered,
            BeforeDoor = null,
            EndReason = cut || end.InterruptedBy == InterruptSource.Withdrawal ? null : end.Reason,
            TakenQuestion = (cut || end.Reason == "limited" || QuestionQueued) && !end.QuestionEnded ? TakenQuestion : null,
            NeedsContinuation = cut && !end.QuestionEnded && !Inactive,
            Cuts = cut ? Cuts : 0,
        };
    }

    Session Enter(Entry entry, int? turn = null)
    {
        var before = entry.Pinned ? Entries.FindIndex(e => e.N > entry.N) : -1;
        var next = this with
        {
            Entries = before < 0 ? Entries.Add(entry) : Entries.Insert(before, entry),
            HeldByPerson = HeldByPerson && !entry.FromPerson,
            // Only a committed agent move supplies this input. Its call alone never transfers responsibility.
            Handed = entry.Kind == Entry.Continue && Limits.Moving is { ByAgent: true } move
                ? new(move.To, entry.Text, Handed?.Worked ?? [])
                : Handed,
        };
        return (entry.Kind, turn) switch
        {
            (Entry.Summarise, _) => next,
            (Entry.Instructions, _) => next with { Instructions = entry.Text, Delivered = Delivered.Add(entry.N) },
            (Entry.Summary, _) => next with { Summary = entry, Fragments = [] },
            (Entry.Partial, _) when Summarising => next with { Fragments = [] },
            (Entry.Thought, _) when Summarising => next,
            (Entry.ActResult, _) when Summarising && entry.Act?.Run == Run => next,
            (Entry.Message, not null) => next.Settle(entry.N, null),
            (Entry.Brief, _) => next with { Waiting = Waiting.Insert(0, entry.N), PendingBrief = null },
            // Before the first run every wake releases the original brief. A message follows it in order.
            (Entry.Message, null) when Run == 0 && Limits.Wait is not null =>
                next with { Waiting = Waiting.Add(entry.N), Limits = Limits.Start(true) },
            (Entry.Message or Entry.Question or Entry.Answer, null) => next with { Waiting = Waiting.Add(entry.N) },
            (Entry.Reset, _) when Run == 0 && (Limits.Wait is not null || Limits.Moving is not null) =>
                next with { Limits = Limits.Start(true) },
            (Entry.Continue, _) when Run == 0 && Limits.Moving is not null => next,
            (Entry.Continue or Entry.Reset, _) => next with { Waiting = Waiting.Insert(0, entry.N) },
            _ => next with
            {
                Delivered = Delivered.Add(entry.N), Fragments = entry.Kind is Entry.Said or Entry.Partial ? [] : Fragments,
                LastText = entry.Kind == Entry.Said ? entry.Text : LastText,
            },
        };
    }

    internal bool InTurn(ActId act) => Resident && Turning && act.Run == Run && act.Turn == Turn;
    internal bool Receives(ActId act) => !Inactive && InTurn(act);

    Session Settled(ActId act, Entry entry, ActEnd? end, long? question = null, string? child = null)
    {
        var intent = Open[act].Intent;
        var handedBack = end == ActEnd.Done && intent.Door == HandBack
            && (!ReadOnly || Reader is { HandedBack: false } && (act.Run, act.Turn) == (Run, Turn));
        var call = new Call(intent.Class, intent.Door, intent.Input, end);
        var offered = intent.Door is not null && Receives(act);
        return Enter(entry with { Act = act, Call = call, QuestionId = question }) with
        {
            Open = child is null ? Open.Remove(act) : Open.SetItem(act, Open[act] with { Child = child }),
            Questions = question is { } id ? Questions.Add(id, Question.Read(intent.Input)) : Questions,
            BeforeDoor = BeforeDoor ?? (offered ? BeforeGap ?? Delivered : null),
            BeforeGap = BeforeGap ?? (end is null || intent.Door is not null && !offered ? Delivered : null),
            Result = handedBack ? intent.Input : Result,
            Reader = handedBack && Reader is not null ? Reader with { HandedBack = true } : Reader,
        };
    }

    public Window Assemble(Seeding seeding = Seeding.Native) => Window.Assemble(Entries, Delivered, seeding);

    internal SessionFact.TurnEnded EndTurn(string reason, string? detail = null) =>
        new(Id, Run, Turn, Ran, reason) { Detail = detail };

    internal bool Continuing => !Waiting.IsEmpty && EntryAt(Waiting[0]).Kind == Entry.Continue;
}
