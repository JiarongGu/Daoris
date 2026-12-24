using System.Text.Json.Serialization;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;

namespace Daoris.Views;

public enum SessionSection { NeedsYou, Active, Earlier }
/// <summary>The mark beside a line. Only You asks for the person. The window draws each as its own shape, so none is told by colour alone.</summary>
public enum Signal { You, Live, Rest, Ok, Fail, Person, Move }

/// <summary>One line of a request's story: who did it, the conversation or part it happened in, and the files it brought.</summary>
public sealed record StoryStep(Words Who, string? Target = null, IReadOnlyList<BoardMaterial>? Materials = null)
{
    /// <summary>Which draft of the result this line brought, from 1. Its text is that draft whole.</summary>
    public int? Draft { get; init; }
}

/// <summary>One result of a part, by the task and the session that wrote it. A part sent on again has another writer, and its row shows only the newest result.</summary>
public sealed record ReturnedResult(string Task, string Writer)
{
    internal static ReturnedResult? Of(global::Daoris.Work.BoardItem part) =>
        part is { Status: "done", Draft: { } result } ? new($"task/{part.Id}", result.Writer) : null;
}

/// <summary>The lines that tell of a part where it was handed out: the one it went out by, or the last thing said before it, and the one that brought back the
/// result it has now. A part that is out again has none of the second.</summary>
public sealed record HandedAt(string? Given, string? Back = null);

/// <summary>What the list can group an entry by besides what waits: the place it works in and the role it was given.
/// Repository is the registered one, else the folder the person chose, and none where work has only a workspace or no place at all.</summary>
public sealed record Grouping(string? Repository, string? Role)
{
    internal static Grouping Of(global::Daoris.Work.BoardItem task) =>
        new(task.InPlace ? task.Folder : task.Plain ? null : task.Repository, task.Role) { Workspace = task.Workspace, Room = task.Room };

    /// <summary>The workspace it works in, with a repository there or without one.</summary>
    public string? Workspace { get; init; }
    /// <summary>The room of that workspace it works in, which another workspace can have by the same name.</summary>
    public string? Room { get; init; }
}

/// <summary>One end of a branch, as the other end shows it: the conversation there, and the line of the first one it leaves from.
/// Instead says the new words took that line's place.</summary>
public sealed record BranchEnd(string Place, string Line, bool Instead);

/// <summary>One input no turn has yet. Text is empty where it is only for the agent, and Author then says whose it is.</summary>
public sealed record PendingInput(int Number, string Text, Words Author, Words State)
{
    public long? Round { get; init; }
    /// <summary>What the person can do with it while no turn has it. None once it was offered to one.</summary>
    public IReadOnlyList<string> Acts { get; init; } = [];
    public IReadOnlyList<KeptFile>? Files { get; init; }

    internal static IEnumerable<(int Number, Words State)> States(Session session)
    {
        foreach (var n in session.Waiting) yield return (n, Words.Queued);
        foreach (var n in session.OpenOffers) yield return (n, Words.Offered);
    }
}

/// <summary>Only catalogue words are translated. Authored text travels separately, including braces and line breaks.</summary>
public sealed record Words(string Key, IReadOnlyDictionary<string, string>? Args = null)
{
    // A record compares its arguments by reference, and the same sentence is composed anew for every paint.
    internal bool Same(Words? other) => other is not null && Key == other.Key &&
        (Args ?? Nothing).OrderBy(a => a.Key, StringComparer.Ordinal).SequenceEqual((other.Args ?? Nothing).OrderBy(a => a.Key, StringComparer.Ordinal));
    static readonly IReadOnlyDictionary<string, string> Nothing = new Dictionary<string, string>();

    internal static readonly Words ExitWait = new("state.waiting-for-exit");
    internal static readonly Words Queued = new("status.queued"), Offered = new("status.offered");
    /// <summary>The label follows the seat the entry recorded, not the viewing seat: root's words from the
    /// desktop read as "You", from the console as "Console". An agent may press there too, and a seat says
    /// nothing of who pressed (note 53).</summary>
    internal static Words Author(string kind, string? from, string? seat = null)
    {
        if (kind == Entry.Message && from == RuntimeProtocol.Person && seat == "console") return new("views.entry.console");
        if (kind != Entry.Message || from == RuntimeProtocol.Person) return new($"views.entry.{kind}");
        if (from?.Split(':', 2) is [var sender, { Length: > 0 } name] && sender is "service" or "session" or "consumer")
            return new($"views.entry.{sender}", new Dictionary<string, string> { ["name"] = name });
        throw new System.Text.Json.JsonException("A message needs a known author.");
    }

