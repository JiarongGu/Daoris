using System.Text.Json;
using System.Text.Json.Serialization;
using Daoris.Configuration;
using Daoris.Kernel;

namespace Daoris.Runtime;

/// <summary>What the runtime writes about a session (note 41), each a broadcast whose subject is the session's id and whose body is the fact: the kinds the
/// window watches and the runtime folds into its table, save live text, which it never folds.</summary>
public abstract record SessionFact(string Session)
{
    /// <summary>The session opened at an attempt, for its role at its place, with the cast its start asked (none where it asked none) and the consumer
    /// configuration opened for the attempt.</summary>
    public sealed record Opened(string Session, int Attempt, string Role, Place Place, Cast? Asked, long Consumer) : SessionFact(Session);
    /// <summary>An entry, a message among them given to the running turn of its number where it went mid-turn.</summary>
    public sealed record Entered(string Session, Entry Entry, int? Turn = null) : SessionFact(Session);
    public sealed record RunOpened(string Session, int Run, string Provider, string? Mark) : SessionFact(Session);
    /// <summary>A turn of the run started, its input the entry of that number.</summary>
    public sealed record TurnStarted(string Session, int Run, int Turn, int Input) : SessionFact(Session);
    /// <summary>An act's intent: the act the run proposed, by its own id, of its class, on a door where it is a door's, with its input, and whether Daoris
    /// decides it or only saw it.</summary>
    public sealed record ActIntended(string Session, int Run, int Turn, string Act, ActClass Class, string? Door, string Input, Catch Caught)
        : SessionFact(Session);
    /// <summary>An act's outcome: how it ended, and its result, the entry it becomes.</summary>
    public sealed record ActEnded(string Session, string Act, ActEnd End, Entry Result) : SessionFact(Session);
    /// <summary>An act settled without an outcome, as its run closed: the note it leaves, an entry.</summary>
    public sealed record CutOff(string Session, string Act, Entry Note) : SessionFact(Session);
    /// <summary>A turn ended: what actually ran, as its run reported it first, and why it ended.</summary>
    public sealed record TurnEnded(string Session, int Run, int Turn, Report.Ran? Ran, string Reason) : SessionFact(Session);
    /// <summary>The session ended: it handed back its result, or it failed, saying why.</summary>
    public sealed record Closed(string Session, string? Result = null, string? Failed = null) : SessionFact(Session);
    public sealed record RunClosed(string Session, int Run, string Reason) : SessionFact(Session);
    /// <summary>The session's state changed: the fact the window watches, and the one the fold reads the state from, with its reason where it carries one.
    /// </summary>
    public sealed record Became(string Session, SessionState State, string? Why = null) : SessionFact(Session);
    /// <summary>Live text, a part of a text the turn has not completed: shown to watchers, never folded.</summary>
    public sealed record Streamed(string Session, string Text) : SessionFact(Session);

    static readonly JsonSerializerOptions Wire = new(JsonSerializerOptions.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    [JsonIgnore]
    public string Kind => this switch
    {
        Opened => RuntimeService.Opened,
        Entered => RuntimeService.Entered,
        RunOpened => RuntimeService.RunOpened,
        TurnStarted => RuntimeService.TurnStarted,
        ActIntended => RuntimeService.ActIntent,
        ActEnded => RuntimeService.ActOutcome,
        CutOff => RuntimeService.ActCutOff,
        TurnEnded => RuntimeService.TurnEnded,
        Closed => RuntimeService.Closed,
        RunClosed => RuntimeService.RunClosed,
        Became => RuntimeService.Became,
        Streamed => RuntimeService.Streamed,
        _ => throw new InvalidOperationException($"{GetType().Name} is no fact the runtime writes"),
    };

    /// <summary>The fact as the runtime sends it, following from the message given where there is one.</summary>
    public Message ToMessage(long? re = null) => new(Kind, Session) { Re = re, Body = JsonSerializer.Serialize(this, GetType(), Wire) };
}
