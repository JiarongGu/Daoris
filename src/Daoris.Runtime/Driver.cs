using System.Collections.Immutable;
using System.Text.Json.Serialization;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

/// <summary>A provider's driver (note 41): it translates and decides nothing, and holds no session's state. Its card says what it drives; it opens a run, one
/// life of the provider's conversation, which reports through its sink what happens, <see cref="Report.Ready"/> first unless it dies opening.</summary>
public interface IDriver
{
    Card Describe();
    AccountAccess? Accounts => null;

    /// <summary>Use only this opening's machine for Hal calls. The life retires it on close or mark refusal.</summary>
    Task<IRun> Open(RunStart start, IRunSink sink, IMachine machine, CancellationToken ct);
}

/// <summary>One life of a provider's conversation. A turn, by its number, starts from its input and its reports follow, <see cref="Report.Ran"/> first and
/// <see cref="Report.TurnEnded"/> last unless the run dies or an interrupt expires first. An act it proposes on one of Daoris's doors waits for its result.
/// An own act waits for its decision where the card promises this or the provider asks on this call. On allow the provider does it and reports it done.
/// On refusal the act does not happen. The card says whether the reason reaches the agent. A message
/// is reported as <see cref="Report.SayTaken"/> on provider confirmation or <see cref="Report.SayNotTaken"/> on a miss, even if the turn just ended.
/// An interrupt honoured in time ends its turn as `interrupted` and keeps the run. A late interrupt or decision does nothing. Disposed, it closes and reports
/// <see cref="Report.RunEnded"/> unless it already reported its death.
/// Turn, Say, Interrupt, Decide and Result must return a task without blocking. The inbox waits for
/// each call's synchronous part before it can start the next call, including an interrupt.</summary>
public interface IRun : IAsyncDisposable
{
    Task Turn(int turn, Entry input, CancellationToken ct);

    Task Say(int turn, Entry message, CancellationToken ct);

    Task Interrupt(int turn, CancellationToken ct);

    Task Decide(ActId act, bool allow, string? reason, CancellationToken ct);

    Task Result(ActId act, ActEnd end, string text, CancellationToken ct);
}

/// <summary>Where a run reports, in the order things happen to it.</summary>
public interface IRunSink
{
    void Report(Report report);
}

/// <summary>A driver's provider, models, seed format, support for resume, mid-turn messages and restriction, and how it handles each act class.</summary>
public sealed record Card(string Provider)
{
    public required ImmutableArray<Model> Models { get; init; }
    /// <summary>The provider can check an explicit name at launch and report capacity with Fill.</summary>
    public bool AcceptsNamedModels { get; init; }
    /// <summary>Each Ran gives the entire model and effort pair, including fields now unknown.
    /// Otherwise a driver may supply the two fields in separate observations.</summary>
    public bool ReportsFullTier { get; init; }
    /// <summary>Environment names to check in a role preview. The driver and Hal
    /// still resolve the actual launch when the attempt opens.</summary>
    public ImmutableArray<string> LaunchVariables { get; init; } = [];
    public required Seeding Seeding { get; init; }
    public bool Resumes { get; init; }
    public bool MidTurn { get; init; }
    public bool Restrictable { get; init; }
    /// <summary>The driver can keep native file reads while preventing writes and escalation.</summary>
    public bool ReadOnly { get; init; }
    /// <summary>Explicit model metadata wins. A driver serving one family can name it once.</summary>
    public string? Family { get; init; }
    public string FamilyOf(string model) => Resolve(model)?.Family ?? Family ?? model;
    /// <summary>The family of the model a cast asking for this name would run, none where the card offers no such model.</summary>
    public string? Maker(string? model) => Resolve(model) is { } resolved ? FamilyOf(resolved.Name) : null;
    internal bool Supports(Harness harness) => harness != Harness.Restricted || Restrictable;
    public bool DeliversRefusalReason { get; init; }
    public ImmutableDictionary<ActClass, Catch> Catches { get; init; } = ImmutableDictionary<ActClass, Catch>.Empty;

    /// <summary>The requested model, or the first on the card when the cast leaves it open.</summary>
    public Model? Resolve(string? name) => Models.FirstOrDefault(m => name is null || name == m.Name)
        ?? (AcceptsNamedModels && !string.IsNullOrWhiteSpace(name) ? new(name, null) : null);

    /// <summary>How far an act of the class is caught: a door's always decided, a class the card does not name unseen.</summary>
    public Catch Caught(ActClass of) => of == ActClass.Door ? Catch.Decided : Catches.GetValueOrDefault(of, Catch.Unseen);
    public bool Decides(Report.ActProposed act) => act.NeedsDecision || Caught(act.Class) == Catch.Decided;
}

/// <summary>A model offered by the provider and its context window in tokens.</summary>
public sealed record Model(string Name, int? Window, string? Family = null);

/// <summary>Whether the driver takes native entries or a single plain rendering.</summary>
public enum Seeding { Native, Plain }

/// <summary>What an act does: reads, writes, runs a program, fetches, acts through one of Daoris's doors, starts a helper of the provider's own, or anything
/// else.</summary>
public enum ActClass { Read, Write, Run, Fetch, Door, Helper, Other }

/// <summary>How far a class of act is caught: Daoris decides it before it happens; it is reported but cannot be held; or it is not seen at all.</summary>
public enum Catch { Decided, Seen, Unseen }

/// <summary>The doors beside the seed. Native drivers get Window, plain drivers get Plain. With a mark either holds only the additions.</summary>
public sealed record RunStart(string Session, int Run, Cast Cast, Harness Harness, ImmutableSortedDictionary<string, RunDoor> Doors,
    ImmutableArray<Entry> Window, string? Plain, string? Mark, string Folder, ImmutableSortedDictionary<string, string> Env)
{
    public bool ReadOnly { get; init; }
}

