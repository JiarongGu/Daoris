using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

/// <summary>A session waiting on input may still hold a run or be parked (note 41).</summary>
public enum SessionState { Queued, Starting, Working, Acting, WaitingOnPerson, Done, Failed, Stopping, Stopped }

public enum OfferOutcome { Taken, Deferred, Unconfirmed }

public sealed record Parent(string Session, ActId Act);

/// <summary>One part of a brief: what it is, whose words it holds and where the record keeps them. The service that wrote the brief
/// sends these beside it, so what shaped a session can be traced without reading its text for clues.</summary>
public sealed record Source(string Kind, string From, string Ref)
{
    /// <summary>The entry that holds all of what the brief gives only the beginning of (<see cref="RuntimeProtocol.EntryOf"/>). Naming it here is what lets
    /// the session read it there (note 177). The words of the brief alone do not.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Original { get; init; }
}

/// <summary>A full seed, a resume with additions, or a full seed after the driver refused the mark.</summary>
public enum Opening { Cold, Warm, Refused }

public enum InterruptSource { Person, Withdrawal }

/// <summary>Who initiated a run's end. The driver's reason and exit are evidence only.</summary>
public enum RunCause { Death, Lost, Runtime }

public sealed record WorkItem(long Seq, string? Group);

/// <summary>The line of another session a conversation was opened from: that session, the last of its entries taken along (0 for none), and
/// the person's own message there that the new words are said instead of.</summary>
public sealed record BranchPoint(string Session, int Entry, int? Instead = null)
{
    /// <summary>Nothing was taken along: the person went on with somebody they had there, and the entry only says where they left (note 167).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Alone { get; init; }
}

/// <summary>A line one conversation took along from another: its number here, its number there, and where the record holds it.</summary>
public sealed record TakenLine(int N, [property: JsonRequired] int Source, [property: JsonRequired] Recorded At);

/// <summary>A <see cref="Shortening"/> taken along, its summary named by where the record holds it.</summary>
public sealed record TakenRoom(ImmutableArray<EntrySpan> Dropped, int After, int? Head = null, TakenLine? Summary = null);

public sealed record AttemptHashes(string ProfileHash, string GivenHash, string Revision);

/// <summary>What the runtime writes about a session (note 41), each a broadcast whose subject is the session's id and whose body is the fact: the kinds the
/// window watches and the runtime folds into its table.</summary>
public abstract record SessionFact(string Session)
{
    /// <summary>What the start asked, committed with its answer so the first prepare can be made after a restart.</summary>
    public sealed record Requested(string Session, string Role, Place Place, [property: JsonRequired] string Folder,
        string Brief, Cast? Asked, Parent? Parent = null, ImmutableArray<LimitStep>? OnLimit = null) : SessionFact(Session)
    {
        public ImmutableArray<Lesson> Lessons { get; init; } = [];
        /// <summary>Who does it, by the id the person's settings name them by. None where nobody in particular does.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Companion { get; init; }
        /// <summary>Work's copy id. A stop ends access. A writer keeps it when Daoris opens again, and a reader's ends there.</summary>
        public string? Lease { get; init; }
        public string? FolderIdentity { get; init; }
        /// <summary>It answers its parent's question under a role of its own (note 118), where a helper shares the parent's role and permissions.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool Colleague { get; init; }
        /// <summary>The start named no folder, so Daoris made this one for the conversation alone. It belongs to no project (note 110).</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool Own { get; init; }
        /// <summary>The checkout it works in, where its folder is the one its lease is for. Work can also lease a task on a folder of the person's.</summary>
        [JsonIgnore] public string? Checkout => Lease is { } lease && Folder.EndsWith($"/{lease}", StringComparison.Ordinal) ? lease : null;
        public string? Task { get; init; }
        public bool ReadOnly { get; init; }
        /// <summary>Where the person opened it from. What it took along follows in its own fact, so this stays light on every row.</summary>
        public BranchPoint? Origin { get; init; }
        public ImmutableArray<string> ReaderDoors { get; init; } = [];
        /// <summary>Doors a reader keeps where its role offers them, and goes on without where it does not.</summary>
        public ImmutableArray<string> ReaderMay { get; init; } = [];
        /// <summary>The sessions whose makers a reader avoids, in order: the family of the model each last ran (D35).</summary>
        public ImmutableArray<string> Avoid { get; init; } = [];
        /// <summary>Who asked for the session, as the kernel stamped the sender. A helper was asked for by its parent's session.</summary>
        public string? From { get; init; }
        /// <summary>What Work made the brief of, in its order.</summary>
        public ImmutableArray<Source> Sources { get; init; } = [];
        /// <summary>The root task of the work an independent reader checks. Records answers the reader about that work without
        /// what its writers and earlier readers kept.</summary>
        public string? Reads { get; init; }
        /// <summary>The conversation this one was asked into (note 152). Both are one chat to the person, where each has a session of their own. It shares
        /// that one's place and folder.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Circle { get; init; }
        /// <summary>The brief's <see cref="Entry.Round"/> and <see cref="Entry.Heard"/>.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? Round { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Heard? Heard { get; init; }
        /// <summary>The files that go with the brief.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<KeptFile>? Files { get; init; }
        /// <summary>What the act that started it brings its parent at once: whom to expect an answer from. The parent numbers it.</summary>
        internal Entry Result => new(0, Entry.ActResult, Session);
    }
    /// <summary>The lines a session opened from another one starts with, numbered as its own. Their words stay in the facts that first told them (note 179).
    /// It is a copy all the same: whatever the first session does next, trims or ends, neither changes the other.</summary>
    public sealed record Branched(string Session, ImmutableArray<TakenLine> Lines) : SessionFact(Session)
    {
        /// <summary>The room that had been made there by the last of these lines (note 172), in the numbers of this one. The lines themselves are whole.</summary>
        public ImmutableArray<TakenRoom> Shortened { get; init; } = [];

