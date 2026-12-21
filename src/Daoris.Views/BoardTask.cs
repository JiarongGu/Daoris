using System.Text.Json;
using Daoris.Delivery;
using Daoris.Runtime;
using Daoris.Work;

namespace Daoris.Views;

public sealed record BoardBlocker(Words Words, string? Target, string? Text, DateTimeOffset? Next)
{
    internal static BoardBlocker Of(Blocker blocker) => new(new(blocker.Key), blocker.Target, blocker.Text, null);
}

public sealed record BoardNote(Words Author, string Text, Words? Action)
{
    internal static BoardNote Of(Note n) => new(Words.Author(Entry.Message, n.Author, n.Seat), n.Text,
        n.Action is null ? null : new($"views.task.{n.Action}"));
}

public sealed record BoardReview(Words Verdict, string Session, string Provider, string Model, string? Effort,
    string Family, bool Fallback, string Findings, string Revision, string Patch);

public sealed record BoardCheck(string Name, Words State, string Commit, string Tree, string? Run, string? Role,
    string? Scope, int Round, string? Reason, string? Output, BoardReview? Review, Words? Carried)
{
    internal static BoardCheck Of(Requirement r) => new(r.Check.Name, new($"views.check.{r.State}"), r.Commit, r.Tree,
        r.Check.Run, r.Check.Role, r.Check.Scope, r.Round, r.Reason, r.Output,
        r.Review is { } review ? new(new($"views.review.{review.Verdict}"), review.Session, review.Provider, review.Model,
            review.Effort, review.Family, review.Fallback, review.Findings, review.Revision, review.Patch) : null,
        r.CarriedTo is { } carry ? new($"views.carry.{carry.Reason}", new Dictionary<string, string> { ["tree"] = r.Tree }) : null);
}

public sealed record BoardLanding(Words State, string Line, string Commit, string Head, string? Tree,
    IReadOnlyList<string> Paths, string? Reason, Words? Proof)
{
    internal static BoardLanding Of(LandingProof l) => new(new($"views.land.{(l.State == "waiting" ? l.Wait ?? l.State : l.State)}"), l.Line, l.Commit, l.Head,
        l.Tree, l.Paths, l.Reason, l.Proof is null ? null : new($"views.land.{l.Proof}"));
}

public sealed record BoardEvent(long Seq, DateTimeOffset At, Words State, Words? Author, string? Session, BoardNote? Note,
    TaskPin? Pin, IReadOnlyList<BoardCheck>? Checks, BoardLanding? Landing, Words? Outcome,
    IReadOnlyList<BoardBlocker>? WaitingFor, FixAttempt? Fix, long? Claim)
{
    public BoardStepIn? StepIn { get; init; }
    /// <summary>Plain work's result at this change: each version handed back, and each verdict on it.</summary>
    public BoardResult? Result { get; init; }
}

/// <summary>What a person's seat pressed, why the board showed it was needed, and the text the cause carries.</summary>
public sealed record BoardStepIn(Words Verb, Words Cause, string? Text);

/// <summary>A step-in page's own entries counted by seat and by cause.</summary>
public sealed record BoardCounts(int Total, IReadOnlyDictionary<string, int> Seats, IReadOnlyDictionary<string, int> Causes);

/// <summary>One answer from Records. Even an empty selection can have a continuation.</summary>
public sealed record BoardPage(IReadOnlyList<BoardEvent> Entries, string Start, string? Cursor)
{
    public BoardCounts? Counts { get; init; }
    sealed record Page(TaskHistory[] Entries, string Start, string? Cursor, BoardCounts? Counts);

