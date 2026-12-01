using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Work.Tests;

/// <summary>What the holder of a role asked about a line is, for the session rail: an actor at work on that line while its question stands.</summary>
public class HolderRowsTests
{
    [Fact]
    public void A_holder_asked_about_a_line_is_an_actor_of_that_line_while_the_question_stands_and_none_once_it_is_answered()
    {
        var t = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var question = new Question("asker", "m", "reviewer", false, "is it right?", "", "", "", "", t.AddHours(1), "line-1");
        var holder = new Holder("reviewer", "m/w/r", "stub", "any", "stub-large");
        var owner = new Question("asker", "m", null, true, "may I?", "a", "b", "c", "d", t.AddHours(1), "line-1");
        QuestionState Open(string id, Question asked, string held, Holder? by) => new(id, id, asked, held, by, [], null, 1, t, null);
        var states = new[]
        {
            Open("q1", question, "role", holder), Open("q2", owner, "owner", null),
            Open("q3", question, "role", holder) with { Answer = new QuestionAnswer(new QuestionId("q3"), Outcome.Pass, "yes", "s", "stub-large") },
        };

        var rows = WorkRows.HolderRows(states, t);

        var row = Assert.Single(rows);
        Assert.Equal(("holder", Shape.Agent, "line-1", "reviewer", RowState.Working), (row.Kind, row.Shape, row.Subject, row.Title.Authored, row.State));
        Assert.Equal(("work.holder.on", "stub", "any"), (row.Detail!.Words!.Key, row.Detail.Words.Args!["agent"], row.Detail.Words.Args["account"]));
        Assert.Equal(t, row.Since);
    }

    [Fact]
    public void A_holders_wait_is_its_open_requests_who_answers_who_is_next_and_until_when_the_question_holds_its_requests_and_an_agents_ask_folds_until_its_exit()
    {
        var t = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var asked = new Question("asker", "m", "reviewer", false, "is it right?", "", "", "", "", t.AddHours(1), "line-1") { AskerActor = "builder" };
        var q = new QuestionState("q1", "q1", asked, "role", new Holder("reviewer", "m", "stub", "any"), [], null, 1, t, null, Request: "rq-2", Requests: ["rq-1", "rq-2"]);
        var earlier = Enumerable.Range(0, 8).ToDictionary(i => $"m{i}", i => new RequestState($"m{i}", new Request("role:reviewer@m", t.AddMinutes(i + 1), "q2"), "builder", new RequestEnd(Outcome.TimedOut, "", "bus", null, t.AddMinutes(i + 1)), t.AddMinutes(i)));
        var requests = new Dictionary<string, RequestState>(earlier)
        {
            ["rq-1"] = new("rq-1", new Request("role:reviewer@m", t.AddMinutes(30), "q1"), "builder", new RequestEnd(Outcome.TimedOut, "no answer", "bus", null, t.AddMinutes(30)), t),
            ["rq-2"] = new("rq-2", new Request("role:reviewer@m", t.AddMinutes(45), "q1"), "work", null, t.AddMinutes(30)),
        };
        Words Who(string? id) => new("actor." + id);
        bool Own(string? id) => id is "holder" or "builder";   // the agents; the bus is a job

        var card = WorkRows.QuestionRows([q], t, Who, Own, _ => false).Single();
        var answered = q with { Answer = new QuestionAnswer(new QuestionId("q1"), Outcome.Pass, "yes", "holder", "stub-large") };
        var talk = WorkRows.QuestionRows([answered], t, Who, Own, id => id == "builder").Single(r => r.Kind == "question");
        var exit = WorkRows.QuestionRows([q with { Held = "exit" }], t, Who, Own, _ => true).Single(r => r.Kind == "question");
        var rows = WorkRows.RequestRows([q], requests.GetValueOrDefault, Who, Own, _ => null).OrderBy(r => r.Id, StringComparer.Ordinal).ToList();
        var kept = WorkRows.RequestRows([q, q with { Id = "q2", Request = null, Requests = [.. earlier.Keys] }], requests.GetValueOrDefault, Who, Own, _ => null);

        Assert.Null(card.WaitsOn);   // the wait at a holder is its open request's to say, and the requests stand under the question
        Assert.Equal(["request/rq-1", "request/rq-2"], card.Children);
        var open = rows.Single(r => r.State == RowState.Waiting);
        Assert.Equal(("work.waits.request", "actor.holder", "actor.owner", t.AddMinutes(45)), (open.WaitsOn!.Words!.Key, open.WaitsOn.Words.Parts!["who"].Key, open.WaitsOn.Words.Parts["next"].Key, open.Deadline));
        Assert.Equal([("request/rq-1", RowState.Failed, t), ("request/rq-2", RowState.Waiting, t.AddMinutes(30))], rows.Select(r => (r.Id, r.State, r.Since!.Value)));
        Assert.All(rows, r => Assert.Equal(("request", "line-1"), (r.Kind, r.Subject)));
        Assert.Equal(("work.request.ended.bare", "actor.bus", "outcome.timedout", null), (rows[0].Detail!.Words!.Key, rows[0].Detail!.Words!.Parts!["by"].Key, rows[0].Detail!.Words!.Parts!["outcome"].Key, rows[0].Deadline));   // the outcome is the catalogue's word, a job's own English is not shown, and an ended request waits on nothing
        Assert.Equal(["request/m4", "request/m5", "request/m6", "request/m7", "request/rq-1", "request/rq-2"], kept.Select(r => r.Id).Order());   // the line's open requests and its five newest ended
        Assert.Equal((Shape.Fold, "work.talk.ask", "actor.builder", "outcome.pass", "stub-large"), (talk.Shape, talk.Title.Words!.Key, talk.Title.Words.Parts!["asker"].Key, talk.Title.Words.Parts["outcome"].Key, talk.Evidence.Tier));
        Assert.Equal((Shape.Card, RowState.NeedsYou), (exit.Shape, exit.State));   // an agent's ask nobody could answer is the owner's decision card
    }
}