    /// <summary>An act's name outlives the card that asked about it, by the kind its door declares.</summary>
    internal static Words Act(string kind) => kind == RuntimeProtocol.HandBack ? new("door.handBack")
        : kind == RuntimeProtocol.Ask ? new("door.ask")
        : kind == RuntimeProtocol.HelperStart ? new("door.helper")
        : kind == RuntimeProtocol.HandOver ? new("door.handOver")
        : kind == RuntimeProtocol.ReadSource ? new("door.read_source")
        : kind == RuntimeProtocol.Act(Work.WorkProtocol.Reassigned) ? new("door.reassign")
        : kind == RuntimeProtocol.Own(ActClass.Run) ? new("door.run")
        : new("views.action", new Dictionary<string, string>
        {
            ["name"] = kind.StartsWith("act.", StringComparison.Ordinal) && kind.EndsWith("@1", StringComparison.Ordinal) ? kind[4..^2] : kind,
        });

    internal static Words Waiting(SessionFact.Waiting wait) => new(wait.Probe ? "views.probe" : "views.reset");
    internal static Words Status<T>(T value) where T : struct, Enum =>
        new($"status.{System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(value.ToString())}");

    /// <summary>What a cast lacks before anything here can run it, and what to do about it.</summary>
    public static Words Needs(Unfit unfit) => unfit.Obstacle switch
    {
        Obstacle.Provider => new("views.needProvider"),
        Obstacle.Driver => new("views.needDriver", new Dictionary<string, string> { ["provider"] = unfit.Cast.Provider! }),
        Obstacle.ModelName or Obstacle.Model => new("views.needModel"),
        Obstacle.ReadOnly => new("views.needReadOnly"),
        _ => new($"views.needRule.{System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(unfit.Act.ToString()!)}"),
    };

    /// <summary>A conversation nothing here can run for now. It kept its work, so its row says what brings it back.</summary>
    internal static Words Stopped(Unfit unfit) => unfit.Obstacle == Obstacle.Driver
        ? new("views.stopped.driver", new Dictionary<string, string> { ["provider"] = unfit.Cast.Provider! }) : new("views.stopped.settings");

    internal static Words Number(string key, int number) =>
        new(key, new Dictionary<string, string> { ["number"] = number.ToString(System.Globalization.CultureInfo.InvariantCulture) });

    /// <summary>One thing has words of its own, since a language can change the noun with the number.</summary>
    internal static Words Count(string key, int number) => Number(number == 1 ? key + ".one" : key, number);

    // A provider can confirm one field before the other or change models mid-turn.
    // Keep their names in the catalogue so a lone effort cannot look like a model.
    internal static Words Reported(Report.Ran? observation)
    {
        var model = observation?.Model;
        var effort = observation?.Effort;
        var args = new Dictionary<string, string>();
        if (!string.IsNullOrWhiteSpace(model)) args["model"] = model;
        if (!string.IsNullOrWhiteSpace(effort)) args["effort"] = effort;
        return args.Count switch
        {
            0 => new("views.noReport"),
            1 => new(args.ContainsKey("model") ? "views.modelOnly" : "views.effortOnly", args),
            _ => new("views.ran", args),
        };
    }
}

/// <summary>Whose words a line carries. A page sets each apart without reading its label.</summary>
public enum Voice { Person, Agent, Other }

/// <summary>What an act's line says beside its verb. Its whole input and result are read only when the line is opened.</summary>
public sealed record Did(Deed Does)
{
    /// <summary>The name of a tool no shared verb covers.</summary>
    public string? Tool { get; init; }
    /// <summary>The command, pattern, address or query as the agent wrote it, on one line.</summary>
    public string? Code { get; init; }
    public string? Within { get; init; }
    public string? Path { get; init; }
    public int? Line { get; init; }
    public string? To { get; init; }
    /// <summary>How many files it named, where there are more than the one shown.</summary>
    public int? Files { get; init; }
    /// <summary>The line of a failure that says the most.</summary>
    public string? Excerpt { get; init; }
    /// <summary>The session it started.</summary>
    public string? Child { get; init; }
}

public sealed record Delta(int Added, int Removed);