    public static BoardPage Read(string body)
    {
        var page = JsonSerializer.Deserialize<Page>(body, Messages.Json)!;
        return new([.. page.Entries.Select(e => new BoardEvent(e.Seq, e.At, new($"views.task.{e.State}"),
            e.Author is null || e.Note is not null ? null : Words.Author(Entry.Message, e.Author, e.Seat), e.Session,
            e.Note is null ? null : BoardNote.Of(e.Note), e.Pin, e.Checks?.Select(BoardCheck.Of).ToArray(),
            e.Landing is null ? null : BoardLanding.Of(e.Landing), e.Delivery is null ? null : new($"views.record.{e.Delivery}"),
            e.WaitingFor is null ? null : [.. Board.Waits(e.WaitingFor).Select(BoardBlocker.Of)], e.Fix, e.Claim)
            {
                StepIn = e.StepIn is { } step ? new(new($"views.stepIn.{step.Verb}"), new($"views.cause.{step.Cause}"), step.Text) : null,
                Result = e.Draft is { } draft ? BoardResult.Of(draft) : null,
            })],
            page.Start, page.Cursor) { Counts = page.Counts };
    }
}

/// <summary>Who read a result and what actually ran for them; a fall-back means no other maker was ready.</summary>
public sealed record BoardReader(string Session, string? Provider, string? Model, string? Effort, string? Family, bool Fallback);

/// <summary>Plain work's result as it came back, its writer, the number of changes it answered and its reading.
/// Sessions are bare ids, as a check's reader is; the window makes the link.</summary>
public sealed record BoardResult(string Text, string Writer, int Changes, BoardReader? Reader, Words? Verdict, string? Findings)
{
    internal static BoardResult Of(Draft d) => new(d.Text, d.Writer, d.Changes,
        d.Reader is null ? null : new(d.Reader, d.Ran?.Provider, d.Ran?.Model, d.Ran?.Effort, d.Ran?.Family, d.Ran?.Fallback ?? false),
        d.Verdict is null ? null : new($"views.review.{d.Verdict}"), d.Findings);

    /// <summary>A reader is reading the lead's result now.</summary>
    public bool Reading { get; init; }
}

/// <summary>One edit to what this task's scope has learned: the project's shared ground (Role null) or this task's role's own habit.
/// Sessions are the ones whose driver received the pin at an opening.
/// A withdrawal is its own entry naming the one it ends.</summary>
public sealed record BoardLesson(string Id, Words Audience, string? Role, string Source, Words Author, string Text, string Why,
    DateTimeOffset At, Words State, string? Replaces, string? ReplacedBy, IReadOnlyList<string> Sessions)
{
    /// <summary>Newest first: the scope's whole history for the task's writer, since an in-force entry can only be read beside what it ended.</summary>
    internal static BoardLesson[] For(BoardItem task, IReadOnlyList<Lesson> all, IReadOnlyDictionary<string, string[]> used)
    {
        var scope = all.Where(l => l.Workspace == task.Workspace && l.Repository == task.Repository &&
            (l.Role is null || l.Role == task.Role)).ToArray();
        var after = scope.Where(l => l.Replaces is not null).GroupBy(l => l.Replaces!).ToDictionary(g => g.Key, g => g.Last());
        return [.. scope.Reverse().Select(l =>
        {
            var next = after.GetValueOrDefault(l.Id);
            var state = l.Withdrawn ? "withdrawal" : next is null ? "inForce" : next.Withdrawn ? "withdrawn" : "replaced";
            var audience = l.Role is not null ? "role"
                : l.Withdrawn || l.Author == Runtime.Protocol.RuntimeProtocol.Person ? "project"
                : l.PersonSaid ? "quoted" : "shared";
            return new BoardLesson(l.Id, new($"views.lesson.{audience}"), l.Role, $"task/{l.Task}",
                Words.Author(Entry.Message, l.Author, l.Seat), l.Text, l.Why, l.At, new($"views.lesson.{state}"), l.Replaces, next?.Id,
                used.GetValueOrDefault(l.Id) ?? []);
        })];
    }

    internal static bool Same(IReadOnlyList<BoardLesson> a, IReadOnlyList<BoardLesson> b) =>
        a == b || a.Count == b.Count && a.Zip(b).All(p => p.First.Id == p.Second.Id &&
            p.First.ReplacedBy == p.Second.ReplacedBy && p.First.Sessions == p.Second.Sessions);
}

