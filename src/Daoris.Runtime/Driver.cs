using System.Collections.Immutable;
using Daoris.Configuration;

namespace Daoris.Runtime;

/// <summary>A provider's driver (note 41): it translates and decides nothing, and holds no session's state. Its card says what it drives; it opens a run, one
/// life of the provider's conversation, which reports through its sink what happens, <see cref="Report.Ready"/> first unless it dies opening.</summary>
public interface IDriver
{
    Card Describe();

    Task<IRun> Open(RunStart start, IRunSink sink, CancellationToken ct);
}

/// <summary>One life of a provider's conversation. A turn, by its number, starts from its input and its reports follow, <see cref="Report.Ran"/> first and
/// <see cref="Report.TurnEnded"/> last unless the run dies first. An act it proposes on one of Daoris's doors waits for its result, and one of the provider's own that its card calls
/// decided waits for its decision: allowed, the provider does it and its done is reported; refused, it does not, and the agent is told the reason. A message
/// said to a running turn, by its number, is given to it where the card says it takes one; an interrupt of a running turn ends it, reported ended
/// `interrupted`, and keeps the run. A message, an interrupt or a decision for a turn that is not running does nothing. Disposed, it closes and reports
/// <see cref="Report.RunEnded"/> unless it already reported its death.</summary>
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
    public required Seeding Seeding { get; init; }
    public bool Resumes { get; init; }
    public bool MidTurn { get; init; }
    public bool Restrictable { get; init; }
    public ImmutableDictionary<ActClass, Catch> Catches { get; init; } = ImmutableDictionary<ActClass, Catch>.Empty;

    /// <summary>The requested model, or the first on the card when the cast leaves it open.</summary>
    public Model? Resolve(string? name) => Models.FirstOrDefault(m => name is null || name == m.Name);

    /// <summary>How far an act of the class is caught: a door's always decided, a class the card does not name unseen.</summary>
    public Catch Caught(ActClass of) => of == ActClass.Door ? Catch.Decided : Catches.GetValueOrDefault(of, Catch.Unseen);
}

/// <summary>A model offered by the provider and its context window in tokens.</summary>
public sealed record Model(string Name, int Window);

/// <summary>Whether the driver takes native entries or a single plain rendering.</summary>
public enum Seeding { Native, Plain }

/// <summary>What an act does: reads, writes, runs a program, fetches, acts through one of Daoris's doors, starts a helper of the provider's own, or anything
/// else.</summary>
public enum ActClass { Read, Write, Run, Fetch, Door, Helper, Other }

/// <summary>How far a class of act is caught: Daoris decides it before it happens; it is reported but cannot be held; or it is not seen at all.</summary>
public enum Catch { Decided, Seen, Unseen }

/// <summary>The doors beside the seed. Native drivers get Window, plain drivers get Plain. With a mark either holds only the additions.</summary>
public sealed record RunStart(string Session, int Run, Cast Cast, Harness Harness, ImmutableSortedDictionary<string, Door> Doors,
    ImmutableArray<Entry> Window, string? Plain, string? Mark);

/// <summary>Open could not restore the marked window. No run started and nothing was reported.</summary>
public sealed class MarkRefusedException : Exception;

/// <summary>An act's run, turn and the driver's id within that turn. The driver may reuse the id in another turn.</summary>
public sealed record ActId(int Run, int Turn, string Id);

/// <summary>The operation paired with its result or cut-off note. Only a result has a known end.</summary>
public sealed record Call(ActClass Class, string? Door, string Input, ActEnd? End);

/// <summary>One entry of a session's context, numbered when written: its kind (`instructions` or `brief`, each pinned, the agent's `text`, the person's
/// `message`, unfinished `partial` text, the runtime's `continue`, an act's `result`, or the note an act `cutoff` leaves) and its text. A large result holds its
/// head and where the whole is kept under Daoris's home or why it could not be kept.</summary>
public sealed record Entry(int N, string Kind, string Text, string? Kept = null, string? NotKept = null, int? Tokens = null, ActId? Act = null)
{
    public bool Pinned => Kind is Instructions or Brief;
    public Call? Call { get; init; }

    public const string Instructions = "instructions", Brief = "brief", Said = "text", Message = "message", ActResult = "result", CutOff = "cutoff";
    public const string Partial = "partial", Continue = "continue";
}

/// <summary>How an act ended: carried out, or refused, by the gate or by the door's service.</summary>
public enum ActEnd { Done, Refused }

/// <summary>What a run reports: it is ready, with the mark a later run may resume from; what actually ran in the turn (the provider, the account, the model and
/// the effort); live text, a part of a text not yet completed; a text completed; an act it proposes, by its own id, of its class, on a door where it is a
/// door's, with its input; an act of the provider's own done, with its result; why the turn ended; why the run ended.</summary>
public abstract record Report
{
    public sealed record Ready(string? Mark) : Report;
    public sealed record Ran(string Provider, string? Account, string? Model, string? Effort) : Report;
    public sealed record Partial(string Part) : Report;
    public sealed record Text(string Said, int? Tokens = null) : Report;
    public sealed record ActProposed(ActId Act, ActClass Class, string? Door, string Input) : Report;
    public sealed record ActDone(ActId Act, string Result, int? Tokens = null) : Report;
    public sealed record TurnEnded(string Reason) : Report;
    public sealed record RunEnded(string Reason) : Report;
}
