using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Work.WorkProtocol;

namespace Daoris.Work;

/// <summary>What a session had just told the person when it stopped for them: the question, whole, that their next words answer.</summary>
public sealed record LastSaid(string Session, string Text);

/// <summary>Who does a task: the role it is done in, and the companion who does it where that is somebody in particular.</summary>
public sealed record Hands(string Role, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Companion = null);

/// <summary>A seat names the channel of a root note (note 53), never another author.</summary>
public sealed record Note(string Author, string Text, string? Action = null, string? Seat = null)
{
    /// <summary>The writer's session the person said this in, as an ordinary message there, rather than on the board; for what a task brought back,
    /// the session that ran it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Session { get; init; }
    /// <summary>Its number in that session, by which the person changes it or takes it back while it waits.</summary>
    internal int Entry { get; init; }
    /// <summary>What these words of the person answered, without which "the second one" says nothing to whoever reads it next. It is the
    /// session's, never the person's.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LastSaid? Answers { get; init; }
    /// <summary>New versions of the request's files a change brings, each replacing the one of its name.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableList<Material>? Materials { get; init; }
    /// <summary>The files its words name, as an agent handed them back. Whoever is given the words is given these too.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<KeptFile>? Files { get; init; }
    /// <summary>The task whose return this note tells. Its newest answer stands in place of the ones before.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Task { get; init; }
    /// <summary>How the task stood when Work told someone that it does not move, and whom (note 77).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Standing? Standing { get; init; }
    /// <summary>Whom the task was given to with this note.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Hands? To { get; init; }
    /// <summary>When it went on the record: a start or an offer carries the notes up to its own time.</summary>
    internal long At { get; init; }
    internal bool Stops => Action is "stop" or "pause";
    /// <summary>Whoever is at the task, or about to start on it, is let go.</summary>
    internal bool LetsGo => Stops || Action == Reassigned;
    /// <summary>Part of the request from here on: a change, or whatever the person said on the task by any door.</summary>
    internal bool Directs => Action == "redirect" || Added;
    /// <summary>The person's words beside the request, which change neither who writes it nor what is under way, but which every later reader judges by.</summary>
    internal bool Added => Action is null && Author == Person;
}

/// <summary>A file handed over with a request: its text as given (an empty file included), or the file itself where it is not one a model reads as
/// words. Its name marks where it came from. A later version under the same name replaces it as the next revision; the brief stays the words alone.</summary>
public sealed record Material(string Name, string Text)
{
    /// <summary>The file as Daoris keeps it. Its text is then empty.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public KeptFile? File { get; init; }
    public int Revision { get; init; } = 1;
    /// <summary>Who handed it over: the person, or the agent that opened or changed the request.</summary>
    [JsonInclude] public string? From { get; internal init; }

    internal string Label => $"{Name}, version {Revision}";
    // A kept file never changes, so its path stands for what it holds.
    internal string Content => File?.Path ?? Text;
    internal bool Same(Material other) => Name == other.Name && Content == other.Content;

    /// <summary>Each file under its name, version and who handed it over, as every agent reads it (<see cref="NamedFile"/>).</summary>
    public static string Render(IEnumerable<Material> materials) => string.Concat(materials.Select(m =>
        new NamedFile(m.Name, m.Revision, m.Text) { File = m.File, From = m.From }.Written()));

    /// <summary>What a session was told, as it was given: the words alone, and the files with them.</summary>
    public static (string Words, ImmutableList<Material> Materials) Read(string text, IReadOnlyList<KeptFile>? files)
    {
        var (words, named) = NamedFile.Read(text, files);
        return (words, [.. named.Select(f => new Material(f.Name, f.Text) { File = f.File, Revision = f.Revision, From = f.From })]);
    }

    /// <summary>The files after a change: each given replaces the one of its name, a new revision only if what it holds differs; the rest stay.</summary>
    internal static ImmutableList<Material> Replaced(ImmutableList<Material> kept, IEnumerable<Material> given, string from)
    {
        foreach (var file in given)
        {
            var at = kept.FindIndex(k => k.Name == file.Name);
            var next = file with { From = file.From ?? from, Revision = 1 };
            kept = at < 0 ? kept.Add(next) : kept[at].Content == file.Content ? kept : kept.SetItem(at, next with { Revision = kept[at].Revision + 1 });
        }
        return kept;
    }
}

public sealed record TaskPin(long Seq, string Commit, string Tree, string Head, bool Merged, string? Command, string? Hold);
public sealed record FixAttempt(TaskPin Before, IReadOnlyList<Check> Checks, string? Session = null, TaskPin? Submitted = null);

