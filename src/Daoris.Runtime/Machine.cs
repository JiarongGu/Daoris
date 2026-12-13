using System.Collections.Immutable;

namespace Daoris.Runtime;

/// <summary>What the person asks of a session (note 41): a message said to it, its running turn interrupted, the session stopped, or a stopped one resumed.
/// </summary>
public abstract record Verb
{
    public sealed record Say(string Text) : Verb;
    public sealed record Interrupt : Verb;
    public sealed record Stop : Verb;
    public sealed record Resume : Verb;
}

public static class Machine
{
    public sealed record Step(ImmutableArray<SessionFact> Written, string? Refused = null);

    public static Step On(Session? s, object happened, bool midTurn = false) => throw new NotImplementedException();
}
