using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Records;
using Daoris.Runtime;
using static Daoris.Work.WorkProtocol;

namespace Daoris.Work;

/// <summary>The public changes to a task. Keep the evidence at each attempt, including
/// a check that the next candidate replaces. Never return leases or internal calls.</summary>
public sealed record TaskHistory(long Seq, DateTimeOffset At, string Repository, string Task, string Title,
    string Kind, string State, long? Claim, string? Author, string? Session, Note? Note, string? Commit,
    Requirement[]? Checks, LandingProof? Landing, string? Delivery) : RecordEntry(Seq, At, Repository, Task)
{
    public string? Seat { get; init; }
    public string? Brief { get; init; }
    /// <summary>The files handed over at opening; a change's new versions are on its note.</summary>
    public Material[]? Materials { get; init; }
    public string? Role { get; init; }
    public string? Parent { get; init; }
    /// <summary>The conversation it came out of: a request handed out there with no task as its lead, words said to someone who helps there, or
    /// another conversation opened from one of its lines.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Conversation { get; init; }
    /// <summary>The folder the person chose for it, where no repository says where it is: two of one name are told apart by it.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Folder { get; init; }
    public Reviewed? Retrospective { get; init; }
    public TaskPin? Pin { get; init; }
    public FixAttempt? Fix { get; init; }
    public string[]? WaitingFor { get; init; }
    public StepIn? StepIn { get; init; }
    /// <summary>Plain work's result when it changed: handed back by its writer, then as its reader judged it.</summary>
    public Draft? Draft { get; init; }
    /// <summary>What was learned here. The state says whether it still holds as the record is read, not as it stood then: whoever finds an old
    /// decision by its words is told in the same entry that it was replaced or withdrawn.</summary>
    public Lesson? Lesson { get; init; }
    /// <summary>The later lesson that replaced or withdrew it, or the entry whose words the person said instead of these, on a task or in a conversation.</summary>
    public string? EndedBy { get; init; }
    /// <summary>For whoever looks this lesson up: what was said around the lines it came from, as it had been heard when it was recorded (note 153).</summary>
    public IReadOnlyList<LineSaid>? Around { get; init; }
    // The board this was read from, which knows the request it belongs to and what ended a lesson since.
    Board? Board { get; init; }
    Said? Said { get; init; }
    Lines? Lines { get; init; }
    IReadOnlyList<LineSaid> CameFrom { get; init; } = [];

    public override bool? Own(string session) => Lesson?.Companion is { } own ? own == Lines!.CompanionIn(session) : null;

    public override bool IsOf(string lesson) => Lesson is { } own && Board!.Guidance.Same(own, lesson);

    public override RecordEntry InFull() => CameFrom.Count == 0 ? this : this with { Around = CameFrom };

    public override bool In(string session) => Session == session || Conversation == session;

    [System.Text.Json.Serialization.JsonIgnore]
    public override (string Seat, string Cause)? Counted => StepIn is { } step && Seat is { } seat ? (seat, step.Cause) : null;

    public override bool Matches(string kind) => kind switch
    {
        StepInCounts.Kind => StepIn is not null,
        "notes" => Note is not null,
        "findings" => Note?.Author == DeliveryProtocol.Author || Draft is { Reader: not null, Verdict: not "pass", Accepted: false } || Checks?.Any(c =>
            c.Review?.Findings.Length > 0 || c.State is "failed" or "notRun") == true,
        "requirements" => Checks is not null,
        "verdicts" => Checks?.Any(c => c.Review is not null) == true || Draft is { Reader: not null, Accepted: false },
        "landings" => Landing is not null,
        "drafts" => Draft is not null,
        "lessons" => Lesson is not null,
        _ => false,
    };

    // The project's words: what was asked, said, handed over and handed back, and what the person's words answered. A session's private
    // turns are never here.
    public override bool Mentions(string word) => new[] { Title, Brief, Note?.Text, Note?.Answers?.Text, Draft?.Text, Draft?.Findings, Lesson?.Text, Lesson?.Why }
        .Concat(Lesson?.Quotes?.Select(q => q.Text) ?? [])
        .Concat(Checks?.SelectMany(c => new[] { c.Review?.Findings, c.Reason }) ?? [])
        .Concat(Materials?.SelectMany(m => new[] { m.Name, m.Text }) ?? [])
        .Concat(Draft?.Files?.Select(f => f.Name) ?? [])
        .Concat(Note?.Materials?.SelectMany(m => new[] { m.Name, m.Text }) ?? [])
        .Any(text => text?.Contains(word, StringComparison.OrdinalIgnoreCase) == true);

    /// <summary>What moves the board, for the words and files on a task stand here as they stand there, and who spoke in a session. The board keeps the
    /// person's words to its writers and what they answered, and <see cref="Work.Said"/> those no task keeps. What was done for a task is no entry.</summary>
    public static readonly IReadOnlySet<string> Watched = new HashSet<string>([.. Board.Watched.Except(Board.Doings), Lines.Watched]);

    /// <summary>A fresh fold of the record into these entries.</summary>
    public static Func<Stored, TaskHistory?> Project()
    {
        var (board, talks, lines) = (new Board(), new Said(), new Lines());
        return row =>
        {
            var fact = Runtime.SessionFact.Watched.Contains(row.Message.Kind) ? Runtime.SessionFact.Read(row.Message) : null;
            if (fact is not null) lines.Hear(fact, row);
            var entry = Apply(board, row, fact);
            if ((fact is null ? entry : talks.Hear(fact, row, board, entry)) is not { } kept) return null;
            var at = kept.Lesson is null ? null : kept.Session ?? board.Find(kept.Task)?.Holder ?? board.Find(kept.Task)?.LastSession;
            return kept with { Board = board, Said = talks, Lines = lines, CameFrom = kept.Lesson is { } lesson ? lines.Around(lesson, at) : [] };
        };
    }

    public override RecordEntry? For(string? reads)
    {
        var board = Board!;
        // The person's words with no task are shown to a reader as to anyone.
        if (Lesson is not { } lesson) return Said!.AsItStands(this) is var words && (reads is null || Task.Length == 0 || board.Tree(board[Task]) != reads) ? words : words.Requested;
        // A reader goes by the guidance as it stood apart from the work it checks, and never by a role's or a companion's own practice (Board.LessonsFor).
        if (reads is not null && ((lesson.Role ?? lesson.Companion) is not null || board.WrittenWithin(lesson, reads))) return null;
        var end = board.Guidance.EndOf(lesson);
        if (end is not null && reads is not null && board.WrittenWithin(end, reads)) end = null;
        return this with { State = StateOf(lesson, end), EndedBy = end?.Id };
    }

    /// <summary>How a lesson stands, by what ended it: in force, replaced, withdrawn, or the withdrawal of another.</summary>
    public static string StateOf(Lesson lesson, Lesson? end) =>
        lesson.Withdrawn ? "withdrawal" : end is null ? "inForce" : end.Withdrawn ? "withdrawn" : "replaced";

    // A reader has the record open while it judges. Of the work it checks it finds what was asked and by whom, said, changed and answered, as in
    // its brief; a draft, a finding, a check or a note there would be the author's account of itself or an earlier reader's view.
    TaskHistory? Requested => Brief is null && Note is not ({ Directs: true } or { Action: Replied or Unanswered }) ? null
        : this with { Commit = null, Checks = null, Landing = null, Delivery = null, Pin = null, Fix = null, Draft = null, StepIn = null };

    /// <summary>The entry the next fact makes, or null where it changes nothing the history tells: what is owed is Work's own, and what happens in a
    /// session counts where it changes the task's words.</summary>
    public static TaskHistory? Apply(Board board, Stored fact, Runtime.SessionFact? said = null)
    {
        var (before, task) = board.Take(fact, said);
        var message = fact.Message;
        if (message.Kind == Runtime.Protocol.RuntimeProtocol.Learned)
        {
            var lesson = board.Lessons[^1].Cited();
            return new(fact.Seq, fact.At, lesson.Repository, lesson.Task, task?.Title ?? "", message.Kind, StateOf(lesson, null), null, lesson.Author,
                lesson.Session, null, null, null, null, null) { Workspace = lesson.Workspace, Seat = lesson.Seat, Lesson = lesson };
        }
        return task is null || Board.OwedFacts.Contains(message.Kind)
            || Runtime.SessionFact.Watched.Contains(message.Kind) && ReferenceEquals(before!.Notes, task.Notes) ? null : Read(fact, before, task);
    }

    /// <summary>What one change did, read from the task before and after it. The record's history and the window's story of a request
    /// share this one reading.</summary>
    public static TaskHistory? Read(Stored fact, BoardItem? before, BoardItem task)
    {
        if (ReferenceEquals(before, task)) return null;
        var message = fact.Message;
        var opened = message.Kind == Opened;
        // A new one, or the one the person changed where it stands.
        var note = task.Notes.Count > (before?.Notes.Count ?? 0) ? task.Notes[0]
            : task.Notes.Count == before?.Notes.Count ? task.Notes.Where((n, i) => !ReferenceEquals(n, before.Notes[i])).FirstOrDefault() : null;
        // Stopping can finish pending checks and a landing in the settlement fact
        // itself. Read the changes the board applied, including these final states.
        Requirement[]? checks = null;
        if (message.Kind == DeliveryProtocol.Pinned) checks = [.. task.Requirements];
        else if (before is not null && task.Requirements != before.Requirements && !task.Requirements.IsEmpty)
        {
            var changed = task.Requirements.Where((r, i) => !ReferenceEquals(r, before.Requirements[i])).ToArray();
            if (changed.Length > 0) checks = changed;
        }
        var seat = note is null ? (message.Attrs["seat"] as Value.Text)?.V : note.Seat;
        return new(fact.Seq, fact.At, task.Repository, task.Id, task.Title, message.Kind, task.Status,
            task.Claim == 0 ? null : task.Claim, note?.Author ?? (message.Attrs["author"] as Value.Text)?.V,
            task.Holder ?? before?.Holder, note, task.Commit, checks,
            task.Landings != before?.Landings ? task.Landings.FirstOrDefault() : null,
            task.Delivery != before?.Delivery ? task.Delivery : null)
        {
            Workspace = task.Workspace, Room = task.Room, Seat = seat, StepIn = StepIn.Read(message, before, note, task, seat),
            Folder = task.InPlace ? task.Folder : null, Brief = opened ? task.Brief : null, Materials = opened && !task.Materials.IsEmpty ? [.. task.Materials] : null,
            Role = opened ? task.Role : null, Parent = task.Parent, Conversation = task.Conversation,
            Retrospective = opened ? task.Retrospective : null,
            Pin = task.Pin, Fix = task.Fix != before?.Fix ? task.Fix : null,
            WaitingFor = task.WaitingFor.IsEmpty ? null : [.. task.WaitingFor],
            Draft = task.Draft is { } draft && draft != before?.Draft ? draft : null,
        };
    }
}
