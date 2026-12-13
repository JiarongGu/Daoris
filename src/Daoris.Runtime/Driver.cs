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
/// <see cref="Report.TurnEnded"/> last; an act it proposes on one of Daoris's doors waits for its result. A message said to a running turn, by its number, is
/// given to it where the card says it takes one; an interrupt of a running turn ends it, reported ended `interrupted`, and keeps the run. Either, naming a
/// turn that is not running, does nothing. Disposed, it closes and reports <see cref="Report.RunEnded"/>.</summary>
public interface IRun : IAsyncDisposable
{
    Task Turn(int turn, Entry input, CancellationToken ct);

    Task Say(int turn, Entry message, CancellationToken ct);

    Task Interrupt(int turn, CancellationToken ct);

    Task Result(string act, ActEnd end, string text, CancellationToken ct);
}

/// <summary>Where a run reports, in the order things happen to it.</summary>
public interface IRunSink
{
    void Report(Report report);
}

/// <summary>What a driver says of itself, as much of note 41's card as slice 2 reads: the provider it drives, by which a cast picks it, and whether it takes a
/// message mid-turn.</summary>
public sealed record Card(string Provider, bool MidTurn = false);

/// <summary>What a run opens from: its session, the cast asked, and the window, the session's entries before the first turn's input.</summary>
public sealed record RunStart(string Session, Cast Cast, ImmutableArray<Entry> Window);

/// <summary>One entry of a session's context, numbered in its order: its kind (`instructions` or `brief`, each pinned, the agent's `text` or the person's
/// `message`) and its text.</summary>
public sealed record Entry(int N, string Kind, string Text, bool Pinned = false)
{
    public const string Instructions = "instructions", Brief = "brief", Said = "text", Message = "message";
}

/// <summary>How an act ended: carried out, or refused, by the gate or by the door's service.</summary>
public enum ActEnd { Done, Refused }

/// <summary>What a run reports: it is ready, with the mark a later run may resume from; what actually ran in the turn (the provider, the account, the model and
/// the effort); live text, a part of a text not yet completed; a text completed; an act it proposes, by its own id, on a door with its input; why the turn
/// ended; why the run ended.</summary>
public abstract record Report
{
    public sealed record Ready(string? Mark) : Report;
    public sealed record Ran(string Provider, string? Account, string? Model, string? Effort) : Report;
    public sealed record Partial(string Part) : Report;
    public sealed record Text(string Said) : Report;
    public sealed record ActProposed(string Act, string Door, string Input) : Report;
    public sealed record TurnEnded(string Reason) : Report;
    public sealed record RunEnded(string Reason) : Report;
}
