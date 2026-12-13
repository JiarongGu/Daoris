using Daoris.Configuration;
using Xunit;

namespace Daoris.Runtime.Tests;

public sealed class SessionTests
{
    const string Result = "the result";

    [Theory]
    [InlineData("run", SessionState.Starting, true, null)]
    [InlineData("run turn", SessionState.Working, true, null)]
    [InlineData("run turn intent", SessionState.Acting, true, null)]
    [InlineData("run turn intent done", SessionState.Working, true, Result)]
    [InlineData("run turn intent refused ended", SessionState.WaitingOnPerson, true, null)]
    [InlineData("run turn intent done ended closed gone", SessionState.Done, false, Result)]
    public void A_session_is_the_fold_of_what_was_written_about_it_a_hand_back_done_closing_it_at_its_turns_end(string facts, SessionState state, bool resident,
        string? result)
    {
        SessionFact Of(string word) => word switch
        {
            "run" => new SessionFact.RunOpened("s", 1, "p", null),
            "turn" => new SessionFact.TurnStarted("s", 1, 1, 2),
            "intent" => new SessionFact.ActIntended("s", 1, 1, "a", Session.HandBack, Result),
            "done" => new SessionFact.ActEnded("s", "a", ActEnd.Done, "handed back"),
            "refused" => new SessionFact.ActEnded("s", "a", ActEnd.Refused, "refused"),
            "ended" => new SessionFact.TurnEnded("s", 1, 1, new Report.Ran("p", null, null, null), "yielded"),
            "closed" => new SessionFact.Closed("s", Result),
            _ => new SessionFact.RunClosed("s", 1, "closed"),
        };

        var session = facts.Split(' ').Select(Of).Aggregate(Session.Fold(null, new SessionFact.Opened("s", 1, "builder", new Place("w"), new Cast("p"), 7)), Session.Fold);

        Assert.Equal((state, resident, result), (session.State, session.Resident, session.Result));
    }
}
