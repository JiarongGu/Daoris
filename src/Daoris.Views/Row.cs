using System.Collections.Immutable;
using Daoris.Configuration;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Work;

namespace Daoris.Views;

public enum SessionSection { NeedsYou, Active, Earlier }
public sealed record BoardNote(Words Author, string Text, Words? Action);
public sealed record BoardReview(Words Verdict, string Session, string Provider, string Model, string? Effort,
    string Family, bool Fallback, string Findings);
public sealed record BoardCheck(string Name, Words State, string? Detail, string? Role, string? Scope, BoardReview? Review);
public sealed record BoardLanding(Words State, string Line, string Commit, string Head, string Tree, IReadOnlyList<string> Paths, string? Reason);
public sealed record BoardEvent(long Seq, DateTimeOffset At, Words State, Words? Author, Words? Session, BoardNote? Note,
    string? Commit, IReadOnlyList<BoardCheck>? Checks, BoardLanding? Landing, Words? Outcome, Words? Wait);
public sealed record BoardBlocker(Words Words, string? Target, string? Text, DateTimeOffset? Next);
public sealed record BoardTask(string Repository, string Role, string Brief, IReadOnlyList<BoardNote> Notes, Words? After,
    string? Commit, IReadOnlyList<BoardCheck>? Requirements, IReadOnlyList<BoardLanding>? Landings, Words? Retrospective)
{
    public required long Revision { get; init; }
    public required string Branch { get; init; }
    public required string Folder { get; init; }
    public string? Workspace { get; init; }
    public string? Holder { get; init; }
    public string? Predecessor { get; init; }
    public IReadOnlyList<Steer> Steering { get; init; } = [];
    public IReadOnlyList<string> Targets { get; init; } = [];
    public IReadOnlyList<BoardBlocker> Blockers { get; init; } = [];
    public int Passed { get; init; }
    internal ImmutableList<BoardEvent> Events { get; init; } = [];
    public IReadOnlyList<BoardEvent>? History => Events;

    static BoardNote Note(Note n) => new(Words.Author(Entry.Message, n.Author), n.Text,
        n.Action is null ? null : new($"views.task.{n.Action}"));
    static BoardLanding Landing(LandingProof l) => new(new($"views.land.{l.State}"), l.Line, l.Commit, l.Head, l.Tree, l.Paths, l.Reason);
    static BoardCheck Check(Requirement r) => new(r.Check.Name, new($"views.check.{r.State}"),
        r.Reason is null || r.Output is null ? r.Output ?? r.Reason : $"{r.Reason}\n{r.Output}", r.Check.Role, r.Check.Scope,
        r.Review is { } review ? new(new($"views.review.{review.Verdict}"), review.Session,
            review.Provider, review.Model, review.Effort, review.Family, review.Fallback, review.Findings) : null);

    internal static BoardTask Of(BoardItem task, Words? after, Words? wait, BoardTask? prior, TaskHistory? entry)
    {
        var history = prior?.Events ?? [];
        if (entry is { } e)
            history = history.Insert(0, new(e.Seq, e.At, new($"views.task.{e.State}"),
                e.Author is null || e.Note is not null ? null : Words.Author(Entry.Message, e.Author),
                e.Session is null ? null : Words.Author(Entry.Message, RuntimeProtocol.SessionPrefix + e.Session),
                e.Note is null ? null : Note(e.Note), e.Commit, e.Checks is { Length: > 0 } ? [.. e.Checks.Select(Check)] : null,
                e.Landing is null ? null : Landing(e.Landing), e.Delivery is null ? null : new($"views.record.{e.Delivery}"), wait));
        return new(task.Repository, task.Role, task.Brief, [.. task.Notes.Select(Note)], after, task.Commit,
            task.Requirements.IsEmpty ? null : [.. task.Requirements.Select(Check)],
            task.Landings.IsEmpty ? null : [.. task.Landings.Select(Landing)],
            task.Retrospective is null ? null : new("views.record.retrospective"))
        {
            Events = history, Revision = task.Version, Folder = task.Folder, Branch = task.Branch, Workspace = task.Workspace,
            Holder = task.Holder is null ? null : $"session/{task.Holder}",
            Predecessor = task.After is null ? null : $"task/{task.After}",
            Passed = task.Requirements.Count(r => r.State == "passed"),
        };
    }
}
public sealed record PendingInput(int Number, string Text, Words Author, Words State)
{
    internal static IEnumerable<(int Number, Words State)> States(Session session)
    {
        foreach (var n in session.Waiting) yield return (n, Words.Queued);
        foreach (var n in session.OpenOffers) yield return (n, Words.Offered);
    }
}

