using Daoris.Configuration;
using Xunit;

namespace Daoris.Runtime.Tests;

public sealed class SessionTests
{
    const string Result = "built";

    [Theory]
    [InlineData("opened", "role=builder place=w asked=p resident=False")]
    [InlineData("opened run", "resident=True mark=m")]
    [InlineData("opened run turn intent done", "result=built entries=1 open=0")]
    [InlineData("opened run turn intent cut", "result= entries=1 open=0")]
    [InlineData("opened run turn intent refused ended", "result=")]
    [InlineData("opened run turn intent done ended closed gone", "resident=False result=built")]
    [InlineData("opened entry run turn ended reopened", "attempt=2 consumer=8 entries=1 run=1 turn=1 role=builder")]
    [InlineData("opened run turn intent done reopened", "result=")]
    [InlineData("opened run turn stream", "turning=True entries=0")]
    [InlineData("opened run turn ended", "turning=False")]
    [InlineData("opened run turn hit", "limit=day/large/0")]
    [InlineData("opened run turn hit hit limited gone reopened", "limit=day/large/1")]
    [InlineData("opened run turn hit limited next other limited", "limit=day/small/1")]
    [InlineData("opened run turn hit limited next ended", "limit=")]
    [InlineData("opened run turn working failed", "state=Failed why=fell")]
    [InlineData("unprepared failed", "state=Failed why=fell result=")]
    [InlineData("opened entry said message", "waiting=2,4")]
    [InlineData("opened entry message run turn", "waiting=4")]
    [InlineData("opened instructions entry run turn waiting reply ended next", "window=1,2,4,3")]
    [InlineData("opened instructions entry run turn said reply ended missed", "window=1,2,4 waiting=3")]
    [InlineData("opened instructions entry run turn ran said", "window=1,2")]
    [InlineData("opened instructions entry run turn ran said message lost gone", "window=1,2 waiting=3,4")]
    [InlineData("opened instructions entry run turn ended gone retry queued stopped reopened", "waiting= window=1,2")]
    public void A_session_is_the_fold_of_what_was_written_about_it_its_state_as_session_state_last_told_it(string facts, string kept)
    {
        SessionFact Of(string word) => word switch
        {
            "opened" => new SessionFact.Opened("s", 1, "builder", new Place("w"), new Cast("p"), 7),
            "reopened" => new SessionFact.Opened("s", 2, "builder", new Place("w"), new Cast("p"), 8),
            "instructions" => new SessionFact.Entered("s", new Entry(1, Entry.Instructions, "")),
            "entry" => new SessionFact.Entered("s", new Entry(2, Entry.Brief, "build it")),
            "waiting" => new SessionFact.Entered("s", new Entry(3, Entry.Message, "test it")),
            "reply" => new SessionFact.Entered("s", new Entry(4, Entry.Said, "built")),
            "next" => new SessionFact.TurnStarted("s", 1, 2, 3),
            "retry" => new SessionFact.Entered("s", new Entry(3, Entry.Continue, "continue")),
            "queued" => new SessionFact.Became("s", SessionState.Queued),
            "stopped" => new SessionFact.Became("s", SessionState.Stopped),
            "said" => new SessionFact.Entered("s", new Entry(3, Entry.Message, "and test it"), Turn: 1),
            "missed" => new SessionFact.Deferred("s", 3),
            "message" => new SessionFact.Entered("s", new Entry(4, Entry.Message, "and land it")),
            "run" => new SessionFact.RunOpened("s", 1, new Cast("p", Account: "day"), "m", Opening.Cold, Seeding.Native, [], 100, 0),
            "hit" or "other" => new SessionFact.Limited("s", 1, null, null, word == "hit" ? "large" : "small"),
            "limited" => new SessionFact.TurnEnded("s", 1, 1, null, "limited"),
            "turn" => new SessionFact.TurnStarted("s", 1, 1, 2),
            "ran" => new SessionFact.TurnRan("s", 1, 1, new("p", null, null, null)),
            "lost" => new SessionFact.TurnEnded("s", 1, 1, new("p", null, null, null), "cut"),
            "intent" => new SessionFact.ActIntended("s", new(1, 1, "a"), ActClass.Door, Session.HandBack, Result, Catch.Decided),
            "done" => new SessionFact.ActEnded("s", new(1, 1, "a"), ActEnd.Done, new Entry(1, Entry.ActResult, "handed back")),
            "refused" => new SessionFact.ActEnded("s", new(1, 1, "a"), ActEnd.Refused, new Entry(1, Entry.ActResult, "refused")),
            "cut" => new SessionFact.CutOff("s", new(1, 1, "a"), new Entry(1, Entry.CutOff, "cut off")),
            "ended" => new SessionFact.TurnEnded("s", 1, 1, new Report.Ran("p", null, null, null), "yielded"),
            "closed" => new SessionFact.Closed("s", Result),
            "unprepared" => new SessionFact.Closed("s", Failed: "fell"),
            "stream" => new SessionFact.Streamed("s", "it is"),
            "working" => new SessionFact.Became("s", SessionState.Working),
            "failed" => new SessionFact.Became("s", SessionState.Failed, "fell"),
            _ => new SessionFact.RunClosed("s", 1, "closed"),
        };

        var start = new SessionFact.Requested("s", "builder", new Place("w"), "build it", new Cast("p"));
        var session = facts.Split(' ').Select(Of).Aggregate(Session.Fold(null, start), (s, fact) => Session.Fold(s, fact));

        var keys = kept.Split(' ').Select(k => k.Split('=')[0]).ToList();
        Assert.Equal(kept.Split(' '), keys.Select(k => $"{k}=" + k switch
        {
            "role" => session.Role,
            "limit" => session.Limit is { } l ? $"{l.Account}/{l.Family}/{l.Attempts}" : "",
            "place" => session.Place.Workspace,
            "asked" => session.Asked?.Provider,
            "state" => session.State.ToString(),
            "resident" => session.Resident.ToString(),
            "mark" => session.Runs[^1].Mark,
            "result" => session.Result,
            "attempt" => session.Attempt.ToString(),
            "consumer" => session.Consumer.ToString(),
            "entries" => session.Entries.Count.ToString(),
            "run" => session.Run.ToString(),
            "why" => session.Why,
            "waiting" => string.Join(',', session.Waiting),
            "window" => string.Join(',', session.Assemble().Entries.Select(e => e.N)),
            "turning" => session.Turning.ToString(),
            "open" => session.Open.Count.ToString(),
            _ => session.Turn.ToString(),
        }));
    }
}