/// <summary>A whole row. Since is the first observation, At the last. Children are in display order.</summary>
public sealed record Row(string Id, string Kind, long Version, Words Words, DateTimeOffset Since, DateTimeOffset At, Evidence Evidence)
{
    public string? Text { get; init; }
    public BoardTask? Task { get; init; }
    public Repository? Repository { get; init; }
    public Dependencies? Dependencies { get; init; }
    public Dependency? Dependency { get; init; }
    public Words? Title => Kind == "session" && string.IsNullOrWhiteSpace(Text) ? Words : null;
    public string? Folder => Evidence.Request?.Folder;
    /// <summary>What was said last that the person can read, never an instruction to the agent, a thought or what a tool returned. On a turn to somebody else, what came of it.</summary>
    public string? Latest { get; init; }
    public Panel? Panel { get; init; }
    /// <summary>Who is at work in a conversation: the maker and model that ran, else the ones cast, else its role.
    /// On a line of its transcript, who said or did that line.</summary>
    public string? Who { get; init; }
    /// <summary>The request a conversation works in.</summary>
    public string? Within { get; init; }
    /// <summary>The request a part answers to. It stays on the row where the rest of the task is left out, so work sent to another project names its source there.</summary>
    public string? Answers { get; init; }
    /// <summary>Where that request or conversation tells of this part, so its page leads back to the very line however long ago that was.</summary>
    public HandedAt? HandedAt { get; init; }
    /// <summary>On the line that brings a part's result back, which result that is.</summary>
    public ReturnedResult? Returned { get; init; }
    /// <summary>What one agent turned to another with, on the row of its own that such a turn has.</summary>
    public Exchange? Exchange { get; init; }
    /// <summary>The conversations of a list entry, oldest first: a request's writers, readers and helpers, or a direct conversation's helpers.</summary>
    public IReadOnlyList<string>? Sessions { get; init; }
    /// <summary>Everyone in a chat of several, the one it began with first (note 152). Absent where only one is there. Such a row's section, mark and
    /// sentence speak for all of them.</summary>
    public IReadOnlyList<ChatSeat>? Seats { get; init; }
    /// <summary>In a chat of several, what the person calls whose session this is, on their own row. The maker alone would not tell two of them apart.</summary>
    public string? Named { get; init; }
    /// <summary>On the session of one who was asked in: the chat it is part of.</summary>
    public string? Circle { get; init; }
    /// <summary>On a line of such a chat: whose it is, or whom the person's words were for, and the person's line that an answer is to.</summary>
    public string? Seat { get; init; }
    public IReadOnlyList<string>? To { get; init; }
    public string? Replies { get; init; }
    /// <summary>The conversation this one was opened from, and the ones opened from it, oldest first.</summary>
    public BranchEnd? From { get; init; }
    public IReadOnlyList<BranchEnd>? Branches { get; init; }
    /// <summary>The same line in the conversation this one was opened from, on a line it took along.</summary>
    public string? Source { get; init; }
    /// <summary>What an agent said last before it stopped to wait for the person.</summary>
    public string? Question { get; init; }
    /// <summary>The room the person asked for in this conversation's context, until its next turn is over, and on the line that tells of it.</summary>
    public CompactionView? Compaction { get; init; }
    public Signal? Signal { get; init; }
    public StoryStep? Step { get; init; }
    public Grouping? Groups { get; init; }
    public EntryNavigation? Navigation { get; init; }
    public IReadOnlyList<ProviderView>? Providers { get; init; }
    public IReadOnlyList<ExtensionView>? Extensions { get; init; }
    public IReadOnlyList<PluginView>? Plugins { get; init; }
    public UsageDay? Usage { get; init; }
    public TerminalView? Terminal { get; init; }
    public MachineView? Machine { get; init; }
    public string? GroupBy { get; init; }
    /// <summary>On a conversation's page: moves whenever what it made, or its plan, does. The outputs themselves are read on request.</summary>
    public long? Outputs { get; init; }
    /// <summary>On a conversation's page: every move from one model to the next, also the ones whose lines the page has not read back to.</summary>
    public IReadOnlyList<Relayed>? Relays { get; init; }
    public SessionSection? Section { get; init; }
    public Voice? Voice { get; init; }
    public Did? Did { get; init; }
    public Delta? Delta { get; init; }
    /// <summary>What a stretch of work did, for the lines it folds away. Absent while every line shows.</summary>
    public IReadOnlyList<Words>? Counts { get; init; }
    /// <summary>How much of what is folded away went wrong.</summary>
    public Words? Trouble { get; init; }
    /// <summary>Out of sight until its stretch of work is opened.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Folded { get; init; }
    /// <summary>The draft a finished text took over from, in the same place.</summary>
    public string? Was { get; init; }
    public Words? State { get; init; }
    public Words? Detail { get; init; }
    public Words? Wait { get; init; }
    public DateTimeOffset? Until { get; init; }
    /// <summary>The retry time belongs to the list entry too, where the full task is omitted.</summary>
    public DateTimeOffset? RetryAt { get; init; }
    /// <summary>When an act or a turn was over. Absent while it still runs.</summary>
    public DateTimeOffset? Ended { get; init; }
    /// <summary>The last real progress of a working session that has been silent since, waiting on nothing.</summary>
    public DateTimeOffset? Quiet { get; init; }
    public IReadOnlyList<string> Acts { get; init; } = [];
    public IReadOnlyList<PendingInput>? Queue { get; init; }
    public SessionFact.Waiting? Limit { get; init; }
    public PermissionReceipt? Receipt { get; init; }
    public Words? AttemptAt => Evidence.Waiting is { } wait ? new(wait.Probe ? "views.probeAt" : "views.attemptAt") : null;
    public Words? MissingReset => Evidence.Waiting is { Until: null } ? new("views.unreported") : null;
    public IReadOnlyList<string> Children { get; init; } = [];
    /// <summary>The position that first showed it, which no later change moves.</summary>
    internal long First { get; init; }
}