/// <summary>The writer's hand_back text, the files it named and the changes in effect when it was written. Plain results carry the
/// reader's verdict, and whether the person accepted them. A repository assignment carries its summary alongside the line's delivery evidence.</summary>
public sealed record Draft(string Text, string Writer, int Changes)
{
    // Included so the record's history reads a draft back as Work wrote it.
    [JsonInclude] public string? Reader { get; internal init; }
    [JsonInclude] public string? Verdict { get; internal init; }
    [JsonInclude] public string? Findings { get; internal init; }
    [JsonInclude] public ReaderCompletion? Ran { get; internal init; }
    /// <summary>The files handed back with it, where Runtime keeps them: they outlast the room they were made in.</summary>
    [JsonInclude, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public IReadOnlyList<KeptFile>? Files { get; internal init; }
    /// <summary>The person took this version as the result, whatever its reader found.</summary>
    [JsonInclude, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Accepted { get; internal init; }
    /// <summary>Which version of the task's result it is, counted from 1 over everything handed back with words or files.</summary>
    [JsonInclude, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int Number { get; internal init; }
    internal bool Empty => Text.Length == 0 && Files is not { Count: > 0 };
    /// <summary>As the next agent reads it: its text, then where each of its files is.</summary>
    internal string Whole => Text + Grounds.Handed(Files);
    /// <summary>When it was handed back, then when it was read: why a later attempt came back is newer.</summary>
    internal long At { get; init; }
    /// <summary>The newest fact its writer had, or the person as they took it. What changed since is not in it.</summary>
    internal long Through { get; init; }
    /// <summary>The writer's session was opened with its role's reviseOnce: a read fix of this draft can go back to the role once.</summary>
    internal bool Revise { get; init; }
    /// <summary>The files in their versions when it was written, which a part's reply names as received.</summary>
    internal ImmutableList<Material> Materials { get; init; } = [];
}

/// <summary>What a retrospective looks back on: a settled task, or what a project did between two times.</summary>
public sealed record Reviewed(string Repository,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Task = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? From = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? Until = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Workspace = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Room = null);

public sealed record BoardItem(string Repository, string Folder, string Branch, string Title, string Brief, string Role,
    string? Workspace = null, string? Parent = null, Reviewed? Retrospective = null)
{
    public bool Paused { get; internal init; }
    /// <summary>The conversation the person opened directly that this was handed out from, by its session. Its result is owed there, as a part's
    /// is to its lead, and no task stands for it: a task has a lead or a conversation, never both.</summary>
    [JsonInclude, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Conversation { get; internal init; }
    /// <summary>This is such a conversation itself, as it hands work out (<see cref="Board.Talking"/>), and no task.</summary>
    internal bool Talks { get; init; }
    /// <summary>The room of the workspace it is in. The two together say which room: another workspace's of the same name is another. No repository's
    /// work is in one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Room { get; init; }
    /// <summary>Who writes it, by the id the person's settings name them by. Its reader and whoever a part goes to are someone else.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Companion { get; init; }
    /// <summary>Whose words the brief is, from the opening's own stamp: the person, the session that handed the work on, or Work.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? From { get; internal init; }
    /// <summary>The request a part on its lead's line serves, as it stood at the split. The brief is this task's own words alone.</summary>
    internal ImmutableList<Statement> Serves { get; init; } = [];
    /// <summary>The files handed over with this request, each in its current version.</summary>
    [JsonInclude] public ImmutableList<Material> Materials { get; internal init; } = [];
    /// <summary>Those it was opened with. Each note since says what it brought.</summary>
    internal ImmutableList<Material> Opening { get; init; } = [];
    /// <summary>What it was given that the person has changed or taken back since, in the order it was.</summary>
    internal ImmutableList<Correction> Corrections { get; init; } = [];
    internal Heard Heard => new(Opening, Notes) { Corrections = Corrections };
    /// <summary>The writers a restart took one after another. Any other reason to start ends the run of them.</summary>
    internal int Replacements { get; init; }
    /// <summary>Who had it until it was given to somebody else, whose first start says so.</summary>
    internal Predecessor? Relieved { get; init; }
    internal sealed record Predecessor(string Session, string As, string By);
    // Runtime can relay a conversation before Work records the accepted start.
    internal string? StartingWriter { get; init; }
    public string? LastSession { get; internal init; }
    // A change can be offered to the writer and several helpers at once. Each reply settles only its own attempt.
    internal sealed record Failure(long Attempt, string Reason, DateTimeOffset Since, DateTimeOffset? Next);
    internal ImmutableList<Failure> Failures { get; init; } = [];
    internal Failure? Failing => Failures.Count == 0 ? null : Failures[0];
    internal Failure? FailureOf(long attempt) => Failures.Find(f => f.Attempt == attempt);
    /// <summary>The earliest retry time Work recorded for an outstanding call. Delivery records no time.</summary>
    [JsonIgnore] public DateTimeOffset? RetryAt => Failing?.Next;
    internal bool Settling { get; init; }
    public string DisplayState => Paused ? "paused" : Status;
    /// <summary>Work with no repository: no registration, copy history or checks, only a room, a writer and a reader.</summary>
    [JsonIgnore] public bool Plain => Repository.Length == 0;
    /// <summary>Plain work in a folder the person chose (note 110). Its writer changes that folder itself. Nothing there is copied, checked or landed.</summary>
    [JsonIgnore] public bool InPlace => Plain && Folder.Length > 0;
    /// <summary>Work a lead or a conversation handed to a role at a place. It starts by itself, once the tasks it needs are back, and owes its result
    /// to whoever handed it out.</summary>
    public bool Part => Parent is not null || Conversation is not null;
    /// <summary>The row of whoever handed it out, which its result answers.</summary>
    [JsonIgnore] public string? Answers => Parent is { } lead ? $"task/{lead}" : Conversation is { } conversation ? $"session/{conversation}" : null;
    /// <summary>A part on its lead's own line: its checkout starts from the lead's branch and its commits go back to the lead, whose submission is
    /// checked once as a whole. Any other part in a repository goes through that repository's own checks and landing.</summary>
    [JsonInclude] public bool Within { get; internal init; }
    /// <summary>A part handed to a repository its lead's setting let it make: until <see cref="Enrolled"/> gives its folder and main line,
    /// its staffing first has Copies make it and Configuration register it.</summary>
    [JsonInclude] public bool Create { get; internal init; }
    internal bool Unmade => Create && Folder.Length == 0;
    /// <summary>The tasks whose results this part starts with.</summary>
    [JsonInclude] public ImmutableList<string> Needs { get; internal init; } = [];
    internal Note? Direction => Notes.FirstOrDefault(n => n.Action == "redirect");
    internal string Request => Direction?.Text ?? Brief;
    /// <summary>When its words were last given: its opening, or the latest change of them.</summary>
    internal long Asked { get; init; }
    /// <summary>Why a writer starts as soon as nothing holds the task: its opening, a change, what came back, words the last writer never read, or
    /// a pause that interrupted one.</summary>
    internal string? Due { get; init; }
    /// <summary>What a part starts for once the tasks it needs are back.</summary>
    internal string? Held { get; init; }
    /// <summary>Its own lead stopped it, or ended, and no longer waits for it.</summary>
    [JsonIgnore] public bool Dropped { get; internal init; }
    /// <summary>What the last writer said as it stopped to wait, until a result is handed back.</summary>
    internal Note? Left { get; init; }
    [JsonIgnore] public bool Answered => Part && Status == "done" && Draft is not null;
    /// <summary>The branch that keeps this task's commits after its checkout went back without a landing.</summary>
    [JsonInclude, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Unlanded { get; internal init; }
    public Draft? Draft { get; internal init; }
    /// <summary>The last version handed back, once another writer goes on from it, until a new one is. It stays on show meanwhile (note 222).</summary>
    internal Draft? Earlier { get; init; }
    /// <summary>That version where it is plain work's and nobody has approved it. It goes whole into each start until a new one is handed back, whether
    /// a reader, a change or a lost writer sent the work on.</summary>
    internal Draft? Revising => Plain && !ReferenceEquals(Earlier, LastApproved) ? Earlier : null;
    /// <summary>How many versions have been handed back.</summary>
    internal int Versions { get; init; }
    /// <summary>The changes a read fix was sent back to its role under, which have had their one revision, whoever writes next and however often
    /// Daoris restarts.</summary>
    internal int Revised { get; init; } = -1;
    /// <summary>The newest version there is, also while a writer works on the next one, approved or not.</summary>
    [JsonIgnore] public Draft? Latest => Draft is { Empty: false } ? Draft : Earlier;
    /// <summary>Why <see cref="Latest"/> is not the version to go by, though no newer one is back (note 222). <c>changed</c>: the request has moved past
    /// it and the next version is on its way. <c>behind</c>: the same, and nobody is at it. <c>revising</c>: the next version is on its way with the
    /// request as it was. None while it stands.</summary>
    [JsonIgnore] public string? Overtaken => Latest is not { } latest ? null : (Board.Outgrown(this, latest), Coming) switch
    {
        (true, true) => "changed", (true, false) => "behind", (false, true) => "revising", _ => null,
    };
    // The next version comes without anyone asking again.
    bool Coming => !Paused && !Stopping && (Due is not null || Held is not null || Status is "staffing" or "working" or "waiting"
        || Status == "checking" && Delivery is "fix" or "revise" or "redirected");
    /// <summary>What was being read until this change is not what will be decided on: the request moved, or it is read again with the words added to it.
    /// Whoever read it is let go, and has not failed.</summary>
    public bool OvertookReading(BoardItem before) => before is { Status: "checking", Delivery: null } && (Status == "staffing" || Status == "checking"
        && (Claim != before.Claim || Rereading && !before.Rereading || Due == "redirect" && before.Due != Due));
    // A person can refer to the wording of the last result even after the next writer has started.
    internal Draft? LastApproved { get; init; }
    internal bool Editable => !Paused && Status is "ready" or "working";
    internal bool Claimable => !Paused && !Settling && Status is "ready" or "readyToLand" or "person";
    /// <summary>A lead that can still use an answer: neither submitted nor ended.</summary>
    internal bool Open => !Paused && !Stopping && ReturnTo is null && Status is "ready" or "waiting" or "staffing" or "working";
    public string Id { get; internal init; } = "";
    public string Status { get; internal init; } = "ready";
    public string? Holder { get; internal init; }
    public IReadOnlyList<string> Affected { get; init; } = [Repository];
    public DependencyCoverage Coverage { get; init; }
    public ImmutableList<string> Children { get; internal init; } = [];
    /// <summary>What it goes on after: the parts it has out, the tasks it needs before it starts, and those a wait named.</summary>
    [JsonInclude] public ImmutableList<string> WaitingFor { get; internal init; } = [];
    public ImmutableList<Note> Notes { get; internal init; } = [];
    public string? Delivery { get; internal init; }
    /// <summary>Why Delivery could not take it further, in its newest words. Their first line says it alone.</summary>
    [JsonIgnore] public string? Undelivered => Notes.FirstOrDefault(n => n.Author == DeliveryProtocol.Author)?.Text;
    public string? Commit => Pin?.Commit;
    [JsonIgnore] public TaskPin? Pin { get; internal init; }
    [JsonIgnore] public TaskPin? Previous { get; internal init; }
    [JsonIgnore] public FixAttempt? Fix { get; internal init; }
    internal string? Expected { get; init; }
    internal bool CanLand => Claimable && Status == "readyToLand" && Pin is not null && LastSession is not null;
    /// <summary>The person can take the newest version of plain work as its result while no writer is at it, read or not. A part answers its lead,
    /// and a repository's change its own checks.</summary>
    internal bool CanAccept => Plain && !Part && Holder is null && !Settling && Status is "ready" or "waiting" or "checking" or "person" && Latest is not null;
    /// <summary>Somebody else can go on with it. What is being read or checked has nobody to relieve, and what is over is sent on with new words.</summary>
    internal bool CanReassign => Retrospective is null && ReturnTo is null && Status is "ready" or "waiting" or "staffing" or "working" or "readyToLand" or "person";
    internal bool CanAbandon => Holder is null && !Paused && Status is "ready" or "waiting" or "readyToLand" or "person";
    public ImmutableList<Requirement> Requirements { get; internal init; } = [];
    public ImmutableList<LandingProof> Landings { get; internal init; } = [];
    /// <summary>Nothing more is to come of it, unless words given since send it on.</summary>
    [JsonIgnore] public bool Settled => Holder is null && Due is null && Status is "done" or "abandoned";
    internal bool Stopping { get; init; }
    internal bool LettingGo => Stopping || Due == Reassigned;
    /// <summary>It was stopped and nobody is at it: it asks for nothing until someone sends it on.</summary>
    [JsonIgnore] public bool Halted => Stopping && !Paused && Holder is null && Status is "ready" or "readyToLand" or "person";
    /// <summary>A project's request changed while Delivery checked the old one: that check can no longer finish it.</summary>
    internal bool Redirecting => Due is not null && Status == "checking" && !Plain;
    /// <summary>The person added to a project's request while it was read, so that check lets go and the same change is read again (note 209).</summary>
    internal bool Rereading { get; init; }
    internal long Claim { get; init; }
    internal string? ReturnTo { get; init; }
    [JsonIgnore] public long Version { get; internal init; }
    /// <summary>When it came to its present state, holder or wait.</summary>
    internal DateTimeOffset Since { get; init; }
    /// <summary>Where it stands and where each unfinished part does, given to whoever reads the board.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Standing? Standing { get; internal init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, Standing>? Standings { get; internal init; }
    /// <summary>The sessions that read its submission.</summary>
    internal ImmutableList<string> Readers { get; init; } = [];
    internal Told? Told { get; init; }
    /// <summary>The holder already asked once to hand back.</summary>
    internal string? Reminded { get; init; }
    /// <summary>What its writers did that the task's folder does not show, or that has no known result, in the order begun. Whoever goes on with the
    /// task is told. A reader is not: it judges the result, with the <see cref="Evidence"/>.</summary>
    [JsonIgnore] public ImmutableList<TaskAct> Acts { get; internal init; } = [];
    /// <summary>What colleagues, helpers and outside tools gave its writers, for the next writer and for the reader of the result.</summary>
    internal ImmutableList<Evidence> Evidence { get; init; } = [];
    /// <summary>Those that may have taken effect with nothing on the record to say so. The present holder's own may still be under way.</summary>
    [JsonIgnore] public IEnumerable<TaskAct> Unproven => Acts.Where(a => a.Receipt == Receipt.Unknown || a.Receipt == Receipt.Open && a.Writer != Holder);
}

/// <summary>The work people and agents share, as the record tells it: every task with who has it, what it waits for, what was said on it and what came back.
/// Work itself, the window and the record's history all read it here, and so can any other reader. Each of them gives every fact to
/// <see cref="Take"/>, so no two can come to a different board. The bus orders simultaneous edits.</summary>
public sealed partial class Board
{
    /// <summary>What was done for a task and given to its writers (<see cref="BoardItem.Acts"/>). There are many, and a reader that shows none of it can
    /// leave them out.</summary>
    public static IReadOnlyList<string> Doings { get; } = [ActIntent, ActOutcome, ActCutOff, RuntimeProtocol.Answered];

    /// <summary>What Work owes a session or a service, and why it is still owed.</summary>
    public static IReadOnlyList<string> OwedFacts { get; } = [Offered, Retrying, Cleared, Copied, Made, DeliveryProtocol.Retrying];

    /// <summary>Every fact that moves the board: what is recorded about the tasks, and what is asked of, said in and done by the sessions that work on
    /// them. A reader takes them all, from the first on record.</summary>
    public static IReadOnlySet<string> Watched { get; } = new HashSet<string>([.. WorkProtocol.Facts, .. OwedFacts, DeliveryProtocol.Pinned, DeliveryProtocol.Checked,
        DeliveryProtocol.Landing, DeliveryProtocol.Finished, Requested, Branched, Entered, Revised, Unsaid, Became, TurnStarted, Taken, Closed, .. Doings]);

    /// <summary>What one fact did: the task it is about, before it and after it. Both are the same where nothing of the task changed, and there is none
    /// where the fact is about none.</summary>
    public readonly record struct Step(BoardItem? Before, BoardItem? Task);

    /// <summary>Takes in the next fact of the record. One that is not <see cref="Watched"/> does nothing. <paramref name="said"/> is the session's fact
    /// where the reader has read it already.</summary>
    public Step Take(Stored row, SessionFact? said = null)
    {
        touched.Clear();
        var message = row.Message;
        if (!Watched.Contains(message.Kind)) return default;
        if (message.Kind == Learned)
        {
            // A lesson is its place's: it changes no task. It names the one it came from, or none where that was a conversation.
            (Latest, time) = (row.Seq, row.At);
            var source = Find(Guidance.Fold(message).Task);
            return new(source, source);
        }
        if (said is not null || SessionFact.Watched.Contains(message.Kind)) return Observe(said ?? SessionFact.Read(message), row);
        var before = Find(message.Subject);
        return new(before, Fold(message, row.Seq, row.At));
    }

    readonly Dictionary<string, BoardItem> items = [];
    public Guidance Guidance { get; } = new();
    /// <summary>The newest fact folded. What a change leads to is worked out on a copy that counts on from here.</summary>
    internal long Latest { get; private set; }
    // When it was recorded: the only clock the board has.
    DateTimeOffset time;
    readonly List<string> touched = [];
    /// <summary>The tasks the last fact altered: its own, every lead above it, and whoever waited for it with every lead above them.</summary>
    public IEnumerable<BoardItem> Touched => touched.Select(id => items[id]);

    public Board() { }

    /// <summary>A copy to work out on what a change leads to. Lessons are only read there.</summary>
    internal Board(Board from)
    {
        (items, pending, helpers, last, given) = (new(from.items), new(from.pending), new(from.helpers), new(from.last), new(from.given));
        spoken = new(from.spoken);
        // Lessons and conversations change only by facts of others.
        (Guidance, talks, Latest, time) = (from.Guidance, from.talks, from.Latest, from.time);
    }

    /// <summary>Every lesson recorded, in the order recorded: additions, replacements and withdrawals alike.</summary>
    public IReadOnlyList<Lesson> Lessons => Guidance.All;

    /// <summary>Every assignment gets shared project lessons. Only the role's own writers get its private practice,
    /// and only the companion at work what that one learned.
    /// A reader's guidance is the project's as it stood apart from the work it checks: what an agent wrote there of its own, a replacement and a
    /// withdrawal included, is for later work, or an author could set the rule its own result is read by.</summary>
    public IReadOnlyList<Lesson> LessonsFor(BoardItem task, bool reader = false)
    {
        var own = reader ? Tree(task) : null;
        var writes = !reader && task.Retrospective is null;
        return Guidance.At(task.Workspace, task.Repository, writes ? task.Role : null, writes ? task.Companion : null,
            l => own is null || !WrittenWithin(l, own));
    }

    /// <summary>What an agent wrote of its own while it worked on this request, rather than the person's words or anyone's from elsewhere.</summary>
    internal bool WrittenWithin(Lesson lesson, string tree) => !lesson.PersonSaid && lesson.Author != Person
        && Find(lesson.Task) is { } source && Tree(source) == tree;

    /// <summary>The snapshot a start pins, or null when there is nothing to hand.</summary>
    internal string? Pinned(BoardItem task, bool reader = false) =>
        LessonsFor(task, reader) is { Count: > 0 } given ? JsonSerializer.Serialize(given, JsonSerializerOptions.Web) : null;

    /// <summary>The person's own words in this request: the brief when the person opened it, and what the person said on it.</summary>
    internal static bool PersonSaid(BoardItem task, string text) =>
        task.From == Person && task.Brief.Contains(text, StringComparison.Ordinal)
        || task.Notes.Any(n => n.Author == Person && n.Text.Contains(text, StringComparison.Ordinal));
    public IEnumerable<BoardItem> Roots => items.Values.Where(t => t.Parent is null).OrderByDescending(t => t.Version);
    public BoardItem this[string id] => items[id];
    public IEnumerable<BoardItem> All => items.Values;
    public BoardItem? Find(string id) => items.GetValueOrDefault(id);

    // Replay the writer's input from the same offer, operation key and turn in Work and Views.
    // Only a receipt for that input can retire it. Retries change the key of the same offer.
    readonly Dictionary<string, ImmutableDictionary<string, int?>> pending = [];

    BoardItem Owe(Message change, long seq)
    {
        Fail(change);
        touched.Add(change.Subject);
        var task = this[change.Subject];
        if (task.Holder is not { } session) return task;
        var inputs = pending.GetValueOrDefault(session, ImmutableDictionary<string, int?>.Empty);
        // No result depends on a notice having been read: it only says how things stand.
        if (change.Kind == Offered && change.Body == session && change.Text is not null && change.Attrs[Notice] is null)
            pending[session] = inputs.SetItem(CallKey(seq), null);
        else if (Retried(change, seq) is { } call && inputs.TryGetValue(call.Was, out var entry))
            pending[session] = inputs.Remove(call.Was).SetItem(call.Now, entry);
        return task;
    }

    public bool WaitingOnTeam(BoardItem task) => !task.WaitingFor.IsEmpty || task.Holder is { } holder && Unread(holder);

    /// <summary>Words Work sent the session that it has not taken up yet.</summary>
    internal bool Unread(string holder) => pending.ContainsKey(holder);

    BoardItem? Receive(SessionFact fact, ImmutableDictionary<string, int?> inputs)
    {
        if (fact is SessionFact.Entered { Entry: { Kind: Entry.Message, OperationId: { } key } message }
            && message.From == Author && inputs.ContainsKey(key))
            pending[fact.Session] = inputs = inputs.SetItem(key, message.N);
        int? received = fact switch
        {
            SessionFact.TurnStarted turn => turn.Input,
            SessionFact.Taken live => live.Entry,
            _ => null,
        };
        if (received is null || inputs.FirstOrDefault(i => i.Value == received).Key is not { } sent) return null;
        inputs = inputs.Remove(sent);
        if (inputs.IsEmpty) pending.Remove(fact.Session);
        else pending[fact.Session] = inputs;
        return Holding(fact.Session);
    }

    // A helper can outlive its parent. Keep its root until its own close, including
    // helpers started before the writer's claim made it onto the board.
    readonly Dictionary<string, string> helpers = [];
    internal string RootOf(string session) => helpers.GetValueOrDefault(session, session);
    internal IEnumerable<string> Helpers(string root) => helpers.Where(h => h.Value == root).Select(h => h.Key);

    /// <summary>The task a session holds as its writer; never a helper's, a reader's or a part's lead.</summary>
    public BoardItem? Holding(string session) => All.FirstOrDefault(t => t.Holder == session
        || t.Status == "staffing" && t.StartingWriter == session);

    // The last thing each session said in its turn, whether it stopped there with no answer yet, and the entry that answered it.
    readonly Dictionary<string, (string Text, bool Open, int By)> last = [];

    // What each writer has said in its own conversation, for whoever goes on when it hands nothing back: the latest that fits, in order, with how much was left out.
    readonly Dictionary<string, Spoken> spoken = [];
    sealed record Spoken(ImmutableList<string> Texts, int Dropped)
    {
        internal Spoken And(string text)
        {
            var (texts, dropped) = (Texts.Add(text), Dropped);
            for (var size = texts.Sum(t => t.Length); texts.Count > 1 && size > Grounds.NotesBound; dropped++) (size, texts) = (size - texts[0].Length, texts.RemoveAt(0));
            return new(texts, dropped);
        }
        internal string? Except(HashSet<string> known) => Texts.RemoveAll(known.Contains) is not { IsEmpty: false } left ? null
            : (Dropped == 0 ? "" : $"[{Dropped} earlier {(Dropped == 1 ? "passage" : "passages")} left out]\n\n") + string.Join("\n\n", left.Select(Grounds.Cut));
    }

    void Hear(SessionFact fact)
    {
        if (fact is SessionFact.Entered { Entry: { Kind: Entry.Said, Text: var words } }) last[fact.Session] = (words, false, 0);
        else if (fact is SessionFact.Became { State: SessionState.WaitingOnPerson }) Mark(fact.Session, open: true);
        // An answer taken back leaves the question to the next words.
        else if (fact is SessionFact.Unsaid gone && last.TryGetValue(fact.Session, out var asked) && asked.By == gone.Entry) Mark(fact.Session, open: true);
        // Its next turn asks for itself.
        else if (fact is SessionFact.TurnStarted or SessionFact.Closed) last.Remove(fact.Session);
        if (fact is SessionFact.Requested { Parent: null, ReadOnly: false, Lease: not null }) spoken[fact.Session] = new([], 0);
        else if (fact is SessionFact.Entered { Entry: { Kind: Entry.Said, Text: var more } } && spoken.TryGetValue(fact.Session, out var before)) spoken[fact.Session] = before.And(more);
    }

    void Mark(string session, bool open, int by = 0)
    {
        if (last.TryGetValue(session, out var said)) last[session] = (said.Text, open, by);
    }

    // What the person's words on a task answer, once, wherever they are said, whether or not its writer has parts out as well.
    LastSaid? Answered(BoardItem task) => task.Holder is { } holder ? Answered(holder) : null;

    /// <summary>What the person's next words in this session answer, once. Said there, they are this entry of it.</summary>
    internal LastSaid? Answered(string session, int entry = 0)
    {
        if (!last.TryGetValue(session, out var said) || !said.Open) return null;
        Mark(session, open: false, entry);
        return new(session, said.Text);
    }

    // What a session's fact says of the work: a reader or a helper that joins it, what was done for it, the release of a lead's folder, and
    // what the person said to a writer in its own session, which goes on the task it holds as the person's words with what they
    // answered (Work's own words to the session, a redirect's among them, are already on the task as what they are).
    Step Observe(SessionFact fact, Stored row)
    {
        var version = row.Seq;
        // The next planned offer must sort after the receipt it carries, even when no task note intervened.
        (Latest, time) = (version, row.At);
        Join(fact);
        if (Do(fact, row) is { Task: not null } done) return done;
        Hear(fact);
        Converse(fact);
        if (fact is SessionFact.Requested { Parent: null, ReadOnly: false, Lease: not null, Task: { } id }
            && Find(id) is { Status: "staffing" } starting)
            items[id] = starting with { StartingWriter = fact.Session };
        // The bound is on consecutive interruptions. A writer that finished a reply is past the restart loop.
        // This counter is private to recovery. The reply doesn't change the task the person can act on.
        if (fact is SessionFact.Became { State: SessionState.WaitingOnPerson }
            && last.ContainsKey(fact.Session) && Holding(fact.Session) is { Replacements: > 0 } resumed)
            items[resumed.Id] = resumed with { Replacements = 0 };
        if (fact is SessionFact.Entered { Entry: { Kind: Entry.Message, From: Person } said })
        {
            if (Holding(fact.Session) is not { } held) return default;
            // A file given there is part of the request from here on, as one given with a change is: the next writer and the reader have it too.
            return new(held, Update(Reads(held, held.Heard.Say(new(said.From, "", Seat: said.Seat)
                { Session = fact.Session, Entry = said.N, Answers = Answered(fact.Session, said.N), At = version }, said.Text, said.Files)), version));
        }
        if (fact is SessionFact.Revised or SessionFact.Unsaid) return Correct(fact, version);
        if (pending.TryGetValue(fact.Session, out var inputs) && Receive(fact, inputs) is { } delivered) return new(delivered, delivered);
        if (fact is SessionFact.Requested { Parent: { } parent })
            helpers.Add(fact.Session, RootOf(parent.Session));
        if (fact is not SessionFact.Closed || !helpers.Remove(fact.Session, out var root) || helpers.ContainsValue(root))
            return default;
        var released = All.FirstOrDefault(t => t.Settling && t.LastSession == root);
        return released is null ? default : new(released, Update(released with { Settling = false }, version));
    }

    static BoardItem Reads(BoardItem task, Heard heard) => task with { Notes = heard.Notes, Materials = heard.Materials };

    /// <summary>A task and whoever handed it out, up to the one that began it.</summary>
    public IEnumerable<BoardItem> Lineage(BoardItem task)
    {
        for (BoardItem? current = task; current is not null; current = current.Parent is { } id ? Find(id) : null)
            yield return current;
    }

    /// <summary>A task and the parts within its line, each lead before its parts in the order handed out. A part sent to another place heads a
    /// line of its own there.</summary>
    public IEnumerable<BoardItem> Line(BoardItem head) => Walk(head, part => part.Within);

    /// <summary>A task and what was handed out from it, each lead before its parts in the order handed out. A part that <paramref name="follow"/>
    /// leaves out goes with all below it.</summary>
    public IEnumerable<BoardItem> Walk(BoardItem head, Func<BoardItem, bool>? follow = null)
    {
        var next = new Stack<BoardItem>();
        next.Push(head);
        while (next.TryPop(out var task))
        {
            yield return task;
            foreach (var part in task.Children.Reverse().Select(c => items[c])) if (follow?.Invoke(part) != false) next.Push(part);
        }
    }

    /// <summary>The request everything handed out from it is work on, by its first task's id.</summary>
    internal string Tree(BoardItem task) => Root(task).Id;

    /// <summary>The task it all began with.</summary>
    public BoardItem Root(BoardItem task) => Lineage(task).Last();

    /// <summary>The heads of the lines that work in a repository, most recently changed first: its roots and the parts handed to it.</summary>
    public IEnumerable<BoardItem> Heads(string repository) =>
        items.Values.Where(t => t.Repository == repository && !t.Within).OrderByDescending(t => t.Version);

    /// <summary>The same for a project with no repository: the work of its workspace, or of one room there. No workspace is the work of none.</summary>
    public IEnumerable<BoardItem> Heads(string? workspace, string? room) =>
        Heads("").Where(t => t.Workspace == workspace && (room is null || t.Room == room));

    /// <summary>Whether two tasks are on one board: a repository's, or that of a workspace, whose rooms share it.</summary>
    internal static bool Beside(BoardItem task, BoardItem other) =>
        other.Repository == task.Repository && (!task.Plain || other.Workspace == task.Workspace);

    internal BoardItem Head(BoardItem task) => Lineage(task).First(t => !t.Within);

    /// <summary>Whoever goes on only once this task is back.</summary>
    internal BoardItem[] Waiters(string id) => [.. items.Values.Where(t => t.WaitingFor.Contains(id))];

    /// <summary>One fact about a task. One that is planned and not on the record yet stands at the time of the newest fact there.</summary>
    internal BoardItem Fold(Message change, long version, DateTimeOffset? at = null)
    {
        (Latest, time) = (version, at ?? time);
        touched.Clear();
        if (OwedFacts.Contains(change.Kind)) return Owe(change, version);
        var prior = Find(change.Subject);
        var next = After(change, version);
        if (ReferenceEquals(next, prior)) return next;
        dependents = null;
        targets.Clear();
        if (prior?.Holder is { } holder && next.Holder is null)
        {
            // Words the last writer never read are the next one's reason to start.
            if (change.Kind == Released && !next.Stopping && Unread(holder)) next = next with { Due = next.Due ?? "woken" };
            pending.Remove(holder);
            next = next with { Settling = helpers.ContainsValue(holder) };
            // A draft or a title that stands only in the conversation is progress too. What the person answered is on the request already, with the answer.
            if (spoken.Remove(holder, out var said) && change.Kind == Released && next.Left?.Author != SessionPrefix + holder
                && said.Except([.. next.Notes.Where(n => n.Answers?.Session == holder).Select(n => n.Answers!.Text)]) is { } words)
                next = next with { Left = new(SessionPrefix + holder, words, Yielded) { At = version } };
        }
        next = Update(next, version);
        if (prior is null && next.Conversation is { } conversation) given[conversation] = given.GetValueOrDefault(conversation, []).Add(next.Id);
        if (next.Parent is { } parent && Find(parent) is { } lead)
        {
            if (prior is null) lead = items[parent] = lead with { Children = lead.Children.Add(next.Id) };
            // A lead waits for a part from the time it is handed out until it is back, and again when it is sent on, but not for one it let go.
            var waits = !next.Settled && !next.Dropped && !lead.Settled && (!lead.Stopping || lead.Paused);
            if (waits && !lead.WaitingFor.Contains(next.Id))
                items[parent] = Timed(lead, lead with { WaitingFor = lead.WaitingFor.Add(next.Id), Status = lead.Status == "ready" ? "waiting" : lead.Status });
            else if (next.Dropped && lead.WaitingFor.Contains(next.Id))
                items[parent] = Timed(lead, lead with { WaitingFor = lead.WaitingFor.Remove(next.Id) });
        }
        if (prior is { Settled: false } && next.Settled) Returns(next, version);
        return items[next.Id];
    }

    // Whoever waited for it stops waiting. The last return, or one without an answer, is a reason to go on, with a session at work told instead.
    // A saved task that only named a wait is ready again, and still nobody's until it is claimed.
    void Returns(BoardItem ended, long version)
    {
        foreach (var waiter in Waiters(ended.Id))
        {
            var left = waiter.WaitingFor.Remove(ended.Id);
            var next = waiter with { WaitingFor = left, Status = left.IsEmpty && waiter.Status == "waiting" ? "ready" : waiter.Status };
            if (waiter.Held is { } cause) next = left.IsEmpty ? next with { Due = cause, Held = null } : next;
            else if (waiter.Holder is null && (left.IsEmpty || ended.Status != "done") && (waiter.LastSession is not null || ended.Parent == waiter.Id))
                next = next with { Due = waiter.Due ?? "woken" };
            Update(next, version);
        }
    }

    // Every ancestor is a selectable subtree. A change below it invalidates
    // an earlier steering preview, even if the list of children is unchanged.
    BoardItem Update(BoardItem next, long version)
    {
        items[next.Id] = Timed(Find(next.Id), next);
        foreach (var task in Lineage(next).ToArray())
        {
            items[task.Id] = task with { Version = version };
            if (!touched.Contains(task.Id)) touched.Add(task.Id);
        }
        return items[next.Id];
    }

    // Since when a task stands as it does. A call that keeps failing and the readers of a submission belong to the state it leaves.
    BoardItem Timed(BoardItem? was, BoardItem next)
    {
        if (was is null) return next with { Since = time };
        if ((was.Status, was.Holder, was.Paused, was.Settling, was.WaitingFor.IsEmpty)
            != (next.Status, next.Holder, next.Paused, next.Settling, next.WaitingFor.IsEmpty)) next = next with { Since = time };
        return was.Status == next.Status ? next : next with { Failures = [], Readers = [] };
    }

    /// <summary>A request as the board holds it once opened: whose words it is and, for a part on its lead's line, the request it serves.</summary>
    internal BoardItem Asking(BoardItem item, string? author) => item with
    {
        // A retrospective's brief is Work's, whoever pressed for it.
        From = item.Retrospective is null && author is not null ? author : Author,
        Serves = item.Within && Find(item.Parent!) is { } lead ? Grounds.Within(lead) : [],
    };

    // A part starts for a reason once the tasks it needs are back.
    BoardItem Starting(BoardItem part, string cause)
    {
        var needs = part.Needs.RemoveAll(n => items[n].Settled);
        return needs.IsEmpty ? part with { Due = cause } : part with { Status = "waiting", WaitingFor = needs, Held = cause };
    }

    BoardItem After(Message change, long version)
    {
        T Read<T>() => JsonSerializer.Deserialize<T>(change.Body, JsonSerializerOptions.Web)!;
        var id = change.Subject;
        if (change.Kind == WorkProtocol.Opened)
        {
            var opened = Asking(Read<BoardItem>() with { Id = id, Asked = version }, (change.Attrs["author"] as Value.Text)?.V);
            opened = opened with { Opening = opened.Materials };
            return opened.Part ? Starting(opened, "open") : opened;
        }
        var task = items[id];
        if (change.Kind == ReadRetry)
            return Replacing(change.Body) is { } why && task.Plain && change.Re == task.Claim && task.Status == "checking" && !task.Stopping
                ? task with { Notes = task.Notes.Insert(0, new(Author, why) { At = version }) }
                : task;
        if (change.Kind == DeliveryProtocol.ReadBack) return Judged(task, change, version);
        if (change.Kind is DeliveryProtocol.Pinned or DeliveryProtocol.Checked or DeliveryProtocol.Landing or DeliveryProtocol.Finished)
        {
            if (change.Re != task.Claim || task.Status != "checking" || task.Delivery is not null) return task;
            // It moves again, so whatever call was failing has been answered.
            if (change.Kind != DeliveryProtocol.Finished) task = task with { Failures = [] };
            if (change.Kind == DeliveryProtocol.Landing)
            {
                var history = task.Landings;
                var proof = Read<LandingProof>();
                return task with { Landings = Landing(history) ? history.SetItem(0, proof) : history.Insert(0, proof) };
            }
            if (change.Kind == DeliveryProtocol.Pinned)
            {
                var candidate = Read<Candidate>();
                var pin = new TaskPin(version, candidate.Commit, candidate.Tree, candidate.Head,
                    candidate.Merged, candidate.Land, candidate.Hold);
                return task with { Pin = pin, Previous = task.Pin ?? task.Previous,
                    Fix = task.Fix is { Submitted: null } fix ? fix with { Submitted = pin } : task.Fix,
                    Requirements = [.. candidate.Checks.Select(check =>
                    new Requirement(candidate.Commit, candidate.Tree, check, "pending"))] };
            }
            if (change.Kind == DeliveryProtocol.Checked)
            {
                var result = Read<Requirement>();
                var commit = result.CarriedTo?.Commit ?? result.Commit;
                var tree = result.CarriedTo?.Tree ?? result.Tree;
                if (task.Pin?.Commit != commit || task.Pin.Tree != tree) return task;
                var index = task.Requirements.FindIndex(r => r.Check == result.Check);
                return index < 0 ? task : task with { Requirements = task.Requirements.SetItem(index, result) };
            }
            BoardItem Told() => change.Text is null ? task : task with { Notes = task.Notes.Insert(0, new(DeliveryProtocol.Author, change.Text) { At = version }) };
            // What a check had found as the stop or pause came is still there for whoever goes on.
            if (task.Stopping && change.Body != "landed") return Stopped(change.Body == "stopped" ? task : Told());
            // A changed request is written again. A landing cannot be taken back, so the change goes on from what landed.
            if (task.Redirecting && change.Body != "landed") return Stopped(task) with { Delivery = "redirected" };
            // The same change is read again with the words added. What its writer is to mend first it mends with them.
            if (task.Rereading && change.Body is not ("landed" or "fix")) return Stopped(task) with { Delivery = "reread" };
            if (change.Body == "stale") task = Unpinned(task);
            // Delivery names the requirements behind its findings. A landing
            // failure can request a fix even when every requirement passed.
            if (change.Body == "fix" && task.Pin is { } origin)
            {
                var targets = change.Attrs["checks"] is Value.Text text
                    ? JsonSerializer.Deserialize<Check[]>(text.V, JsonSerializerOptions.Web)! : [];
                task = task with { Fix = new(origin, targets) };
            }
            // A landing that beat a pause left nothing to resume.
            return Told() with { Delivery = change.Body, Due = change.Body == "landed" && task.Due == Interrupted ? null : task.Due };
        }
        if (change.Kind == Noted)
        {
            var note = Read<Note>() with { At = version };
            var materials = note.Materials is { } given ? Material.Replaced(task.Materials, given, note.Author) : task.Materials;
            // A change's versions are settled as it is made: its note keeps them for a session it reaches later, the record and its brief.
            if (note.Materials is { } brought) note = note with { Materials = Versions(materials, brought) };
            if (note.Directs && note.Author == Person) note = note with { Answers = Answered(task) };
            var next = Heard(task, note) with
            {
                Notes = task.Notes.Insert(0, note),
                Paused = note.Action == "pause" || task.Paused && note.Action is not ("resume" or "stop"),
                Stopping = note.Stops || task.Stopping && note.Action != "resume",
                Failures = note.Stops && task.Holder is not null ? [] : task.Failures,
                Left = note.Action == Yielded ? note : task.Left,
                Materials = materials,
            };
            return note.Action switch
            {
                // Nothing it handed out comes back to a stopped task; what it waited for elsewhere still holds it.
                "stop" when next.WaitingFor.RemoveAll(task.Children.Contains) is var waits =>
                    next with { Due = null, WaitingFor = waits, Status = waits.IsEmpty && task.Status == "waiting" ? "ready" : task.Status,
                        Dropped = task.Part && (note.Author == Author
                            || SessionOf(note.Author) is { } session && RootOf(session) == (task.Parent is { } lead ? items[lead].Holder : task.Conversation)) },
                // Whoever was at it, or checked what it submitted, is cut short, so the resume has someone go on. New words already due stay the reason.
                "pause" when task.Holder is not null || task.Status is "staffing" or "checking" => next with { Due = task.Due ?? Interrupted },
                "redirect" => Redirect(next, version),
                Reassigned => InOtherHands(next, note),
                // Its verdict and findings stay as they were read. Nothing the task still waited for can change what was accepted.
                Accepting => Ended(next) with { Draft = task.Latest! with { Accepted = true, Through = version }, Earlier = null, Left = null, Delivery = "accepted",
                    Paused = false, Stopping = false },
                _ => next,
            };
        }
        return change.Kind switch
        {
            // Staffing ends any earlier holder's tenure: a writer lost to a restart is not a holder a stop could reach.
            // A single Resume or redirect can fund several starts. Delivery keys its jobs by claim alone, so each start
            // Work makes takes its own fact's sequence; a person's claim is the request it answers.
            Staffing => Superseded(Unpinned(task)) with { Status = "staffing", Holder = null, StartingWriter = null, Stopping = false, Due = null, Failures = [],
                Claim = change.Text is null ? change.Re!.Value : version,
                // A replacement names the lost session. Resuming after a pause has no such predecessor.
                Replacements = change.Text == "resume" && change.Body.Length > 0 ? task.Replacements + 1 : 0,
                Delivery = task.Delivery == "fix" ? "fix" : null, Rereading = false },
            // A start that won the race with somebody else's is let go at once (Team), and theirs is still due.
            Claimed => task with { Holder = change.Body, LastSession = change.Body, StartingWriter = null, Status = "working", Failures = [],
                Due = task.Due == Reassigned ? task.Due : null, Relieved = task.Due == Reassigned ? task.Relieved : null,
                Fix = task.Fix is { Submitted: null } attempt ? attempt with { Session = change.Body } : task.Fix },
            WorkProtocol.Waiting => task with { Status = task.Holder is null ? "waiting" : task.Status,
                WaitingFor = [.. task.WaitingFor.Union(Read<ImmutableList<string>>())] },
            Changed => change.Body == "abandoned" ? Ended(task) with { Status = change.Body } : task with { Status = change.Body },
            // What a writer handed back: the result itself, or its account of the change it submitted, which a landing press and
            // words added to the request submit again unchanged. That second reading is a check of its own, so it has its own claim.
            Checking => Unpinned(change.Text is { } text ? Handed(task, change, text, version) : task) with { Holder = null, Status = "checking",
                Delivery = null, Rereading = false, Earlier = null, Left = null,
                Affected = ((Value.Texts)change.Attrs["affected"]!).V,
                Coverage = JsonSerializer.Deserialize<DependencyCoverage>(((Value.Text)change.Attrs["coverage"]!).V, JsonSerializerOptions.Web),
                Claim = change.Re ?? version, Expected = task.CanLand ? task.Commit : null, Stopping = false },
            // An accepted submission still owns the copy until Finished. Only an unsent
            // submission can be dropped here. A racing acceptance is settled by its reply.
            DeliveryProtocol.Cancelled when change.Text == Reread => task with { Rereading = true },
            DeliveryProtocol.Cancelled => Again(task) is var next && change.Text == "unsent" ? Stopped(next) with { Status = "ready" } : next,
            Released => (task.Stopping && (task.Status == "checking" || task.Plain && !task.Paused) ? Stopped(task) : task) with
            {
                Holder = null, Status = task.WaitingFor.IsEmpty ? "ready" : "waiting",
                // Its action keeps the reason out of the brief splits and analysis read; the next holder's start
                // carries it within the notes bound, else only counts it.
                Notes = change.Text is null ? task.Notes : task.Notes.Insert(0, new(Author, change.Text, Freed) { At = version }),
            },
            Returning => (change.Body == "abandoned" ? Ended(task) : task) with { Holder = null, Status = "returning", ReturnTo = change.Body,
                WaitingFor = [], Unlanded = change.Text,
                Delivery = task.Stopping && change.Body == "ready" ? "stopped" : task.Delivery == "readyToLand" ? null : task.Delivery },
            // Nothing is left to pause on a task that is over.
            Returned => task with { Status = task.ReturnTo!, ReturnTo = null, Paused = task.Paused && (task.ReturnTo == "ready" || task.Due is not null) },
            Enrolled => task with { Folder = change.Body, Branch = change.Text! },
            _ => throw new ArgumentException(change.Kind),
        };
    }

    // New words for a task. A session at work or about to start is told; otherwise a writer starts with them as soon as nothing is in the way: a
    // pause, a stop still under way, a check that must let go, or, for a part sent on, the tasks it needs. A saved task nobody has started keeps
    // them for its first writer.
    BoardItem Redirect(BoardItem task, long version)
    {
        var prior = items[task.Id];
        task = task with { Asked = version, Dropped = false, Stopping = task.Paused };
        if (task.Held is not null || !prior.Stopping && (task.Holder is not null || task.Status == "staffing")
            || !task.Plain && !task.Part && task.LastSession is null && task.Children.IsEmpty) return task;
        return prior.Settled && task.Part ? Starting(task, "redirect") : task with { Due = "redirect" };
    }

    // The same task with somebody else at it. Its space, its words and whoever waits for its result stay as they are. A part that is to start with
    // others' answers still waits for them.
    static BoardItem InOtherHands(BoardItem task, Note note) => task with
    {
        Role = note.To!.Role, Companion = note.To.Companion, Paused = false, Stopping = false, Dropped = false, Due = task.Held is null ? Reassigned : task.Due,
        Relieved = task.Relieved is { } first ? first with { By = note.Author } : task.LastSession is { } session ? new(session, Grounds.To(task), note.Author) : null,
    };

    static BoardItem Handed(BoardItem task, Message change, string text, long version)
    {
        var through = MadeFrom(change, version);
        var draft = new Draft(text, change.Body, Changes(task, through))
        {
            At = version, Through = through, Files = change.Attrs["files"] is Value.Text files
                ? JsonSerializer.Deserialize<IReadOnlyList<KeptFile>>(files.V, JsonSerializerOptions.Web) : null,
            Revise = change.Attrs["reviseOnce"] is Value.Text { V: "true" }, Materials = task.Materials,
        };
        return draft.Empty ? task with { Draft = draft } : task with { Draft = draft with { Number = task.Versions + 1 }, Versions = task.Versions + 1 };
    }

    // The next writer starts: what stood stays on show and goes into its start, an approved result for everyone on the task and any other draft of
    // plain work for the writer alone. A start that handed nothing back leaves both as they were.
    static BoardItem Superseded(BoardItem task) => task.Draft is not { Empty: false } last ? task with { Draft = null }
        : task with { Draft = null, Earlier = last, LastApproved = last.Verdict == "pass" || last.Accepted || task.Answered ? last : task.LastApproved };

    /// <summary>The request, or something it was given to go by, has changed since this version was written or taken. A correction that came back to
    /// where it was changed nothing.</summary>
    internal static bool Outgrown(BoardItem task, Draft draft) => task.Notes.Any(n => n.Action == "redirect" && n.At > draft.Through)
        || Correction.Told(task.Corrections.Where(c => c.At > draft.Through), null).Length > 0;

    // Why a writer starts once a pause that cut someone short is lifted.
    const string Interrupted = "resume";

    // Nothing holds an ended task and nothing is due from it.
    static BoardItem Ended(BoardItem task) => task with { WaitingFor = [], Held = null, Due = null };

    // Only the reading of the current claim decides plain work. A pass returns the result to the person; anything
    // else waits on them with the reader's findings, never a silent retry.
    static BoardItem Judged(BoardItem task, Message change, long version)
    {
        if (!task.Plain || change.Re != task.Claim || task.Status != "checking" || task.Delivery is not null || task.Draft is null)
            return task;
        if (task.Stopping) return Stopped(task);
        var report = JsonSerializer.Deserialize<ReadReport>(change.Body, JsonSerializerOptions.Web)!;
        // The same evidence a project's reading needs, less the proof copy.
        var writer = task.Draft.Writer;
        var (verdict, _, miss) = report.Judge(s => !string.IsNullOrWhiteSpace(s) && s != writer, null);
        // A reader that never started has no session to show.
        var draft = task.Draft with { At = version, Reader = report.Session.Length == 0 ? null : report.Session, Ran = report.Reader, Verdict = miss is null ? verdict.Verdict : null,
            Findings = miss ?? verdict.Findings };
        var passed = miss is null && verdict.Verdict == "pass";
        // A read fix with whole evidence goes back to a role allowed to revise, once for the changes it was read under.
        // One read under words its writer never had goes back with them, which is no revision of its own. Any other outcome, or a second fix,
        // waits for the person.
        var fix = miss is null && verdict.Verdict == "fix" && !task.Paused;
        var unheard = task.Notes.Any(n => n.Added && n.At > task.Draft.At);
        var revise = fix && (unheard || draft.Revise && task.Revised != draft.Changes);
        if (revise && !unheard) task = task with { Revised = draft.Changes };
        return task with { Draft = draft, Delivery = passed ? "done" : revise ? "revise" : "person",
            // Its action carries the findings into the next writer's start, so no one has to copy them into a change.
            Notes = passed ? task.Notes : task.Notes.Insert(0, new(Author, miss is null
                ? $"The reader asked for changes: {verdict.Findings}" : $"The draft was not read: {miss}", Freed) { At = version }) };
    }

    /// <summary>What a commit's words and submissions were made from: the newest fact known then. A correction that came between is still to be told.</summary>
    internal const string Through = "through";

    internal static long MadeFrom(Message change, long seq) => change.Attrs[Through] is Value.Number known ? (long)known.V : seq;

    /// <summary>The check lets go only to read the same change again, with what the person has added.</summary>
    internal const string Reread = "reread";

    /// <summary>The retry a restart caused, which asks for another reader rather than another attempt at the same one.</summary>
    internal const string LostReader = "lost";
    /// <summary>The retry a limit caused: the reader's account ran out, and another that is ready can read the same draft.</summary>
    internal const string LimitedReader = "limited";

    /// <summary>What each retry that asks for another reader says on the task; none for a retry of the same one.</summary>
    internal static string? Replacing(string cause) => cause switch
    {
        LostReader => "A replacement reader was requested after the restart.",
        LimitedReader => "A replacement reader was requested. The last one's account reached its limit.",
        _ => null,
    };

    internal static ImmutableList<Material> Versions(ImmutableList<Material> held, IEnumerable<Material> given) =>
        [.. given.Select(g => held.Find(m => m.Name == g.Name)!)];

    /// <summary>The changes to a request in effect when a draft was written, those of the person's own words and files included.</summary>
    internal static int Changes(BoardItem task, long by = long.MaxValue) => task.Notes.Count(n => n.Action == "redirect") + task.Corrections.Count(c => c.At <= by);

    // A check that lets go for neither a stop nor a change on the board had what the person has corrected since, so its writer goes on.
    static BoardItem Again(BoardItem task) => task.Stopping || task.Due is not null ? task : task with { Due = "redirect" };

    /// <summary>The newest landing is still under way: a later proof of it replaces it, and a stop ends it.</summary>
    static bool Landing(ImmutableList<LandingProof> history) => history is [{ State: "waiting" or "running" }, ..];

    /// <summary>The checked candidate no longer stands: it is kept as the previous one, and its requirements go with it.</summary>
    static BoardItem Unpinned(BoardItem task) => task with { Previous = task.Pin ?? task.Previous, Pin = null, Requirements = [] };

    static BoardItem Stopped(BoardItem task) => task with
    {
        Delivery = "stopped",
        Landings = Landing(task.Landings) ? task.Landings.SetItem(0, task.Landings[0] with { State = "stopped" }) : task.Landings,
        Requirements = [.. task.Requirements.Select(r => r.State is "running" or "pending"
            ? r with { State = "notRun", Reason = "Stopped.", Interrupted = true } : r)],
    };
}
