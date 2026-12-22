using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;

namespace Daoris.Views;

public enum SessionSection { NeedsYou, Active, Earlier }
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
    public Panel? Panel { get; init; }
    public SessionNavigation? Navigation { get; init; }
    public IReadOnlyList<ProviderView>? Providers { get; init; }
    public UsageDay? Usage { get; init; }
    public TerminalView? Terminal { get; init; }
    public string? GroupBy { get; init; }
    public SessionSection? Section { get; init; }
    public Words? State { get; init; }
    public Words? Detail { get; init; }
    public Words? Wait { get; init; }
    public DateTimeOffset? Until { get; init; }
    /// <summary>The last real progress of a working session that has been silent since, waiting on nothing.</summary>
    public DateTimeOffset? Quiet { get; init; }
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