/// <summary>Only catalogue words are translated. Authored text travels separately, including braces and line breaks.</summary>
public sealed record Words(string Key, IReadOnlyDictionary<string, string>? Args = null)
{
    internal static readonly Words ExitWait = new("state.waiting-for-exit");
    internal static readonly Words Queued = new("status.queued"), Offered = new("status.offered");
    internal static Words Author(string kind, string? from)
    {
        if (kind != Entry.Message || from == RuntimeProtocol.Person) return new($"views.entry.{kind}");
        if (from?.Split(':', 2) is [var sender, { Length: > 0 } name] && sender is "service" or "session" or "consumer")
            return new($"views.entry.{sender}", new Dictionary<string, string> { ["name"] = name });
        throw new System.Text.Json.JsonException("A message needs a known author.");
    }

    internal static Words Waiting(SessionFact.Waiting wait) => new(wait.Probe ? "views.probe" : "views.reset");
    internal static Words Status<T>(T value) where T : struct, Enum =>
        new($"status.{System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(value.ToString())}");

    internal static Words Number(string key, int number) =>
        new(key, new Dictionary<string, string> { ["number"] = number.ToString(System.Globalization.CultureInfo.InvariantCulture) });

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
    public string? Latest { get; init; }
    public SessionNavigation? Navigation { get; init; }
    public IReadOnlyList<ProviderView>? Providers { get; init; }
    public string? GroupBy { get; init; }
    public SessionSection? Section { get; init; }
    public Words? State { get; init; }
    public Words? Detail { get; init; }
    public Words? Wait { get; init; }
    public DateTimeOffset? Until { get; init; }
    public IReadOnlyList<string> Acts { get; init; } = [];
    public IReadOnlyList<PendingInput>? Queue { get; init; }
    public SessionFact.Waiting? Limit { get; init; }
    public PermissionReceipt? Receipt { get; init; }
    public Words? AttemptAt => Evidence.Waiting is { } wait ? new(wait.Probe ? "views.probeAt" : "views.attemptAt") : null;
    public Words? MissingReset => Evidence.Waiting is { Until: null } ? new("views.unreported") : null;
    public IReadOnlyList<string> Children { get; init; } = [];
}

/// <summary>Seq and Re refer to the kernel record. Keep the typed observations needed to inspect
/// a row, including both sides of a completed operation. Never fill in a missing report from a cast.</summary>
public sealed record Evidence(long Seq, long? Re = null)
{
    public SessionFact.Requested? Request { get; init; }
    public SessionFact.Closed? Close { get; init; }
    public string? Why { get; init; }
    public SessionFact.Opened? Attempt { get; init; }
    public string? ProfileHash { get; init; }
    public string? GivenHash { get; init; }
    public int? Run { get; init; }
    public int? AttemptNumber { get; init; }
    public IReadOnlyList<string>? Launches { get; init; }
    public SessionFact.RunOpened? Opening { get; init; }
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
    public SessionFact.ActIntended? Intent { get; init; }
    public long? IntentSeq { get; init; }
    public string? Child { get; init; }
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
    public Words? Action => Intent is null ? null : Words.Status(Intent.Class);
    public Words? Caught => Intent is null ? null : Words.Status(Intent.Caught);
    public Words? Delivery => Answer?.End is RuntimeProtocol.WorkAnswer or Kinds.TimedOut or Kinds.Interrupted or Kinds.Refused
        ? new($"status.{Answer.End}") : null;
    public Words? WaitReason => Waiting is null ? null : new("status.limit");
    public Words? MoveReason => Move is { } move ? Words.Status(move.Why) : null;
    public IEnumerable<Words>? Steps => Policy?.OnLimit.Select(Words.Status);
    public Words? TrimStep => Trim?.Step is "thoughts" or "heads" or "summary" ? new($"status.{Trim.Step}") : null;
}