/// <summary>Open could not restore the marked window. Nothing was reported. The life proves the
/// launch has ended before handing a cold opening a fresh machine.</summary>
public sealed class MarkRefusedException : Exception;

/// <summary>An act's run, turn and the driver's id within that turn. The driver may reuse the id in another turn.</summary>
public sealed record ActId(int Run, int Turn, string Id);
public sealed record PlanStep(string Text, string? Status = null);
public sealed record FileLocation(string Path, int? Line = null);

/// <summary>The operation paired with its result or cut-off note. Only a result has a known end.</summary>
public sealed record Call(ActClass Class, string? Door, string Input, ActEnd? End);

/// <summary>One entry of a session's context, numbered when written: its kind (`instructions` or `brief`, each pinned, the agent's `text` or `thought`, a caller's
/// `message`, a `question`, `answer` or `reset`, unfinished `partial` text, `continue`, a summary request or summary, an act's `result`, or its `cutoff` note) and its text. A large result holds its
/// head and where the whole is kept under Daoris's home with its blob id or why it could not be kept.</summary>
public sealed record Entry(int N, string Kind, string Text, string? Kept = null, string? NotKept = null, int? Tokens = null, ActId? Act = null,
    string? From = null)
{
    public string Kind { get; } = Kind;
    public bool Pinned => Kind is Instructions or Brief;
    public Call? Call { get; init; }
    public string? Blob { get; init; }
    public string? From { get; } = Kind == Message ? RequireSender(From) : null;
    internal static string RequireSender(string? from) => !string.IsNullOrWhiteSpace(from) ? from
        : throw new System.Text.Json.JsonException("A message needs a sender in from.");
    internal bool FromPerson => From == Protocol.RuntimeProtocol.Person;
    internal Entry ForAgent() => From is null || FromPerson ? this : this with { Text = $"[from {From}]\n{Text}" };
    public string? OperationId { get; init; }
    public string? Seat { get; init; }
    public int? Reference { get; init; }
    internal long? QuestionId { get; init; }

    internal Entry Head(int length) => this with
    {
        Text = Text[..(char.IsHighSurrogate(Text[length - 1]) ? length - 1 : length)], Tokens = null,
    };

    public const string Instructions = "instructions", Brief = "brief", Said = "text", Message = "message", ActResult = "result", CutOff = "cutoff";
    public const string Partial = "partial", Continue = "continue", Thought = "thought", Reset = "reset";
    public const string Question = "question", Answer = "answer";
    public const string Summarise = "summarise", Summary = "summary";
}

/// <summary>How an act ended, including a plugin request withdrawn by a stop.</summary>
public enum ActEnd { Done, Refused, Cancelled }

/// <summary>What a run reports, in order. A later Ran supplies better evidence. Usage is the turn's totals so far.
/// Fill gives the provider's live token count and window capacity for the measured model.</summary>
public abstract record Report
{
    /// <summary>The driver's turn number routes the report in the inbox. The session facts keep their own identity.</summary>
    public abstract record ForTurn([property: JsonIgnore] int Turn) : Report;
    public abstract record ForAct(ActId Act) : Report;

    public sealed record Ready(string? Mark, string? Tree = null, bool Seeded = false) : Report;
    /// <summary>Evidence from provider output that the turn input and any deferred seed reached the provider.</summary>
    public sealed record Ran(int Turn, string Provider, string? Account, string? Model, string? Effort) : ForTurn(Turn)
    {
        public string? Family { get; init; }
    }
    public sealed record Partial(int Turn, string Part) : ForTurn(Turn);
    public sealed record Text(int Turn, string Said, int? Tokens = null) : ForTurn(Turn);
    public sealed record Thought(int Turn, string Content, int? Tokens = null) : ForTurn(Turn);
    public sealed record SayTaken(int Entry) : Report;
    public sealed record SayNotTaken(int Entry) : Report;
    public sealed record Progress(int Turn, IReadOnlyList<PlanStep>? Steps = null, string? Patch = null) : ForTurn(Turn);
    public sealed record ActProposed(ActId Act, ActClass Class, string? Door, string Input) : ForAct(Act)
    {
        /// <summary>The provider is holding this particular call, even if it only promises observation for the class.</summary>
        public bool NeedsDecision { get; init; }
        public IReadOnlyList<FileLocation>? Files { get; init; }
    }
    public sealed record ActDone(ActId Act, string Result, int? Tokens = null) : ForAct(Act);
    /// <summary>Turn totals so far. Cache reads and writes are not counted yet.</summary>
    public sealed record Usage(int Turn, long? Input, long? Output) : ForTurn(Turn)
    {
        public ReportedCost? Cost { get; init; }
    }
    public sealed record ReportedCost(string Amount, string Currency);
    public sealed record Quota(string Status, DateTimeOffset? Resets = null, string? Overage = null, double? Utilization = null,
        string? Window = null, bool Blocks = false) : Report;
    public sealed record Fill(int Turn, long Tokens, int Window, string Model) : ForTurn(Turn);
    public sealed record ProviderCompacted : Report;
    public sealed record LimitHit(string? Account = null, DateTimeOffset? Resets = null) : Report;
    public sealed record Malformed(string Raw) : Report;
    public sealed record TurnEnded(int Turn, string Reason, string? Detail = null) : ForTurn(Turn)
    {
        public static TurnEnded ProviderFailure(int turn, string why) => new(turn, "providerFailed", why);
    }
    public sealed record RunEnded(string Reason, int? Exit = null, ImmutableArray<string>? LastLines = null) : Report
    {
        public bool ProtocolFailure { get; init; }
    }
}
