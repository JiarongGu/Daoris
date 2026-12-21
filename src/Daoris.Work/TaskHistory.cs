using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Records;
using static Daoris.Work.WorkService;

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
    public RecordQuery? Retrospective { get; init; }
    public TaskPin? Pin { get; init; }
    public FixAttempt? Fix { get; init; }
    public string[]? WaitingFor { get; init; }
    public StepIn? StepIn { get; init; }
    /// <summary>Plain work's result when it changed: handed back by its writer, then as its reader judged it.</summary>
    public Draft? Draft { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public override (string Seat, string Cause)? Counted => StepIn is { } step && Seat is { } seat ? (seat, step.Cause) : null;

    public override bool Matches(string kind) => kind switch
    {
        StepInCounts.Kind => StepIn is not null,
        "notes" => Note is not null,
        "findings" => Note?.Author == StepIn.DeliveryAuthor || Draft is { Reader: not null, Verdict: not "pass" } || Checks?.Any(c =>
            c.Review?.Findings.Length > 0 || c.State is "failed" or "notRun") == true,
        "requirements" => Checks is not null,
        "verdicts" => Checks?.Any(c => c.Review is not null) == true || Draft?.Reader is not null,
        "landings" => Landing is not null,
        "drafts" => Draft is not null,
        _ => false,
    };

    // The project's words: what was asked, said, handed over and handed back. A session's private turns are never here.
    public override bool Mentions(string word) => new[] { Title, Brief, Note?.Text, Draft?.Text, Draft?.Findings }
        .Concat(Checks?.SelectMany(c => new[] { c.Review?.Findings, c.Reason }) ?? [])
        .Concat(Materials?.SelectMany(m => new[] { m.Name, m.Text }) ?? [])
        .Concat(Note?.Materials?.SelectMany(m => new[] { m.Name, m.Text }) ?? [])
        .Any(text => text?.Contains(word, StringComparison.OrdinalIgnoreCase) == true);

    public static Task<RecordService> OpenAsync(Handle handle, IStore record, TimeSpan lease, TimeProvider clock, CancellationToken until) =>
        RecordService.OpenAsync(handle, record, Watched, Project, lease, clock, until);

    // The board's changes and what the person said in a writer's session, which the board keeps on the task as a note.
    static readonly IReadOnlySet<string> Watched = new HashSet<string>(Board.Watched) { Runtime.Protocol.RuntimeProtocol.Entered };

    static Func<Stored, TaskHistory?> Project()
    {
        var board = new Board();
        return fact => Apply(board, fact);
    }

    public static TaskHistory? Apply(Board board, Stored fact)
    {
        var message = fact.Message;
        var said = message.Kind == Runtime.Protocol.RuntimeProtocol.Entered ? Runtime.SessionFact.Read(message) : null;
        var before = said is null ? board.Find(message.Subject) : board.Holding(said.Session);
        var task = said is null ? board.Fold(message, fact.Seq) : board.Observe(said, fact.Seq);
        if (task is null || ReferenceEquals(before, task)) return null;
        var opened = message.Kind == Opened;
        var note = task.Notes.Count > (before?.Notes.Count ?? 0) ? task.Notes[0] : null;
        // Stopping can finish pending checks and a landing in the settlement fact
        // itself. Read the changes the board applied, including these final states.
        Requirement[]? checks = null;
        if (message.Kind == DeliveryService.Pinned) checks = [.. task.Requirements];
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
            Workspace = task.Workspace, Seat = seat, StepIn = StepIn.Read(message, before, note, task, seat),
            Brief = opened ? task.Brief : null, Materials = opened && !task.Materials.IsEmpty ? [.. task.Materials] : null,
            Role = opened ? task.Role : null, Parent = task.Parent,
            Retrospective = opened ? task.Retrospective : null,
            Pin = task.Pin, Fix = task.Fix != before?.Fix ? task.Fix : null,
            WaitingFor = task.WaitingFor.IsEmpty ? null : [.. task.WaitingFor],
            Draft = task.Draft is { } draft && draft != before?.Draft ? draft : null,
        };
    }
}
