using System.Collections.Immutable;
using System.Globalization;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

public sealed record OpenAct(long Seq, SessionFact.ActIntended Intent, string? Child = null);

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
    /// <summary>A helper works on its parent's role, permissions and cast. A colleague answers its parent under a role of its own.</summary>
    internal bool Borrows => Parent is not null && !Colleague;
    internal bool Colleague { get; private init; }
    /// <summary>Who asked for this session, whose words its brief carries unless <see cref="Sources"/> says more.</summary>
    public string? From { get; private init; }
    public ImmutableArray<Source> Sources { get; private init; } = [];
    internal string? Reads { get; private init; }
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
    /// <summary>Its folder is one Daoris made for it, since its start named none.</summary>
    internal bool Own { get; private init; }
    internal IEnumerable<Cast> Workers => Runs.Where(r => r.Summary is null).Select(r => r.Cast);
    internal bool ReadOnly { get; private init; }
    /// <summary>The line of another session it was opened from (note 92).</summary>
    public BranchPoint? Origin { get; private init; }
    /// <summary>Messages the person took back before any turn had them. They stay in the record and were never part of what was said.</summary>
    internal ImmutableHashSet<int> TakenBack { get; private init; } = [];
    /// <summary>It has not been given its instructions yet: the first prepare supplies them, ahead of a brief or of the lines it took along.</summary>
    internal bool Uninstructed => PendingBrief is not null || Origin is not null && Instructions is null && Attempt == 0;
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
    /// <summary>Where the changes to its window stood when the person asked for the room that is still to be made. None where nothing is asked.</summary>
    internal int? RoomAsked { get; private init; }
    public bool AwaitsRoom => RoomAsked is not null;
    /// <summary>The room asked for can be made now. A wait at a limit ends first, since a summary may need the same account.</summary>
    internal bool MakesRoom => RoomAsked is not null && Limits.Wait is null;
    /// <summary>It is shortening its context, by itself or since the person asked, and does no work of its own meanwhile.</summary>
    public bool Shortening => Summarising || MakesRoom && !Turning && !Inactive;
    internal SessionFact.RunOpened? Resume { get; init; }
    internal (Cast Cast, bool Pinned)? Selected => Limits.Moving is { } move ? (move.To, move.Pinned)
        : (Limits.Wait is not null || Borrows) && LastWork is { } work ? (work.Cast, work.Pinned) : null;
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
    ImmutableList<Shortening> Shortened { get; init; } = [];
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
    /// <summary>It has something to do before it waits for anyone again.</summary>
    public bool HasNext => NextInput is not null || MakesRoom;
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
    /// <summary>What the question in hand has to wait for, by the question or the session asked for it: 0 until its answer comes, then that entry's number
    /// until a turn has it. An answer given before would leave out what it was asked for.</summary>
    internal ImmutableDictionary<string, int> Needs { get; private init; } = ImmutableDictionary<string, int>.Empty;
    internal bool AnswerWaits => TakenQuestion is not null && !Needs.IsEmpty && AnswerGiven is null;
    /// <summary>The answer to the question in hand, handed back with its files where the conversation is the session's own and goes on after it (note 180).</summary>
    internal (int For, string Text, IReadOnlyList<KeptFile>? Files)? AnswerGiven => LastGiven is { } answer && answer.For == TakenQuestion?.Entry.N ? answer : null;
    (int For, string Text, IReadOnlyList<KeptFile>? Files)? LastGiven { get; init; }
    internal string LastText { get; init; } = "";
    internal string? EndReason { get; init; }
    /// <summary>The agent finished its own turn normally. A separate summary turn leaves this answer in place.</summary>
    public bool Replied => EndReason == "yielded" && !HeldByPerson;
    internal bool HeldByPerson { get; init; }
    internal IEnumerable<OpenAct> PendingActs => Open.Values.Where(a => a.Child is null);
    internal bool Busy => PendingActs.Any();
    internal bool HasChildren => Open.Values.Any(a => a.Child is not null);
    internal bool SettledFully => Ended && Open.IsEmpty;
    internal bool Idle => State == SessionState.WaitingOnPerson && !Turning && !Busy && !OpenOffers.Any();
    internal bool Parkable => Idle && Resident && !HasNext;
    internal bool Listening => State == SessionState.WaitingOnPerson && !HasNext;
    /// <summary>A retained wait after a wake is evidence only. Stop offering its
    /// time as soon as a message or timer owns the next attempt.</summary>
    public SessionFact.Waiting? LimitWait => Listening ? Limits.Wait : null;
    internal SessionFact.Waiting? ReadyWait => Idle ? LimitWait : null;
    internal bool NeedsConsumer => Serves || !Questions.IsEmpty || HasChildren || Limits.Wait is not null;
    internal bool CanRelease => !Resident && Listening && !NeedsConsumer && !Busy;
    public Report.Ran? Ran { get; init; }
    /// <summary>What the makers of its agents told of their windows.</summary>
    internal WindowReadings Readings { get; private init; } = new();
    /// <summary>The last count of the agent at work, also once its program has ended.</summary>
    public SessionFact.Filled? Measurement => Readings.Count is { } count ? new(Id, Run, count) : null;
    /// <summary>That count while the program it is of still holds the conversation.</summary>
    public Report.Fill? Live => Resident && Limits.Moving is null ? Readings.Count : null;
    internal SessionFact.RunOpened? LastWork => Runs.LastOrDefault(r => r.Summary is null);
    /// <summary>The cast that had the last turn of the work, kept where the run is long closed. A summary's is not one.</summary>
    internal Cast? AtWork { get; private init; }
    /// <summary>The turn that is running has given the work up with <see cref="HandOver"/>, so its last words are no answer to anybody.</summary>
    internal bool HandingOver { get; private init; }

    Session Compacted() => this with { Readings = Readings.Shortened(), Resume = null };
    public ImmutableList<string> Fragments { get; init; } = [];
    public ImmutableDictionary<ActId, OpenAct> Open { get; init; } = ImmutableDictionary<ActId, OpenAct>.Empty;
    internal bool OwnConversation => Parent is null && !Leased && !ReadOnly;
    bool KeepsOpen(int number)
    {
        var entry = EntryAt(number);
        return entry.KeepsOpen ?? entry.Kind is Entry.Message or Entry.Answer or Entry.Question;
    }
    internal bool HasFollowUp => Waiting.Any(KeepsOpen);
    internal Entry? PreviousSubmission { get; private init; }
    public string? Result { get; init; }
    /// <summary>The files handed back with the result.</summary>
    public IReadOnlyList<KeptFile>? ResultFiles { get; init; }
    public string? Why { get; init; }
    /// <summary>What kept anything here from running the cast, where that stopped or failed the session.</summary>
    public Unfit? Unfit { get; init; }
    internal string? PendingBrief { get; init; }
    internal IReadOnlyList<KeptFile>? PendingFiles { get; init; }
    /// <summary>What it was opened with. They close its instructions, which stay as they were for as long as it goes on.</summary>
    public ImmutableArray<Lesson> Lessons { get; private init; } = [];
    public string? Companion { get; private init; }
    /// <summary>What the settings called that companion when the conversation first opened, and whoever hears of what was said here is told: that name, else
    /// the role.</summary>
    public string? Named { get; private init; }
    internal string Called => Named ?? Role;
    /// <summary>The conversation this one was asked into (note 152).</summary>
    public string? Circle { get; private init; }
    internal ImmutableArray<string> Joined { get; init; } = [];
    internal long? PendingRound { get; private init; }
    internal Heard? PendingHeard { get; private init; }
    /// <summary>What was said here that others in the chat may hear of: the person's words, and what each turn that came to its end left as its answer.
    /// Each has its place in the record and its entry.</summary>
    internal ImmutableList<(long Seq, int Entry)> Spoken { get; private init; } = [];
    /// <summary>The place in the record up to which its agent has heard of the rest of the chat. Words taken back told it nothing.</summary>
    internal long HeardThrough => Entries.Where(e => e.Heard is not null && !TakenBack.Contains(e.N)).Select(e => e.Heard!.Through).Append(PendingHeard?.Through ?? 0).Max();
    internal IEnumerable<long> Rounds => Entries.Select(e => e.Round).Append(PendingRound).OfType<long>();
    /// <summary>The guidance its agent goes by: what came with the latest words that are in its window or on their way there, else what it was opened
    /// with. Words left out of the window by a compaction no longer count, so what they told is told again.</summary>
    internal IReadOnlyList<Lesson> Told => Entries.LastOrDefault(e => e.Lessons is not null
        && (Delivered.Contains(e.N) || Waiting.Contains(e.N) || Offers.ContainsKey(e.N)))?.Lessons ?? Lessons;
    internal string? Instructions { get; private init; }
    public Vitals Vitals { get; private init; } = new(default, default, 0);
    // Reserve 1 and 2 until the first prepare supplies the instructions.
    internal int NextNumber => Entries.IsEmpty ? (PendingBrief is null ? 1 : 3) : Entries[^1].N + 1;
    internal long QueuedAt { get; init; }
    internal int Cuts { get; init; }
    /// <summary>The provider refused the window as it still stands. Shortening it, or another cast, settles that.</summary>
    internal bool Overflowed { get; private init; }
    /// <summary>The turns in a row the provider refused as too long, counted again from one that got any work done.</summary>
    internal int Overflows { get; private init; }
    /// <summary>The turns a passing outage has cost since the last that went another way.</summary>
    internal int Outages { get; private init; }
    /// <summary>Its run stands by while the service recovers. The timer or the person's next message goes on.</summary>
    internal bool SittingOut => State == SessionState.Starting && Resident && Outages > 0 && Continuing;
    internal bool NeedsContinuation { get; private init; }

    /// <summary>A fact folded into the session it is about, the one before it (none before its start). An attempt's opening takes its attempt and its
    /// consumer onto the session already there, which keeps its entries, its runs and its turns, and no result an earlier attempt left pending. The brief,
    /// and a message not given to a running turn, wait as a turn's input. A continue takes up the cut turn ahead of them. A turn keeps what ran and its
    /// unfinished text until its end. An act is open from its intent until its outcome, whose result is an entry and which keeps a hand-back done as the session's result, which it
    /// closes with, or until it is cut off, its note an entry. The state is what `session.state` last told. No other fact moves it.
    /// A recorded fact also has its time, from which the vitals follow. A projection has none and leaves them.</summary>
    public static Session Fold(Session? was, SessionFact fact, long seq = 0, DateTimeOffset at = default) =>
        Living(was, Change(was, fact, seq), fact, seq, at);

    static Session Living(Session? was, Session next, SessionFact fact, long seq, DateTimeOffset at) => at == default
        ? next : next with { Vitals = next.Vitals.After(was, next, fact, seq, at) };

    static Session Change(Session? was, SessionFact fact, long seq) => (was, fact) switch
    {
        (null, SessionFact.Requested r) => new Session(r.Session)
        {
            Role = r.Role, Place = r.Place, Folder = r.Folder, Leased = r.Lease is not null, Own = r.Own, Asked = r.Asked, PendingBrief = r.Brief, PendingFiles = r.Files,
            Parent = r.Parent, RequestedAt = seq, Limits = new(r.OnLimit), ReadOnly = r.ReadOnly, Avoid = r.Avoid,
            ReaderDoors = r.ReaderDoors, ReaderMay = r.ReaderMay, Lessons = r.Lessons, Companion = r.Companion,
            Colleague = r.Colleague, Circle = r.Circle, PendingRound = r.Round, PendingHeard = r.Heard,
            From = r.Parent is { } parent ? RuntimeProtocol.SessionPrefix + parent.Session : r.From, Sources = r.Sources, Reads = r.Reads,
            Origin = r.Origin,
        },
        ({ } s, SessionFact.Branched { Copy: { } copy }) => s.Holding(copy) with
        {
            PendingBrief = null, PendingFiles = null,
            LastText = copy.Entries.FindLast(e => e.Kind == Entry.Said)?.Text ?? "",
            // Of the answers it took along, each that the person's next words or the end of the copy follow.
            Spoken = [.. copy.Entries.Where(e => e.Reference is null && e.Kind is Entry.Message or Entry.Brief or Entry.Said).ToArray() is var said
                ? said.Where((e, i) => e.Kind != Entry.Said || i == said.Length - 1 || said[i + 1].Kind != Entry.Said).Select(e => (seq, e.N)) : []],
        },
        ({ }, SessionFact.Branched) => throw new InvalidOperationException("The lines a session took along are read before it is folded."),
        ({ } s, SessionFact.Requested { Parent: { } parent } r) =>
            s.Settled(parent.Act, r.Result with { N = s.NextNumber }, ActEnd.Done, seq, child: r.Session),
        ({ } s, SessionFact.Opened o) => s with
        {
            Attempt = o.Attempt, Consumer = o.Consumer, Serves = o.Serves, Named = o.Named ?? s.Named, Result = s.Close?.Fact.Result, ResultFiles = s.Close?.Fact.Files, Cuts = 0,
            Reader = s.ReadOnly ? new(o.Hashes?.Revision, o.Fallback, Interrupted: s.Reader?.Interrupted == true,
                Unclean: s.Reader?.Unclean == true) : null,
        },
        // An intermediate submission stays in the conversation. A helper may still need its files for an implicit return.
        ({ Turning: false, Result: not null, Close: null } s, SessionFact.Entered { Entry.Kind: Entry.Said } e) =>
            s.Enter(e.Entry, new(seq)) with
            {
                Result = null, ResultFiles = null, NeedsContinuation = false, Spoken = s.Spoken.Add((seq, e.Entry.N)),
                PreviousSubmission = s.Parent is not null || s.Leased || s.ReadOnly ? e.Entry : null,
                Waiting = s.Waiting.RemoveAll(n => s.EntryAt(n).Kind is Entry.Continue or Entry.Reset && !s.KeepsOpen(n)),
            },
        ({ } s, SessionFact.Entered e) => s.Enter(e.Entry, new(seq), e.Turn) with
        {
            TakenQuestion = e.Entry.Kind == Entry.Question ? e : s.TakenQuestion,
            Spoken = e.Entry.Kind == Entry.Brief || e.Entry is { Kind: Entry.Message, FromPerson: true } ? s.Spoken.Add((seq, e.Entry.N)) : s.Spoken,
        },
        ({ } s, SessionFact.SteerReceipt receipt) => s.Settle(receipt.Entry, receipt.Outcome),
        ({ } s, SessionFact.Unconfirmed u) => s.Settle(u.Entry, OfferOutcome.Unconfirmed),
        ({ } s, SessionFact.Revised r) => s.Rewrite(r, seq),
        ({ } s, SessionFact.Unsaid u) => s with { Waiting = s.Waiting.Remove(u.Entry), TakenBack = s.TakenBack.Add(u.Entry) },
        ({ } s, SessionFact.Advanced a) => s.Advance(a.Entry),
        ({ } s, SessionFact.RunOpening r) => s with { Launches = s.Launches.Add((r, seq)) },
        ({ } s, SessionFact.RunOpened r) => s.Opened(r),
        ({ Summarising: true } s, SessionFact.TurnStarted t) => s with { Turn = t.Turn, Turning = true, Summary = null, Readings = s.Readings.Begin() },
        ({ } s, SessionFact.TurnStarted t) => s.Noted(t) with
        {
            AtWork = s.LastWork?.Cast ?? s.AtWork,
            Turn = t.Turn, Turning = true, EndReason = null, LastText = "", NeedsContinuation = false,
            Waiting = s.Waiting.Remove(t.Input), Delivered = s.Delivered.Add(t.Input),
            Inputs = s.Inputs.Add(t.Input),
            HeldByPerson = s.HeldByPerson && !s.EntryAt(t.Input).FromPerson,
            // An early question stays held while the brief takes its turn.
            TakenQuestion = s.QuestionQueued || s.Continuing || s.Limits.Wait is not null || s.AnswerWaits
                || s.EntryAt(t.Input).Kind == Entry.Reset ? s.TakenQuestion : null,
            Needs = s.Needs.RemoveRange(s.Needs.Where(n => n.Value == t.Input).Select(n => n.Key)),
            Limits = s.Limits.Start(s.EntryAt(t.Input).Kind == Entry.Reset || s.Turn == 0),
            Readings = s.Readings.Begin(),
        },
        ({ } s, SessionFact.TurnRan r) => s with { Ran = r.Ran with { Account = r.Ran.Account ?? s.Ran?.Account }, Readings = s.Readings.Take(r.Ran) },
        ({ } s, SessionFact.Filled f) => s with { Readings = s.Readings.Take(f.Live) },
        ({ } s, SessionFact.Compacted) => s.Compacted() with { Covered = [], Overflowed = false },
        ({ } s, SessionFact.Trimmed t) => s.Trim(t),
        ({ } s, SessionFact.CompactAsked) => s with { RoomAsked = s.Compactions.Count },
        ({ } s, SessionFact.CompactEnded) => s with { RoomAsked = null },
        ({ } s, SessionFact.Limited hit) => s with { Limits = s.Limits with { Reported = hit } },
        ({ } s, SessionFact.Waiting wait) => s with { Limits = s.Limits.Waiting(wait, seq) },
        ({ } s, SessionFact.Moved { InPlace: true } move) => s.Asking(move) with
        {
            Limits = s.Limits.Adjust(move), Readings = s.Readings.Adjusted(move.To), Runs = s.Runs.SetItem(s.Runs.Count - 1, s.Runs[^1].At(move)),
            Resume = s.Resume?.At(move),
        },
        ({ } s, SessionFact.Moved move) => s.Asking(move) with
        {
            Limits = s.Limits.Move(move), Resume = move.KeepsThread ? s.Resume?.At(move) : null, Overflowed = false, Overflows = 0, Outages = 0,
        },
        ({ } s, SessionFact.LimitChanged change) => s with { Limits = s.Limits with { OnLimit = change.OnLimit } },
        ({ } s, SessionFact.Used or SessionFact.AccountUsed or SessionFact.Malformed or SessionFact.Reported or SessionFact.Silent) => s,
        ({ } s, SessionFact.Streamed p) => s with { Fragments = s.Fragments.Add(p.Text) },
        ({ } s, SessionFact.ActIntended i) => s with { Open = s.Open.SetItem(i.Act, new(seq, i)) },
        ({ } s, SessionFact.ActEnded { Result.Kind: Entry.Answer } o) => s.Enter(o.Result, new(seq)) with
        {
            Open = s.Open.Remove(o.Act), Needs = s.Found(s.Open[o.Act].Child, o.Result),
        },
        ({ } s, SessionFact.ActEnded o) => s.Settled(o.Act, o.Result, o.End, seq, o.Question, files: o.Files, along: o.With),
        ({ } s, SessionFact.QuestionSent a) => s with { Questions = s.Questions.SetItem(a.Question, s.Questions[a.Question] with { Key = a.Key, SentAt = seq }) },
        ({ } s, SessionFact.Answered a) => s.Enter(a.Input, new(seq)) with
        {
            Questions = s.Questions.Remove(a.Question), Needs = s.Found(a.Question.ToString(CultureInfo.InvariantCulture), a.Input),
            RefusedKeys = a.End == Kinds.Refused && s.Questions[a.Question].Key is { } key ? s.RefusedKeys.Add(key) : s.RefusedKeys,
        },
        ({ } s, SessionFact.CutOff c) => s.Settled(c.Act, c.Note, null, seq),
        ({ LastText.Length: > 0, Summarising: false } s, SessionFact.TurnEnded { SuccessfulYield: true } t) when s.Entries.FindLast(e => e.Kind == Entry.Said) is { } answer =>
            s.Finish(t) with { Spoken = s.Spoken.Add((seq, answer.N)) },
        ({ } s, SessionFact.TurnEnded t) => s.Finish(t),
        ({ } s, SessionFact.Closed c) => s.CloseOffers() with
        {
            Result = c.Result, ResultFiles = c.Files, PendingBrief = null, Questions = s.Questions.Clear(), RefusedKeys = [],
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

    /// <summary>Live text and readings leave the status as it was. At most they are a sign of life.</summary>
    public static bool MovesStatus(SessionFact fact) => fact is not (SessionFact.Streamed or SessionFact.Trimmed or SessionFact.Malformed
        or SessionFact.Used or SessionFact.AccountUsed or SessionFact.Filled);

    /// <summary>Run the same queue and verb transitions for a session list. Keep the preview,
    /// pending inputs and current opening. Only a full fold can assemble the model window.</summary>
    public static Session FoldStatus(Session? was, SessionFact fact, long seq, DateTimeOffset at = default)
    {
        if (was != null && !MovesStatus(fact)) return Living(was, was, fact, seq, at);
        // What it took along was answered where it was said. Its own first words follow in the same commit.
        if (was != null && fact is SessionFact.Branched) return Living(was, was with { PendingBrief = null, PendingFiles = null }, fact, seq, at);
        var next = Fold(was, fact, seq, at);
        var entries = next.Entries;
        if (entries.Count > 1 && (entries != was?.Entries || next.Waiting != was.Waiting || next.Offers != was.Offers))
        {
            var keep = next.Waiting.Concat(next.Offers.Keys).Append(entries[^1].N).ToHashSet();
            entries = entries.RemoveAll(e => !keep.Contains(e.N));
        }
        return next with
        {
            StatusOnly = true, Spoken = [], Entries = entries, Runs = next.Resident ? [next.Runs[^1]] : [],
            Delivered = [], Covered = [], Inputs = [], Shortened = [], BeforeGap = null, BeforeDoor = null,
            LastText = "", Summary = null, Resume = null,
        };
    }

    // What the next preparation asks for. An account nobody named stays open.
    Session Asking(SessionFact.Moved move) => this with { Asked = move.Pinned ? move.To : move.To with { Account = null } };

    Session Move(SessionFact.Became change, long seq)
    {
        var next = this with
        {
            Stop = change is { State: SessionState.Stopping or SessionState.Stopped, Re: not null } ? (change.Re, change.StopKey) : Stop,
            StoppedAt = change.State is SessionState.Stopping or SessionState.Stopped ? Math.Max(seq, StoppedAt) : StoppedAt,
            State = change.State, Why = change.Why, Unfit = change.Unfit, QueuedAt = change.State == SessionState.Queued ? seq : 0,
            OpeningWork = OpeningWork && change.State is SessionState.Starting or SessionState.Queued,
        };
        if (next.Ended || change.State == SessionState.Stopped)
            next = next with { Limits = next.Limits.Cancel(), RefusedKeys = [], NeedsContinuation = false, RoomAsked = null };
        if (next.Limits.Wait is not null && State is SessionState.Working or SessionState.Acting) return next;
        // A stop of the person's or at a limit ends the cut turn, and so does giving back the question it was about. Neither has a reason. Where the
        // cast could not be prepared or run, nobody ended anything: the session's own cut turn waits for the resume.
        if (change.State == SessionState.Stopped && (change.Why is null || TakenQuestion is not null && !QuestionQueued))
            next = next with { Waiting = Waiting.RemoveAll(n => EntryAt(n).Kind is Entry.Continue or Entry.Reset) };
        if (change.State is SessionState.WaitingOnPerson or SessionState.Stopped && TakenQuestion is { } question)
            // The turn is over and the question still waits for what was asked for it.
            return AnswerWaits && change is { State: SessionState.WaitingOnPerson, Why: null } ? next : next with
            {
                Waiting = next.Continuing && change.State != SessionState.Stopped ? next.Waiting.RemoveAt(0) : next.Waiting.Remove(question.Entry.N),
                TakenQuestion = null, Needs = Needs.Clear(), Cuts = 0,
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
            Readings = opening.Summary is null ? Readings.Open(opening.Cast, opening.AccountId) : Readings.OpenAside(),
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
        var line = Line.Trim(change.Dropped, change.Head);
        var renumbered = ContextLine.Renumbered(change.Dropped);
        return next.Compacted().Holding(line) with
        {
            Overflowed = false,
            Offers = Offers.ToImmutableSortedDictionary(p => p.Key, p => p.Value.Input is { } input
                ? p.Value with { Input = renumbered(input) } : p.Value),
        };
    }

    /// <summary>A message of the person's that still waits for a turn. One offered to a running turn is already on its way to the agent.</summary>
    internal bool Changeable(int number) => Waiting.Contains(number) && EntryAt(number) is { Kind: Entry.Message, FromPerson: true };

    Session Rewrite(SessionFact.Revised change, long seq)
    {
        var at = Entries.FindIndex(e => e.N == change.Entry);
        return at < 0 ? this : this with { Entries = Entries.SetItem(at, change.Of(Entries[at]) with { Recorded = Entries[at].Recorded with { Words = seq } }) };
    }

    // What the session itself has to finish first, such as its brief or a cut turn, keeps its place ahead of any message.
    Session Advance(int number)
    {
        if (!Waiting.Contains(number)) return this;
        var others = Waiting.Remove(number);
        var first = others.FindIndex(n => EntryAt(n).Kind == Entry.Message);
        return this with { Waiting = first < 0 ? others.Add(number) : others.Insert(first, number) };
    }

    Session Noted(SessionFact.TurnStarted turn)
    {
        var at = turn.Underway is null ? -1 : Entries.FindIndex(e => e.N == turn.Input);
        return at < 0 ? this : this with { Entries = Entries.SetItem(at, Entries[at] with { Underway = turn.Underway, Tokens = null }) };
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

    Session Finish(SessionFact.TurnEnded end)
    {
        var cut = end.Reason == "cut";
        var after = (cut ? CloseOffers() : this) with
        {
            Turning = false, Ran = null, Fragments = [], Limits = Limits.Finish(end), Readings = Readings.End(),
            Reader = Reader is null ? null : Reader with
            {
                Run = end.Run, Turn = end.Turn, Provider = end.Ran?.Provider, Model = end.Ran?.Model,
                Effort = end.Ran?.Effort, Family = end.Ran?.Family,
                HandedBack = Reader.HandedBack || Result is not null && !HasFollowUp,
                Interrupted = Reader.Interrupted || !end.SuccessfulYield,
            },
            HeldByPerson = HeldByPerson || end.InterruptedBy == InterruptSource.Person,
        };
        if (Summarising) return after;
        var kept = (cut || end.Reason == "limited" || QuestionQueued || end.Reason == "yielded" && (AnswerWaits || HandingOver)) && !end.QuestionEnded;
        return after with
        {
            Covered = end.Ran is null ? Covered : (cut ? BeforeDoor : null) ?? BeforeGap ?? Delivered,
            BeforeDoor = null, HandingOver = false,
            EndReason = cut || end.InterruptedBy == InterruptSource.Withdrawal ? null : end.Reason,
            TakenQuestion = kept ? TakenQuestion : null, Needs = kept ? Needs : Needs.Clear(),
            NeedsContinuation = cut && !end.QuestionEnded && !Inactive,
            Cuts = cut ? Cuts : 0,
            Overflowed = end.Reason == "overflow",
            Overflows = end.Reason switch { "overflow" => Worked ? 1 : Overflows + 1, "cut" or "providerFailed" => Overflows, _ => 0 },
            Outages = end switch { { Outage: Outage.Passing } => Outages + 1, { Reason: "cut" } => Outages, _ => 0 },
        };
    }

    // Whether the turn that ends said or did anything after its input.
    bool Worked => Inputs is [.., var input] && Delivered.Skip(Delivered.LastIndexOf(input) + 1).Any(n => EntryAt(n).Kind is Entry.Said or Entry.ActResult);

    Session Enter(Entry entry, Recorded at, int? turn = null)
    {
        entry = entry with { Recorded = at };
        var before = entry.Pinned ? Entries.FindIndex(e => e.N > entry.N) : -1;
        var next = this with
        {
            Entries = before < 0 ? Entries.Add(entry) : Entries.Insert(before, entry),
            HeldByPerson = HeldByPerson && !entry.FromPerson,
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

    Session Settled(ActId act, Entry entry, ActEnd? end, long seq, long? question = null, string? child = null, IReadOnlyList<KeptFile>? files = null,
        IReadOnlyList<NamedFile>? along = null)
    {
        var (asks, intent, _) = Open[act];
        // Whoever has a result to give back ends with it. In any other conversation it answers whoever asked, and there the person goes on.
        var answered = end == ActEnd.Done && intent.Door == HandBack && OwnConversation && !QuestionQueued ? TakenQuestion?.Entry.N : null;
        var handedBack = end == ActEnd.Done && intent.Door == HandBack && answered is null
            && (!ReadOnly || Reader is { HandedBack: false } && (act.Run, act.Turn) == (Run, Turn));
        var offered = intent.Door is not null && Receives(act);
        var asked = child ?? question?.ToString(CultureInfo.InvariantCulture);
        return Enter(intent.Of(entry, end) with { QuestionId = question }, new(seq, asks)) with
        {
            Open = child is null ? Open.Remove(act) : Open.SetItem(act, Open[act] with { Child = child }),
            Questions = question is { } id ? Questions.Add(id, Question.Read(intent.Input) with { With = along }) : Questions,
            Needs = asked is not null && TakenQuestion is not null && !QuestionQueued ? Needs.SetItem(asked, 0) : Needs,
            BeforeDoor = BeforeDoor ?? (offered ? BeforeGap ?? Delivered : null),
            // The program hears what became of a door's act while its turn goes on, also where that is unknown.
            BeforeGap = BeforeGap ?? ((intent.Door is null ? end is null : !offered) ? Delivered : null),
            Result = handedBack ? intent.Input : Result, ResultFiles = handedBack ? files : ResultFiles,
            LastGiven = answered is { } taken ? (taken, intent.Input, files) : LastGiven,
            Reader = handedBack && Reader is not null && !HasFollowUp ? Reader with { HandedBack = true } : Reader,
            HandingOver = HandingOver || end == ActEnd.Done && intent.Door == HandOver && InTurn(act),
        };
    }

    ImmutableDictionary<string, int> Found(string? asked, Entry answer) =>
        asked is not null && Needs.ContainsKey(asked) ? Needs.SetItem(asked, answer.N) : Needs;

    internal ContextLine Line => new(Entries, Delivered, Inputs, Covered) { Shortened = Shortened };
    Session Holding(ContextLine line) => this with
    {
        Entries = line.Entries, Delivered = line.Delivered, Inputs = line.Inputs, Covered = line.Covered, Shortened = line.Shortened,
    };
    public Window Assemble(Seeding seeding = Seeding.Native) => Line.Assemble(seeding);

    internal SessionFact.TurnEnded EndTurn(string reason, string? detail = null) =>
        new(Id, Run, Turn, Ran, reason) { Detail = detail };

    internal bool Continuing => !Waiting.IsEmpty && EntryAt(Waiting[0]).Kind == Entry.Continue;
}