/// <summary>Seq and Re refer to the kernel record. Keep the typed observations needed to inspect
/// a row, including both sides of a completed operation. Never fill in a missing report from a cast.</summary>
public sealed record Evidence(long Seq, long? Re = null)
{
    public SessionFact.Requested? Request { get; init; }
    public SessionFact.Closed? Close { get; init; }
    public string? Why { get; init; }
    /// <summary>Why in the reader's language, where Daoris itself found the cast could not run.</summary>
    public Words? Reason { get; init; }
    public SessionFact.Opened? Attempt { get; init; }
    public string? ProfileHash { get; init; }
    public string? GivenHash { get; init; }
    public int? Run { get; init; }
    public int? AttemptNumber { get; init; }
    public IReadOnlyList<string>? Launches { get; init; }
    public SessionFact.RunOpened? Opening { get; init; }
    public string? LastSite { get; init; }
    public SessionFact.RunClosed? Exit { get; init; }
    public SessionFact.TurnStarted? Turn { get; init; }
    public Cast? Requested { get => field ?? Attempt?.Asked ?? Trim?.Cast; init; }
    public Cast? Resolved { get; init; }
    public Report.Ran? Ran { get => field ?? Trim?.Ran; init; }
    public Report.Usage? Usage { get; init; }
    public SessionFact.TurnEnded? End { get; init; }
    public Entry? Entry { get; init; }
    public int? OfferedTo { get; init; }
    public long? Question { get; init; }
    public SessionFact.Answered? Answer { get; init; }
    public long? IntentSeq { get; init; }
    public SessionFact.AccountUsed? Reading { get; init; }
    public SessionFact.Limited? Hit { get; init; }
    public SessionFact.Waiting? Waiting { get; init; }
    public SessionFact.Moved? Move { get => field ?? Waiting?.OnReset; init; }
    public SessionFact.LimitChanged? Policy { get; init; }
    public SessionFact.Trimmed? Trim { get; init; }
    public SessionFact.Compacted? Compaction { get; init; }
    public SessionFact.Filled? Fill { get; init; }
    public SessionFact.Malformed? Diagnostic { get; init; }

    // Only a field's own protocol can name its words. A provider's reason can
    // spell a verb, a session state or even another protocol's reason.
    public Words? How => Opening is null ? null : Words.Status(Opening.How);
    public Words? Cause => Exit is null ? null : Words.Status(Exit.Cause);
    public Words? ExitReason => Exit switch
    {
        { RuntimeReason: true, Cause: RunCause.Lost } => new("status.lost"),
        { RuntimeReason: true } => new("status.closed by the runtime"),
        _ => null,
    };
    public Words? EndReason => End?.Reason is "yielded" or "interrupted" or "limited" or "cut" or "providerFailed" or "overflow"
        ? new($"status.{End.Reason}") : null;
    public Words? MissingProvider => Resolved?.Provider is null && (Request is not null || Attempt is not null)
        ? new("views.unreported") : null;
    public Words? MissingRequest => Requested is null && (Turn is not null || Attempt is not null)
        ? new("views.unreported") : null;
    public Words? InterruptedBy => End?.InterruptedBy is { } source ? Words.Status(source) : null;
    public Words? Delivery => Answer?.End is RuntimeProtocol.WorkAnswer or Kinds.TimedOut or Kinds.Interrupted or Kinds.Refused
        ? new($"status.{Answer.End}") : null;
    public Words? WaitReason => Waiting is null ? null : new("status.limit");
    public Words? MoveReason => Move is { } move ? Words.Status(move.Why) : null;
    public IEnumerable<Words>? Steps => Policy?.OnLimit.Select(Words.Status);
    public Words? TrimStep => Trim?.Step is "thoughts" or "heads" or "summary" ? new($"status.{Trim.Step}") : null;
}
