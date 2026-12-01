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
    public void A_holders_wait_names_its_request_and_who_is_next_each_request_is_a_row_of_its_line_and_an_agents_ask_folds_with_its_answer()
    {
        var t = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var asked = new Question("asker", "m", "reviewer", false, "is it right?", "", "", "", "", t.AddHours(1), "line-1") { AskerActor = "builder" };
        var q = new QuestionState("q1", "q1", asked, "role", new Holder("reviewer", "m", "stub", "any"), [], null, 1, t, null, Request: "rq-2", Requests: ["rq-1", "rq-2"]);
        var requests = new Dictionary<string, RequestState>
        {
            ["rq-1"] = new("rq-1", new Request("role:reviewer@m", t.AddMinutes(30), "q1"), "builder", new RequestEnd(Outcome.TimedOut, "no answer", "bus", null, t.AddMinutes(30)), t),
            ["rq-2"] = new("rq-2", new Request("role:reviewer@m", t.AddMinutes(45), "q1"), "work", null, t.AddMinutes(30)),
        };
        Words Who(string? id) => new("actor." + id);

        var card = WorkRows.QuestionRows([q], t, Who, requests.GetValueOrDefault, _ => new Words("actor.owner"), _ => true).Single();
        var answered = q with { Answer = new QuestionAnswer(new QuestionId("q1"), Outcome.Pass, "yes", "holder", "stub-large") };
        var talk = WorkRows.QuestionRows([answered], t, Who, requests.GetValueOrDefault, _ => null, id => id == "builder").Single(r => r.Kind == "question");
        var rows = WorkRows.RequestRows([q], requests.GetValueOrDefault, Who);

        Assert.Equal(("work.waits.request", "actor.holder", "actor.owner", t.AddMinutes(45)), (card.WaitsOn!.Words!.Key, card.WaitsOn.Words.Parts!["who"].Key, card.WaitsOn.Words.Parts["next"].Key, card.Deadline));
        Assert.Equal([("request/rq-1", RowState.Failed, t), ("request/rq-2", RowState.Waiting, t.AddMinutes(30))], rows.Select(r => (r.Id, r.State, r.Since!.Value)));
        Assert.All(rows, r => Assert.Equal(("request", "line-1"), (r.Kind, r.Subject)));
        Assert.Equal(("actor.bus", "TimedOut"), (rows[0].Detail!.Words!.Parts!["by"].Key, rows[0].Detail!.Words!.Args!["outcome"]));
        Assert.Equal((Shape.Fold, "work.talk.ask", "actor.builder", "stub-large"), (talk.Shape, talk.Title.Words!.Key, talk.Title.Words.Parts!["asker"].Key, talk.Evidence.Tier));
    }
}