/// <summary>A file handed over with the request, in its current version: its text as given, its revision from 1, one more for each new text under its name.</summary>
public sealed record BoardMaterial(string Name, string Text, int Revision);

public sealed record BoardTask(string Repository, string Role, string Brief, IReadOnlyList<BoardNote> Notes, Words? After,
    TaskPin? Pin, IReadOnlyList<BoardCheck>? Requirements, IReadOnlyList<BoardLanding>? Landings, Words? Retrospective)
{
    public required long Revision { get; init; }
    public required string Branch { get; init; }
    public required string Folder { get; init; }
    public string? Workspace { get; init; }
    public string? Holder { get; init; }
    public string? Predecessor { get; init; }
    /// <summary>The request this assignment owes a result, including while it is still in progress.</summary>
    public string? Answers { get; init; }
    public IReadOnlyList<Steer> Steering { get; init; } = [];
    public IReadOnlyList<string> Targets { get; init; } = [];
    public IReadOnlyList<BoardBlocker> Blockers { get; init; } = [];
    public int Passed { get; init; }
    public TaskPin? Previous { get; init; }
    public Words? Outcome { get; init; }
    public Words? Hold { get; init; }
    public FixAttempt? Fix { get; init; }
    public string? Proposal { get; init; }
    public string? Source { get; init; }
    public IReadOnlyList<string> Retrospectives { get; init; } = [];
    public int NoteCount { get; init; }
    public HistoryBookmark? Bookmark { get; init; }
    public BoardImpact? Impact { get; init; }
    public required IReadOnlyList<string> Affected { get; init; }
    public required Words Coverage { get; init; }
    public string? CoverageFailure { get; init; }
    public BoardResult? Result { get; init; }
    public IReadOnlyList<BoardLesson> Lessons { get; init; } = [];
    public IReadOnlyList<BoardMaterial> Materials { get; init; } = [];

    internal static BoardTask Of(BoardItem task, Words? after) =>
        new(task.Repository, task.Role, task.Brief, [.. task.Notes.Take(3).Select(BoardNote.Of)], after, task.Pin,
            task.Requirements.IsEmpty ? null : [.. task.Requirements.Select(BoardCheck.Of)],
            task.Landings.IsEmpty ? null : [BoardLanding.Of(task.Landings[0])],
            task.Retrospective is null ? null : new("views.record.retrospective"))
        {
            Revision = task.Version, Folder = task.Folder, Branch = task.Branch, Workspace = task.Workspace,
            Holder = task.Holder is null ? null : $"session/{task.Holder}",
            Predecessor = task.After is null ? null : $"task/{task.After}",
            Passed = task.Requirements.Count(r => r.State == "passed"),
            Previous = task.Previous, Fix = task.Fix,
            Outcome = task.Delivery is { } outcome ? new($"views.record.{outcome}") : null,
            Hold = task.Delivery == "readyToLand" && task.Pin?.Hold is { } hold ? new($"views.land.{hold}") : null,
            NoteCount = task.Notes.Count,
            Source = task.Retrospective?.Task is { } source ? $"task/{source}" : null,
            Affected = task.Affected,
            Coverage = MapRows.Status(task.Coverage.Analysed, task.Coverage.Failure),
            CoverageFailure = task.Coverage.Failure,
            Answers = task.Part ? $"task/{task.Parent}" : null,
            Materials = [.. task.Materials.Select(m => new BoardMaterial(m.Name, m.Text, m.Revision))],
            Result = task.Draft is { } draft ? BoardResult.Of(draft) with
            {
                Reading = task is { Part: false, Status: "checking", Paused: false, Delivery: null } && draft.Reader is null
            } : null,
        };
}
