using Daoris.Configuration;
using Xunit;

namespace Daoris.Runtime.Tests;

public sealed class SessionTests
{
    const string Result = "built";

    [Theory]
    [InlineData("opened", "role=builder place=w asked=p state=Starting resident=False")]
    [InlineData("opened run", "state=Starting resident=True mark=m")]
    [InlineData("opened run turn", "state=Working")]
    [InlineData("opened run turn intent", "state=Acting")]
    [InlineData("opened run turn intent done", "state=Working result=built")]
    [InlineData("opened run turn intent refused ended", "state=WaitingOnPerson result=")]
    [InlineData("opened run turn intent done ended closed gone", "state=Done resident=False result=built")]
    [InlineData("opened entry run turn ended reopened", "attempt=2 consumer=8 state=Starting entries=1 run=1 turn=1 role=builder")]
    [InlineData("opened run turn failed", "state=Failed why=fell result=")]
    [InlineData("failed", "state=Failed why=fell")]
    public void A_session_is_the_fold_of_what_was_written_about_it_keeping_what_a_later_attempt_needs(string facts, string kept)
    {
        SessionFact Of(string word) => word switch
        {
            "opened" => new SessionFact.Opened("s", 1, "builder", new Place("w"), new Cast("p"), 7),
            "reopened" => new SessionFact.Opened("s", 2, "builder", new Place("w"), new Cast("p"), 8),
            "entry" => new SessionFact.Entered("s", new Entry(1, Entry.Brief, "build it", Pinned: true)),
            "run" => new SessionFact.RunOpened("s", 1, "p", "m"),
            "turn" => new SessionFact.TurnStarted("s", 1, 1, 2),
            "intent" => new SessionFact.ActIntended("s", 1, 1, "a", Session.HandBack, Result),
            "done" => new SessionFact.ActEnded("s", "a", ActEnd.Done, "handed back"),
            "refused" => new SessionFact.ActEnded("s", "a", ActEnd.Refused, "refused"),
            "ended" => new SessionFact.TurnEnded("s", 1, 1, new Report.Ran("p", null, null, null), "yielded"),
            "closed" => new SessionFact.Closed("s", Result),
            "failed" => new SessionFact.Closed("s", Failed: "fell"),
            _ => new SessionFact.RunClosed("s", 1, "closed"),
        };

        var session = facts.Split(' ').Select(Of).Aggregate((Session?)null, Session.Fold)!;

        var keys = kept.Split(' ').Select(k => k.Split('=')[0]).ToList();
        Assert.Equal(kept.Split(' '), keys.Select(k => $"{k}=" + k switch
        {
            "role" => session.Role,
            "place" => session.Place.Workspace,
            "asked" => session.Asked?.Provider,
            "state" => session.State.ToString(),
            "resident" => session.Resident.ToString(),
            "mark" => session.Mark,
            "result" => session.Result,
            "attempt" => session.Attempt.ToString(),
            "consumer" => session.Consumer.ToString(),
            "entries" => session.Entries.Count.ToString(),
            "run" => session.Run.ToString(),
            "why" => session.Why,
            _ => session.Turn.ToString(),
        }));
    }
}