        /// <summary>What the session begins with, words and all. None as the fact is read: most readers only need to know which lines these are.</summary>
        [JsonIgnore]
        public ContextLine? Copy { get; private init; }

        /// <summary>The fact with its <see cref="Copy"/>, for whoever can read a message of the record by its place there. It takes one read for a line, two for
        /// an act, and as many however many conversations the line has come through.</summary>
        public Branched Whole(Func<long, Message> record) => With(line => Original(line.At, record));

        /// <summary>The same for whoever has the lines at hand already, which then share their words with the copy.</summary>
        public Branched With(Func<TakenLine, Entry> original)
        {
            // The guidance in effect today is in the new one's own instructions. What the first one was told of it, and of the work it had out, stays there.
            Entry Own(TakenLine line) => original(line) with
            {
                N = line.N, OperationId = null, Lessons = null, Round = null, Underway = null, QuestionId = null, Recorded = line.At,
            };
            ImmutableList<Entry> lines = [.. Lines.Select(Own)];
            // What was said before was answered there. Only what is said next waits for a turn.
            var copy = new ContextLine(lines, [.. lines.Select(e => e.N)],
                [.. lines.Where(e => e.Kind is Entry.Brief or Entry.Message or Entry.Question or Entry.Answer).Select(e => e.N)], []);
            return this with
            {
                Copy = Shortened.Aggregate(copy, (line, room) =>
                    line.Repeat(new(room.Dropped, room.Head, room.Summary is { } summary ? Own(summary) : null) { After = room.After })),
            };
        }

