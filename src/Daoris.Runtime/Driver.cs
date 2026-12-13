using System.Collections.Immutable;
using Daoris.Configuration;

namespace Daoris.Runtime;

/// <summary>A provider's driver (note 41): it translates and decides nothing, and holds no session's state. Its card says what it drives; it opens a run, one
/// life of the provider's conversation, which reports through its sink what happens, <see cref="Report.Ready"/> first.</summary>
public interface IDriver
{
    Card Describe();

    Task<IRun> Open(RunStart start, IRunSink sink, CancellationToken ct);
}

/// <summary>One life of a provider's conversation. A turn, by its number, starts from its input and its reports follow, <see cref="Report.Ran"/> first and
/// <see cref="Report.TurnEnded"/> last; an act it proposes on one of Daoris's doors waits for its result, and one of the provider's own that its card calls
/// decided waits for its decision: allowed, the provider does it and its done is reported; refused, it does not, and the agent is told the reason. A message
/// said to a running turn, by its number, is given to it where the card says it takes one; an interrupt of a running turn ends it, reported ended
/// `interrupted`, and keeps the run. A message, an interrupt or a decision for a turn that is not running does nothing. Disposed, it closes and reports
/// <see cref="Report.RunEnded"/>.</summary>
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

/// <summary>What a driver says of itself (note 41's card): the provider it drives, by which a cast picks it; its models, each with its window and efforts;
/// how a run is seeded; whether it takes a message mid-turn; whether runs resume; whether the provider's own compaction can be switched off; whether fill
/// and usage are reported; whether the provider is restrictable, its own tools switched off; and how far each class of act is caught.</summary>
public sealed record Card(string Provider)
{
    public ImmutableArray<Model> Models { get; init; } = [];
    public Seeding Seeding { get; init; }
    public bool MidTurn { get; init; }
    public bool Resumes { get; init; }
    public bool CompactionOff { get; init; }
    public bool Fill { get; init; }
    public bool Usage { get; init; }
    public bool Restrictable { get; init; }
    public ImmutableDictionary<ActClass, Catch> Catches { get; init; } = ImmutableDictionary<ActClass, Catch>.Empty;

    /// <summary>How far an act of the class is caught: a door's always decided, a class the card does not name unseen.</summary>
    public Catch Caught(ActClass of) => of == ActClass.Door ? Catch.Decided : Catches.GetValueOrDefault(of, Catch.Unseen);
}

/// <summary>A model the provider runs: its name, its window in tokens and the efforts it takes.</summary>
public sealed record Model(string Name, int Window, ImmutableArray<string> Efforts);

/// <summary>How a run is given its window: as the provider's own turns, or as the runtime's one plain rendering.</summary>
public enum Seeding { Native, Plain }

/// <summary>What an act does: reads, writes, runs a program, fetches, acts through one of Daoris's doors, starts a helper of the provider's own, or anything
/// else.</summary>
public enum ActClass { Read, Write, Run, Fetch, Door, Helper, Other }

/// <summary>How far a class of act is caught: Daoris decides it before it happens; it is reported but cannot be held; or it is not seen at all.</summary>
public enum Catch { Decided, Seen, Unseen }

/// <summary>What a run opens from: its session, the cast asked, its harness (restricted, the provider's own tools are switched off) and the window, the
/// session's entries before the first turn's input.</summary>
public sealed record RunStart(string Session, int Run, Cast Cast, Harness Harness, ImmutableArray<Entry> Window);

/// <summary>The driver may reuse its id in another turn.</summary>
public sealed record ActId(int Run, int Turn, string Id);

/// <summary>One entry of a session's context, numbered in its order: its kind (`instructions` or `brief`, each pinned, the agent's `text`, the person's
/// `message`, an act's `result`, or the note an act `cutoff` leaves) and its text; a result too large to hold whole holds its head, and where the whole is
/// kept, under Daoris's home.</summary>
public sealed record Entry(int N, string Kind, string Text, bool Pinned = false, string? Kept = null)
{
    public const string Instructions = "instructions", Brief = "brief", Said = "text", Message = "message", ActResult = "result", CutOff = "cutoff";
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
    public sealed record Text(string Said) : Report;
    public sealed record ActProposed(ActId Act, ActClass Class, string? Door, string Input) : Report;
    public sealed record ActDone(ActId Act, string Result) : Report;
    public sealed record TurnEnded(string Reason) : Report;
    public sealed record RunEnded(string Reason) : Report;
}
