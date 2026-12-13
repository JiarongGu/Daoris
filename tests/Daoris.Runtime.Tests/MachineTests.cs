using System.Collections.Immutable;
using Xunit;

namespace Daoris.Runtime.Tests;

public sealed class MachineTests
{
    static readonly SessionFact.ActIntended Intent = new("s", 1, 1, "a", Session.HandBack, "built");

    [Theory]
    [InlineData("WaitingOnPerson", "say", "Working", "context.entry turn.started:3 session.state")]
    [InlineData("Working", "say", "Working", "context.entry")]
    [InlineData("Working", "say mid-turn", "Working", "context.entry>1")]
    [InlineData("WaitingOnPerson", "say mid-turn", "Working", "context.entry turn.started:3 session.state")]
    [InlineData("Queued", "say", "Queued", "context.entry")]
    [InlineData("Working", "interrupt", "Working", "")]
    [InlineData("Acting", "stop", "Stopped", "session.state")]
    [InlineData("Queued", "stop", "Stopped", "session.state")]
    [InlineData("Stopped", "resume", "Stopped", "")]
    [InlineData("Starting waiting", "run opened", "Working", "run.opened turn.started:2 session.state")]
    [InlineData("Starting", "run opened", "WaitingOnPerson", "run.opened session.state")]
    [InlineData("Stopped waiting", "run opened", "Stopped", "run.opened")]
    [InlineData("Working", "text", "Working", "context.entry")]
    [InlineData("Working", "intent", "Acting", "act.intent session.state")]
    [InlineData("Acting", "outcome", "Working", "act.outcome session.state")]
    [InlineData("Working handed-back", "turn ended", "Done", "turn.ended session.closed session.state")]
    [InlineData("Working waiting", "turn ended", "Working", "turn.ended turn.started:2")]
    [InlineData("Working", "turn ended", "WaitingOnPerson", "turn.ended session.state")]
    [InlineData("Stopped waiting", "turn ended", "Stopped", "turn.ended")]
    [InlineData("Stopped", "run closed", "Stopped", "run.closed")]
    [InlineData("Done", "say", "Done", "refused: it is done")]
    [InlineData("Failed", "stop", "Failed", "refused: it failed")]
    [InlineData("Stopped", "say", "Stopped", "refused: it is stopped")]
    [InlineData("Stopped", "stop", "Stopped", "refused: it is stopped")]
    [InlineData("WaitingOnPerson", "resume", "WaitingOnPerson", "refused: it is not stopped")]
    [InlineData("WaitingOnPerson", "interrupt", "WaitingOnPerson", "refused: no turn of it is running")]
    [InlineData("none", "say", "none", "refused: it names no session of the runtime's")]
    public void Each_verb_and_report_takes_a_session_from_its_state_to_the_next_writing_what_its_row_says(string state, string happened, string next,
        string written)
    {
        var words = state.Split(' ');
        var session = words[0] == "none" ? null : new Session("s")
        {
            State = Enum.Parse<SessionState>(words[0]), Run = 1, Turn = 1, Resident = true,
            Entries = [new Entry(1, Entry.Instructions, "", Pinned: true), new Entry(2, Entry.Brief, "build it", Pinned: true)],
            Waiting = words.Contains("waiting") ? [2] : [], Result = words.Contains("handed-back") ? "built" : null,
            Open = ImmutableDictionary<string, SessionFact.ActIntended>.Empty.Add("a", Intent),
        };
        object what = happened switch
        {
            "say" or "say mid-turn" => new Verb.Say("and test it"),
            "interrupt" => new Verb.Interrupt(),
            "stop" => new Verb.Stop(),
            "resume" => new Verb.Resume(),
            "run opened" => new SessionFact.RunOpened("s", 2, "p", "m"),
            "text" => new SessionFact.Entered("s", new Entry(3, Entry.Said, "it is built")),
            "intent" => Intent,
            "outcome" => new SessionFact.ActEnded("s", "a", ActEnd.Done, "handed back"),
            "turn ended" => new SessionFact.TurnEnded("s", 1, 1, new Report.Ran("p", null, null, null), "yielded"),
            _ => new SessionFact.RunClosed("s", 1, "closed"),
        };

        var step = Machine.On(session, what, midTurn: happened == "say mid-turn");

        var after = step.Written.Aggregate(session, (s, fact) => Session.Fold(s, fact));
        Assert.Equal((next, written), (after?.State.ToString() ?? "none", step.Refused is { } why ? $"refused: {why}" : string.Join(' ', step.Written.Select(Word))));
    }

    /// <summary>A fact's kind, with the turn a message went to mid-turn and the input a turn started from.</summary>
    static string Word(SessionFact fact) => fact.Kind[..fact.Kind.IndexOf('@')] + fact switch
    {
        SessionFact.Entered { Turn: { } turn } => $">{turn}",
        SessionFact.TurnStarted t => $":{t.Input}",
        _ => "",
    };
}