        // The entry as the session's own fold has it, from the facts that made it.
        static Entry Original(Recorded at, Func<long, Message> record)
        {
            var (entry, end) = Read(record(at.Seq)) switch
            {
                Entered said => (said.Entry, (ActEnd?)null),
                Answered answer => (answer.Input, null),
                ActEnded done => (done.Result, done.End),
                CutOff cut => (cut.Note, null),
                Requested start => (start.Result, ActEnd.Done),
                var other => throw new InvalidOperationException($"{other.Kind} wrote no line of a conversation."),
            };
            if (at.Call is { } call) entry = ((ActIntended)Read(record(call))).Of(entry, end);
            return at.Words is { } words ? ((Revised)Read(record(words))).Of(entry) : entry;
        }
    }
    /// <summary>The session opened at an attempt, with the consumer configuration or its parent opened for it.</summary>
    public sealed record Opened(string Session, int Attempt, string Role, Place Place, Cast? Asked, long Consumer, bool Serves = false) : SessionFact(Session)
    {
        public AttemptHashes? Hashes { get; init; }
        public Cast? Resolved { get; init; }
        /// <summary>What the settings called the companion when the conversation was first opened. They keep it there, whatever the settings say later.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Named { get; init; }
        public bool Fallback { get; init; }
        /// <summary>The role's reviseOnce as this attempt resolved it: Work lets the session that ran take a read fix back once.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool ReviseOnce { get; init; }
    }
    /// <summary>A mid-turn message names the turn it was offered to.</summary>
    public sealed record Entered(string Session, Entry Entry, int? Turn = null, WorkItem? Work = null) : SessionFact(Session);
    public abstract record SteerReceipt(string Session, int Entry) : SessionFact(Session)
    {
        internal OfferOutcome Outcome => this is Taken ? OfferOutcome.Taken : OfferOutcome.Deferred;
    }
    public sealed record Taken(string Session, int Entry) : SteerReceipt(Session, Entry);
    /// <summary>A message offered mid-turn that the driver could not deliver. Its entry number stays the same.</summary>
    public sealed record Deferred(string Session, int Entry) : SteerReceipt(Session, Entry);
    public sealed record Unconfirmed(string Session, int Entry) : SessionFact(Session);
    /// <summary>The person changed a message while it waited. The entry keeps its number and its place, and the first words stay in the record.</summary>
    public sealed record Revised(string Session, int Entry, string Text) : SessionFact(Session)
    {
        internal Entry Of(Entry entry) => entry with { Text = Text, Tokens = null, Revised = true };
    }
    /// <summary>The person took a waiting message back before any turn had it.</summary>
    public sealed record Unsaid(string Session, int Entry) : SessionFact(Session);
    /// <summary>The person put a waiting message ahead of the others.</summary>
    public sealed record Advanced(string Session, int Entry) : SessionFact(Session);
    /// <summary>The group to end even if the start's answer or the driver's Ready never arrives.</summary>
    public sealed record RunOpening(string Session, int Run, int Attempt, string Launch) : SessionFact(Session);
    public sealed record RunOpened(string Session, int Run, Cast Cast, string? Mark, Opening How, Seeding Seeding,
        ImmutableArray<EntrySpan> Window, int? Limit, long Fill) : SessionFact(Session)
    {
        public ImmutableArray<EntrySpan> Sent { get; init; } = Window;
        /// <summary>The whole window of its model, as known when it opened. Limit is what is left of that for the context.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? Whole { get; init; }
        public bool Seeded { get; init; }
        /// <summary>What the provider's program said it would run, read before any turn (note 80).</summary>
        public Tier? Expects { get; init; }
        /// <summary>What it brought of the setup its program already had (note 117).</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<Brought>? Brought { get; init; }
        public bool Pinned { get; init; }
        public string? AccountId { get; init; }
        /// <summary>Where its program ran, beside the system Daoris runs on (note 102). Its mark means something only there.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Site { get; init; }
        public string? IdFor(string? account) => account == Cast.Account ? AccountId : null;
        public string? Tree { get; init; }
        public int? Next { get; init; }
        public Pressure? Summary { get; init; }
        public string Provider => Cast.Provider!;
        /// <summary>The same run or its mark at the effort the person changed it to (note 199). What it would think with by itself is not told.</summary>
        internal RunOpened At(Moved move) => this with
        {
            Cast = move.To, Pinned = move.Pinned, Expects = Expects is { } tier ? tier with { Effort = move.To.Effort } : null,
        };
    }
    /// <summary>A turn of the run started, its input the entry of that number.</summary>
    public sealed record TurnStarted(string Session, int Run, int Turn, int Input) : SessionFact(Session)
    {
        /// <summary>What its agent was told with the input of the work still out, where another model had the turn before (note 171).</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Underway { get; init; }
    }
    public sealed record Reported(string Session, int Run, int Turn, IReadOnlyList<PlanStep>? Steps = null,
        string? Patch = null) : SessionFact(Session);
    public sealed record TurnRan(string Session, int Run, int Turn, Report.Ran Ran) : SessionFact(Session);
    public sealed record Used(string Session, int Run, int Turn, Report.Usage Usage) : SessionFact(Session);
    public sealed record AccountUsed(string Session, int Run, string? Account, Report.Quota Quota) : SessionFact(Session);
    public sealed record Filled(string Session, int Run, Report.Fill Live) : SessionFact(Session);
    public sealed record Compacted(string Session, int Run, int Turn) : SessionFact(Session);
    public sealed record Trimmed(string Session, int? Run, int Turn, string Step, Pressure Why, ImmutableArray<EntrySpan> Dropped,
        int? Head = null, Cast? Cast = null, Report.Ran? Ran = null, string? Failed = null) : SessionFact(Session);
    /// <summary>The person asked for room in the context. It stands until <see cref="CompactEnded"/>, also over a restart.</summary>
    public sealed record CompactAsked(string Session) : SessionFact(Session);
    /// <summary>What came of the room the person asked for: how much stood in the window before and after, both by Daoris's estimate, since nobody counts
    /// again before the next turn. The same number twice, without a failure, says that nothing could be shortened. With a failure the numbers can still
    /// differ, by what went before it.</summary>
    public sealed record CompactEnded(string Session, long Before, long After) : SessionFact(Session)
    {
        /// <summary>The whole window, where it is known.</summary>
        public int? Window { get; init; }
        public string? Failed { get; init; }
    }
    public sealed record Limited(string Session, int Run, string? Account, DateTimeOffset? Resets) : SessionFact(Session);
    public sealed record Waiting(string Session, string? Account, DateTimeOffset? Until, bool Probe, int Attempt, DateTimeOffset Next) : SessionFact(Session)
    {
        public string? AccountId { get; init; }
        /// <summary>The provider whose limit we observed, including before this session's first run.</summary>
        public string? Provider { get; init; }
        public string Reason => "limit";
        public Moved? OnReset { get; init; }
    }
    /// <summary>The session's work goes on with another cast: at a limit, by the person's or agent's request, or since the one at work failed (note 41).
    /// A hand-over whose new cast could not be prepared goes back to the cast it left, saying why.</summary>
    public sealed record Moved(string Session, Cast From, Cast To, LimitStep Why, bool Pinned, ImmutableArray<string> Except) : SessionFact(Session)
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool ByPerson { get; init; }
        /// <summary>The agent at work asked for it with hand_over (note 41): neither the person nor a limit.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool ByAgent { get; init; }
        public string? Back { get; init; }
        /// <summary>Why the cast it left could not go on, where that moved it: neither a limit nor anyone's request.</summary>
        public string? Failed { get; init; }
        /// <summary>What stood in the way of the new cast, where Daoris judged it. Back alone can be a provider's own words.</summary>
        public Unfit? Unfit { get; init; }
        /// <summary>The run at work took the other effort itself, for its next turn on (note 199). Nothing closed or opened for it.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool InPlace { get; init; }
        /// <summary>The model and its account stay as they are.</summary>
        internal bool EffortAlone => From != To && From with { Effort = To.Effort } == To;
        /// <summary>The thread a program keeps takes an effort that is named. With none named it would stay on the one it had, so that opens from the entries.</summary>
        internal bool KeepsThread => ByPerson && EffortAlone && To.Effort is not null;
    }
    public sealed record LimitChanged(string Session, ImmutableArray<LimitStep> OnLimit) : SessionFact(Session);
    public sealed record Malformed(string Session, int Run, int Turn, string Raw) : SessionFact(Session);
    /// <summary>An act's intent: the act the run proposed, by its own id, of its class, on a door where it is a door's, with its input, and how it was
    /// caught.</summary>
    public sealed record ActIntended(string Session, ActId Act, ActClass Class, string? Door, string Input, Catch Caught)
        : SessionFact(Session)
    {
        public ActAbout? About { get; init; }
        public IReadOnlyList<FileLocation>? Files { get; init; }
        /// <summary>What the act came to, beside what it was given.</summary>
        internal Entry Of(Entry result, ActEnd? end) => result with { Act = Act, Call = new(Class, Door, Input, end) };
    }
    /// <summary>An act's outcome: how it ended, and its result, the entry it becomes.</summary>
    public sealed record ActEnded(string Session, ActId Act, ActEnd End, Entry Result, long? Question = null) : SessionFact(Session)
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool HandedBack { get; init; }
        /// <summary>The files a hand-back named, as they were kept.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<KeptFile>? Files { get; init; }
        /// <summary>The files that go with a question, as whoever has it hears of them.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<NamedFile>? With { get; init; }
        /// <summary>What the act turned out to be, where its provider only knew at the end.</summary>
        public ActAbout? About { get; init; }
    }
    public sealed record QuestionSent(string Session, long Question, string Key) : SessionFact(Session);
    public sealed record Answered(string Session, long Question, string End, Entry Input) : SessionFact(Session);
    /// <summary>An act settled without an outcome, with the note it leaves as an entry.</summary>
    public sealed record CutOff(string Session, ActId Act, Entry Note) : SessionFact(Session)
    {
        /// <summary>What the note says where the effect is unknown (note 41). A known reason stands on the line below it.</summary>
        public const string Unknown = "this act was cut off; its effect is unknown; look before doing it again";
        /// <summary>That reason, or none.</summary>
        [JsonIgnore] public string? Why => Note.Text.StartsWith(Unknown + "\n", StringComparison.Ordinal) ? Note.Text[(Unknown.Length + 1)..] : null;
        /// <summary>It was never let begin, so nothing of it happened. Without this its effect is unknown.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool Unstarted { get; init; }
    }
    public sealed record TurnEnded(string Session, int Run, int Turn, Report.Ran? Ran, string Reason) : SessionFact(Session)
    {
        internal bool SuccessfulYield => Reason == "yielded" && Ran is not null && InterruptedBy is null;
        public string? Detail { get; init; }
        public DateTimeOffset? LimitedAt { get; init; }
        /// <summary>The provider could not serve the turn, whatever was asked.</summary>
        public Outage? Outage { get; init; }
        public InterruptSource? InterruptedBy { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool QuestionEnded { get; init; }
    }
    /// <summary>The session ended: it handed back its result, or it failed, saying why.</summary>
    public sealed record Closed(string Session, string? Result = null, string? Failed = null, ReaderCompletion? Reader = null) : SessionFact(Session)
    {
        /// <summary>The files handed back with the result, kept past the session's folder.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<KeptFile>? Files { get; init; }
    }
    public sealed record RunWaiting(string Session, int Run) : SessionFact(Session);
    public sealed record RunClosed(string Session, int Run, string Reason, [property: JsonRequired] RunCause Cause) : SessionFact(Session)
    {
        // Cause identifies the initiator. A driver can still report a reason
        // during a close the runtime requested, even the same literal text.
        [JsonRequired]
        public bool RuntimeReason { get; init; }
        public int? Exit { get; init; }
        public ImmutableArray<string>? LastLines { get; init; }
    }
    /// <summary>A stop requested by a verb links to the request by Re and keeps its key in the body.
    /// The envelope key belongs to the original request alone.</summary>
    public sealed record Became(string Session, SessionState State, string? Why = null, string? StopKey = null) : SessionFact(Session)
    {
        /// <summary>Set where nothing in this start could run the session's cast. Nobody asked for such a stop, and Why says it in a sentence.</summary>
        public Unfit? Unfit { get; init; }
    }
    /// <summary>Live text, kept in the fold until the text completes or the turn ends.</summary>
    public sealed record Streamed(string Session, string Text) : SessionFact(Session);
    /// <summary>The session owed a sign of life since the time given and gave none after the fact of the sequence given. A later sign
    /// ends it, so a silence is told once. It is evidence for a person or a lead and changes nothing about the session (D45).</summary>
    public sealed record Silent(string Session, DateTimeOffset Since, long After) : SessionFact(Session)
    {
        /// <summary>How many programs its run still had. None where nothing could be read.</summary>
        public int? Programs { get; init; }
        /// <summary>Whether those programs used the processor while Daoris looked.</summary>
        public bool? Busy { get; init; }
    }

    internal static readonly JsonSerializerOptions Wire = new(JsonSerializerOptions.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    static readonly Dictionary<Type, string> Kinds = new()
    {
        [typeof(Requested)] = RuntimeProtocol.Requested,
        [typeof(Opened)] = RuntimeProtocol.Opened,
        [typeof(Entered)] = RuntimeProtocol.Entered,
        [typeof(Taken)] = RuntimeProtocol.Taken,
        [typeof(Deferred)] = RuntimeProtocol.Deferred,
        [typeof(Unconfirmed)] = RuntimeProtocol.Unconfirmed,
        [typeof(Revised)] = RuntimeProtocol.Revised,
        [typeof(Unsaid)] = RuntimeProtocol.Unsaid,
        [typeof(Advanced)] = RuntimeProtocol.Advanced,
        [typeof(RunOpening)] = RuntimeProtocol.RunOpening,
        [typeof(RunOpened)] = RuntimeProtocol.RunOpened,
        [typeof(TurnStarted)] = RuntimeProtocol.TurnStarted,
        [typeof(Reported)] = RuntimeProtocol.Reported,
        [typeof(TurnRan)] = RuntimeProtocol.TurnRan,
        [typeof(Used)] = RuntimeProtocol.Used,
        [typeof(AccountUsed)] = RuntimeProtocol.AccountUsed,
        [typeof(Filled)] = RuntimeProtocol.Filled,
        [typeof(Compacted)] = RuntimeProtocol.Compacted,
        [typeof(Trimmed)] = RuntimeProtocol.Trimmed,
        [typeof(CompactAsked)] = RuntimeProtocol.CompactAsked,
        [typeof(CompactEnded)] = RuntimeProtocol.CompactEnded,
        [typeof(Limited)] = RuntimeProtocol.Limited,
        [typeof(Waiting)] = RuntimeProtocol.Waiting,
        [typeof(Moved)] = RuntimeProtocol.Moved,
        [typeof(Branched)] = RuntimeProtocol.Branched,
        [typeof(LimitChanged)] = RuntimeProtocol.LimitChanged,
        [typeof(Malformed)] = RuntimeProtocol.Malformed,
        [typeof(ActIntended)] = RuntimeProtocol.ActIntent,
        [typeof(ActEnded)] = RuntimeProtocol.ActOutcome,
        [typeof(QuestionSent)] = RuntimeProtocol.QuestionSent,
        [typeof(Answered)] = RuntimeProtocol.Answered,
        [typeof(CutOff)] = RuntimeProtocol.ActCutOff,
        [typeof(TurnEnded)] = RuntimeProtocol.TurnEnded,
        [typeof(Closed)] = RuntimeProtocol.Closed,
        [typeof(RunWaiting)] = RuntimeProtocol.RunWaiting,
        [typeof(RunClosed)] = RuntimeProtocol.RunClosed,
        [typeof(Became)] = RuntimeProtocol.Became,
        [typeof(Streamed)] = RuntimeProtocol.Streamed,
        [typeof(Silent)] = RuntimeProtocol.Silent,
    };

    static readonly Dictionary<string, Type> Kept = Kinds.ToDictionary(k => k.Value, k => k.Key);

    static SessionFact()
    {
        if (!Kept.Keys.ToHashSet().SetEquals(RuntimeProtocol.Facts))
            throw new InvalidOperationException("The charter and the session decoders disagree on runtime facts.");
    }

    public static IEnumerable<string> Watched => Kept.Keys;

    public static SessionFact Read(Message m) => ((SessionFact)JsonSerializer.Deserialize(m.Body, Kept[m.Kind], Wire)!) with { Re = m.Re };

    [JsonIgnore]
    public string Kind => Kinds[GetType()];

    [JsonIgnore]
    internal long? Re { get; init; }

    public Message ToMessage() => new(Kind, Session) { Re = Re, Body = JsonSerializer.Serialize(this, GetType(), Wire) };
}
